using System.Net;
using HttpRetry.FaultServer;

foreach (var action in new[] { ExpectAction.HeadersClose, ExpectAction.RetrySuccess })
{
    await using var server = new Server(Fault.ExpectExchange, exchange: action);
    using var client = new HttpClient(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        Expect100ContinueTimeout = TimeSpan.FromMilliseconds(2500)
    });
    using var request = new HttpRequestMessage(HttpMethod.Post, server.Address)
    {
        Version = HttpVersion.Version11,
        VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        Content = new ByteArrayContent("test"u8.ToArray())
    };
    request.Headers.ExpectContinue = true;
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    try
    {
        using var response = await client.SendAsync(request, deadline.Token);
        Console.WriteLine((int)response.StatusCode);
    }
    catch (HttpRequestException error)
    {
        Console.WriteLine(error.HttpRequestError);
    }
    await server.WaitForExchangesAsync(deadline.Token);
    int blocks = server.Connections.Count(c => c.Exchange?.Headers != null);
    int full = server.Connections.Sum(c => c.Requests.Count);
    int bytes = server.Connections.Sum(c => c.Exchange?.BodyBytes ?? 0);
    Console.WriteLine($"{action} blocks={blocks} complete={full} bytes={bytes}");
    if (blocks == 0 || full > blocks || server.Connections.Any(c => c.Exchange?.Headers?.ExpectContinue != true ||
        c.End != "ShutdownSend")) return 1;
}
return 0;
