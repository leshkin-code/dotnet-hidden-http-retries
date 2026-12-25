using System.Net;
using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using HttpRetry.FaultServer;

using var events = new HttpListenerEvents();
await using var server = new Server(Fault.CloseBeforeHeaders);
using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false });
using var request = new HttpRequestMessage(HttpMethod.Get, server.Address)
{
    Version = HttpVersion.Version11,
    VersionPolicy = HttpVersionPolicy.RequestVersionExact
};
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
try
{
    using var response = await client.SendAsync(request, deadline.Token);
    throw new InvalidOperationException("Unexpected response");
}
catch (HttpRequestException error)
{
    Console.WriteLine(error.HttpRequestError);
}
await server.WaitForExchangesAsync(deadline.Token);
foreach (var entry in events.Counts.OrderBy(p => p.Key))
    Console.WriteLine($"{entry.Key}={entry.Value}");
int complete = server.Connections.Sum(c => c.Requests.Count);
Console.WriteLine($"serverComplete={complete}");
return complete > 0 && events.Counts.ContainsKey("RequestStart") &&
    events.Counts.ContainsKey("RequestHeadersStart") && events.Counts.ContainsKey("RequestFailed") ? 0 : 1;

// This listener can be used without the local fault server.
sealed class HttpListenerEvents : EventListener
{
    public ConcurrentDictionary<string, int> Counts { get; } = new();

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "System.Net.Http") EnableEvents(source, EventLevel.Informational);
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (e.EventName is string name) Counts.AddOrUpdate(name, 1, (_, value) => value + 1);
    }
}
