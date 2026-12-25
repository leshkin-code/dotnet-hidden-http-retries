using System.Collections.Concurrent;
using System.Diagnostics.Tracing;

namespace HttpRetry.Diagnostics;

public record Observation(string Name, long? ConnectionId, int? StatusCode, long? ContentLength, long Tick);

public sealed class HttpEvents : EventListener
{
    readonly ConcurrentQueue<Observation> events = new();
    public Observation[] Snapshot() => events.ToArray();

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "System.Net.Http") EnableEvents(source, EventLevel.Informational);
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        object? Field(string key) => e.PayloadNames?.IndexOf(key) is int i && i >= 0 ? e.Payload?[i] : null;
        events.Enqueue(new(e.EventName ?? "Unknown", Field("connectionId") as long?, Field("statusCode") as int?, Field("contentLength") as long?, System.Diagnostics.Stopwatch.GetTimestamp()));
    }
}
