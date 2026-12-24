using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace HttpRetry.FaultServer;

public enum Warmup { Fresh, Keep, IdleClose, IdleReset, AfterResponse, DeclaredClose }
public enum Termination { Success, BeforeClose, BeforeReset, HeadersClose, HeadersReset, FullClose, FullReset, FirstByte }
public record ConnectionPlan(Warmup Warmup, Termination Action, bool DirectAbort = false);

public sealed class Receipt(RequestInfo headers)
{
    public RequestInfo Headers => headers;
    public long HeaderTick { get; } = Stopwatch.GetTimestamp();
    public int BodyBytes { get; internal set; }
    public long? CompleteTick { get; internal set; }
}

public sealed class SessionLog
{
    public List<Receipt> Receipts { get; } = [];
    public List<Stage> Stages { get; } = [];
    public string? SocketErrorCode { get; internal set; }
    internal void Mark(string name, int bytes = 0) => Stages.Add(new(name, Stopwatch.GetTimestamp(), bytes));
}

public sealed class ConnectionSession(ConnectionPlan plan)
{
    readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public long? ReleaseTick { get; private set; }

    public async Task AfterWarmupAsync(CancellationToken token)
    {
        if (plan.Warmup is Warmup.Keep or Warmup.Fresh) return;
        if (plan.Warmup is Warmup.IdleClose or Warmup.IdleReset)
        {
            ReleaseTick = Stopwatch.GetTimestamp();
            release.TrySetResult();
        }
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
    }

    internal void Disposed(Connection log)
    {
        log.Session!.Mark("Disposed");
        if (log.Id == 1) closed.TrySetResult();
    }

    internal async Task ServeAsync(TcpClient client, Connection log, CancellationToken token)
    {
        var trace = log.Session!;
        var action = plan.Action;
        void Close(bool reset)
        {
            if (reset)
            {
                try
                {
                    client.LingerState = new LingerOption(true, 0);
                    log.End = client.LingerState is { Enabled: true, LingerTime: 0 } ? "ResetRequested" : "Unsupported";
                    if (plan.DirectAbort && log.End == "ResetRequested")
                    {
                        client.Client.Close(0);
                        trace.Mark("SocketCloseZero");
                    }
                }
                catch (Exception ex) when (ex is SocketException or NotSupportedException)
                {
                    trace.SocketErrorCode = (ex as SocketException)?.SocketErrorCode.ToString();
                    log.End = "Unsupported";
                }
            }
            else
            {
                client.Client.Shutdown(SocketShutdown.Send);
                log.End = "ShutdownSend";
            }
            trace.Mark(log.End);
        }

        if (action is Termination.BeforeClose or Termination.BeforeReset)
        {
            Close(action == Termination.BeforeReset);
            return;
        }

        var stream = client.GetStream();
        async Task Reply(string response)
        {
            var bytes = Encoding.ASCII.GetBytes(response);
            await stream.WriteAsync(bytes, token);
            log.Sent.Write(bytes);
            trace.Mark("Write", bytes.Length);
        }

        for (int i = 0; i < 2; i++)
        {
            var h = await Parser.ReadHeadersAsync(stream, log.Received, token, started: () =>
            {
                log.StartedRequests++;
                trace.Mark("RequestStart");
            }, allowCallId: true);
            if (h == null) { log.End = "PeerClosed"; return; }
            var receipt = new Receipt(h);
            trace.Receipts.Add(receipt);
            bool warm = h.CallId == "warmup";
            if (h.CallId == null || (warm && (i != 0 || plan.Warmup == Warmup.Fresh)))
                throw new InvalidDataException("Unexpected call ID");
            int length = h.ContentLength ?? 0;
            bool stopAtHeaders = !warm && action is Termination.HeadersClose or Termination.HeadersReset;
            if (!stopAtHeaders && length > 0)
            {
                await Parser.ReadBodyAsync(stream, log.Received, length, token, count =>
                {
                    receipt.BodyBytes += count;
                    trace.Mark("BodyRead", count);
                });
                if (receipt.BodyBytes != length) { log.End = "PeerClosed"; return; }
            }
            if (receipt.BodyBytes == length)
            {
                receipt.CompleteTick = Stopwatch.GetTimestamp();
                log.Requests.Add(h);
            }

            if (warm)
            {
                string policy = plan.Warmup == Warmup.DeclaredClose ? "close" : "keep-alive";
                await Reply($"HTTP/1.1 200 OK\r\nContent-Length: 4\r\nConnection: {policy}\r\n\r\ndata");
                if (plan.Warmup == Warmup.Keep) continue;
                if (plan.Warmup is Warmup.IdleClose or Warmup.IdleReset) await release.Task.WaitAsync(token);
                Close(plan.Warmup == Warmup.IdleReset);
                return;
            }

            if (action == Termination.Success) await Reply("HTTP/1.1 200 OK\r\nContent-Length: 4\r\nConnection: close\r\n\r\ndata");
            if (action == Termination.FirstByte) await Reply("H");
            Close(action is Termination.HeadersReset or Termination.FullReset);
            return;
        }
    }
}
