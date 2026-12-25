using System.Net;
using HttpRetry.FaultServer;

foreach (bool empty in new[] { false, true })
{
    await using var server = new Server(Fault.CloseBeforeHeaders);
    using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false });
    using var request = new HttpRequestMessage(HttpMethod.Post, server.Address)
    {
        Version = HttpVersion.Version11,
        VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        Content = empty ? new ByteArrayContent([]) : null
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
    var received = server.Connections.SelectMany(c => c.Requests).ToArray();
    string lengths = string.Join(",", received.Select(r => r.ContentLength?.ToString() ?? "absent"));
    Console.WriteLine($"empty={empty} complete={received.Length} lengths={lengths}");
    if (received.Length == 0 || received.Any(r => r.Method != "POST" || r.ContentLength > 0) ||
        server.Connections.Any(c => c.End != "ShutdownSend")) return 1;
}
return 0;
