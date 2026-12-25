using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace HttpRetry.FaultServer;

public enum ExpectAction
{
    HeadersClose, ReadClose, ContinueClose, ContinuePartial, Fragment, StatusOnly,
    Final200, Final417, Final503, ContinueSuccess, RetrySuccess
}

public record Stage(string Name, long Tick, int Bytes = 0, int? Status = null);

public sealed class ExpectExchange
{
    public RequestInfo? Headers { get; private set; }
    public int BodyBytes { get; private set; }
    public List<Stage> Stages { get; } = [];

    internal void Mark(string name, int bytes = 0, int? status = null) =>
        Stages.Add(new(name, Stopwatch.GetTimestamp(), bytes, status));

    internal async Task RunAsync(TcpClient client, Connection log, ExpectAction action, CancellationToken token)
    {
        var stream = client.GetStream();
        Headers = await Parser.ReadHeadersAsync(stream, log.Received, token, allowExpect: true, started: () =>
        {
            log.StartedRequests++;
            Mark("RequestStart");
        });
        if (Headers == null) { log.End = "PeerClosed"; return; }
        Mark("HeadersComplete", Headers.HeaderBytes);
        if (Headers.Method != "POST" || Headers.ContentLength is not int length)
            throw new InvalidDataException("Expected fixed-length POST");

        void Complete()
        {
            log.Requests.Add(Headers);
            Mark("BodyComplete", BodyBytes);
        }

        async Task Write(string data, string stage, int? status = null)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(data);
            await stream.WriteAsync(bytes, token);
            log.Sent.Write(bytes);
            Mark(stage, bytes.Length, status);
        }

        Task Final(int status, string reason) =>
            Write($"HTTP/1.1 {status} {reason}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", "Final", status);

        if (length == 0) Complete();
        if (action == ExpectAction.RetrySuccess)
            action = log.Id == 1 ? ExpectAction.HeadersClose : ExpectAction.ContinueSuccess;
        switch (action)
        {
            case ExpectAction.ContinueClose:
            case ExpectAction.ContinuePartial:
            case ExpectAction.ContinueSuccess:
                await Write("HTTP/1.1 100 Continue\r\n\r\n", "Interim", 100);
                break;
            case ExpectAction.Fragment: await Write("HTTP/1.1 10", "Fragment"); break;
            case ExpectAction.StatusOnly: await Write("HTTP/1.1 100 Continue\r\n", "StatusLine", 100); break;
            case ExpectAction.Final200: await Final(200, "OK"); break;
            case ExpectAction.Final417: await Final(417, "Expectation Failed"); break;
            case ExpectAction.Final503: await Final(503, "Service Unavailable"); break;
        }

        if (length > 0 && action is not (ExpectAction.HeadersClose or ExpectAction.Fragment))
        {
            int target = action == ExpectAction.ContinuePartial ? 1 : length;
            await Parser.ReadBodyAsync(stream, log.Received, target, token, n =>
            {
                if (BodyBytes == 0) Mark("BodyStart", n);
                BodyBytes += n;
                if (BodyBytes < length) Mark("BodyPart", BodyBytes);
            });
            if (BodyBytes == length) Complete();
            else if (BodyBytes < target) Mark("PeerEof");
        }

        if (action == ExpectAction.ContinueSuccess && BodyBytes == length) await Final(200, "OK");
        client.Client.Shutdown(SocketShutdown.Send);
        log.End = "ShutdownSend";
    }
}
