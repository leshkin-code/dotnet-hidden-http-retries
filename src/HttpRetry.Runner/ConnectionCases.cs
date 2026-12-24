using System.Diagnostics;
using HttpRetry.Client;
using HttpRetry.Diagnostics;
using HttpRetry.FaultServer;

namespace HttpRetry.Runner;

public record CallWindow(string CallId, long Start, long End, int EventOffset, int EventCount, Outcome Outcome);
public record SessionResult(CallWindow[] Calls, StreamOperation[] Operations, long? ReleaseTick, long Frequency);

public static partial class Program
{
    static Scenario Case(string id, string method, ContentMode content, Warmup warm, Termination action) =>
        new(id, method, content, Fault.ConnectionSession, Calls: warm == Warmup.Fresh ? 1 : 2, Session: new(warm, action));

    static readonly Scenario[] ConnectionCases = [
        Case("N01", "GET", ContentMode.None, Warmup.Fresh, Termination.Success),
        Case("N02", "GET", ContentMode.None, Warmup.Fresh, Termination.FullClose),
        Case("N03", "GET", ContentMode.None, Warmup.Fresh, Termination.FullReset),
        Case("N04", "GET", ContentMode.Empty, Warmup.Fresh, Termination.FullClose),
        Case("N05", "GET", ContentMode.Empty, Warmup.Fresh, Termination.FullReset),
        Case("N06", "POST", ContentMode.None, Warmup.Fresh, Termination.FullClose),
        Case("N07", "POST", ContentMode.None, Warmup.Fresh, Termination.FullReset),
        Case("N08", "POST", ContentMode.Data, Warmup.Fresh, Termination.FullClose),
        Case("N09", "POST", ContentMode.Data, Warmup.Fresh, Termination.FullReset),
        Case("N10", "GET", ContentMode.None, Warmup.Fresh, Termination.BeforeClose),
        Case("N11", "GET", ContentMode.None, Warmup.Fresh, Termination.BeforeReset),
        Case("P01", "GET", ContentMode.None, Warmup.Keep, Termination.Success),
        Case("P02", "GET", ContentMode.None, Warmup.IdleClose, Termination.FullClose),
        Case("P03", "GET", ContentMode.None, Warmup.IdleReset, Termination.FullReset),
        Case("P04", "GET", ContentMode.None, Warmup.Keep, Termination.HeadersClose),
        Case("P05", "GET", ContentMode.None, Warmup.Keep, Termination.HeadersReset),
        Case("P06", "GET", ContentMode.None, Warmup.Keep, Termination.FullClose),
        Case("P07", "GET", ContentMode.None, Warmup.Keep, Termination.FullReset),
        Case("P08", "GET", ContentMode.None, Warmup.Keep, Termination.FirstByte),
        Case("P09", "GET", ContentMode.None, Warmup.IdleClose, Termination.Success),
        Case("P10", "GET", ContentMode.Empty, Warmup.Keep, Termination.FullClose),
        Case("P11", "POST", ContentMode.None, Warmup.Keep, Termination.FullClose),
        Case("P12", "POST", ContentMode.Data, Warmup.Keep, Termination.HeadersClose),
        Case("D01", "GET", ContentMode.None, Warmup.AfterResponse, Termination.Success),
        Case("D02", "GET", ContentMode.None, Warmup.DeclaredClose, Termination.Success),
        Case("D03", "GET", ContentMode.None, Warmup.IdleReset, Termination.Success)
    ];

    static IEnumerable<Scenario> AbortiveCases() =>
        ConnectionCases.Where(s => s.Session!.Warmup == Warmup.IdleReset ||
            s.Session.Action is Termination.BeforeReset or Termination.HeadersReset or Termination.FullReset)
        .Select(s => s with { Id = "X" + s.Id, Session = s.Session! with { DirectAbort = true } });

    static async Task<Trial> MeasureSession(Scenario scenario, int iteration, CancellationToken token)
    {
        using var listener = new HttpEvents();
        var trace = new StreamTrace();
        var plan = scenario.Session!;
        var server = new Server(Fault.ConnectionSession, session: plan);
        List<CallWindow> windows = [];
        int calls;
        int[] reads;
        ReadSample[] samples;
        await using (server)
        {
            using (var probe = new Probe(TimeSpan.FromMilliseconds(scenario.TimeoutMs), trace: trace))
            {
                async Task<Outcome> Send(string id, string method, ContentMode content)
                {
                    int offset = listener.Snapshot().Length;
                    long start = Stopwatch.GetTimestamp();
                    var outcome = await probe.SendAsync(server.Address, method, content, false, token, callId: id);
                    long end = Stopwatch.GetTimestamp();
                    windows.Add(new(id, start, end, offset, listener.Snapshot().Length - offset, outcome));
                    token.ThrowIfCancellationRequested();
                    return outcome;
                }

                bool ready = true;
                if (plan.Warmup != Warmup.Fresh)
                {
                    ready = (await Send("warmup", "GET", ContentMode.None)).Status == 200;
                    if (ready) await server.Session!.AfterWarmupAsync(token);
                }
                if (ready) await Send("measured", scenario.Method, scenario.Content);
                calls = probe.Calls;
                reads = probe.Reads.ToArray();
                samples = probe.ReadSamples.ToArray();
            }
            await server.WaitForExchangesAsync(token);
        }
        var result = new SessionResult(windows.ToArray(), trace.Snapshot(), server.Session!.ReleaseTick, Stopwatch.Frequency);
        return new(iteration, calls, windows.Select(w => w.Outcome).ToArray(), listener.Snapshot(),
            server.Connections.ToArray(), reads, null, null, samples, result);
    }
}
