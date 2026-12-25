using System.Net;
using HttpRetry.FaultServer;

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
int complete = server.Connections.Sum(c => c.Requests.Count);
Console.WriteLine($"calls=1 tcp={server.Connections.Count} complete={complete}");
return complete > 0 && server.Connections.All(c => c.End == "ShutdownSend") ? 0 : 1;
