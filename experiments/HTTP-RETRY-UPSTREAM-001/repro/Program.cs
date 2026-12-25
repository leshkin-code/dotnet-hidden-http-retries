using System.Net;
using System.Net.Sockets;
using System.Text;

Console.WriteLine($"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} on {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
await RunAsync(empty: false);
await RunAsync(empty: true);

static async Task RunAsync(bool empty)
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var endpoint = (IPEndPoint)listener.LocalEndpoint;
    int applied = 0;
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);

    async Task ServeAsync()
    {
        while (true)
        {
            TcpClient peer;
            try { peer = await listener.AcceptTcpClientAsync(stop.Token); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            using (peer)
            {
                // Only accept the exact zero-length HTTP/1.1 POST used in this example.
                var stream = peer.GetStream();
                byte[] buffer = new byte[4096];
                int n = 0;
                while (n < 4 || !buffer.AsSpan(n - 4, 4).SequenceEqual("\r\n\r\n"u8))
                {
                    if (n == buffer.Length || await stream.ReadAsync(buffer.AsMemory(n, 1), deadline.Token) == 0)
                        throw new InvalidDataException("Missing or oversized headers");
                    n++;
                }

                var lines = Encoding.ASCII.GetString(buffer, 0, n).Split("\r\n");
                if (lines[0] != "POST /increment HTTP/1.1" ||
                    lines.Count(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) != 1 ||
                    !lines.Contains("Content-Length: 0", StringComparer.OrdinalIgnoreCase) ||
                    lines.Any(l => l.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase)) ||
                    !lines.Contains("X-Operation-Id: demo", StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unexpected request");

                // This POST is complete. Apply the operation, then close without a response.
                applied++;
                peer.Client.Shutdown(SocketShutdown.Send);
            }
        }
    }

    var server = ServeAsync();
    using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false });
    using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{endpoint.Port}/increment")
    {
        Version = HttpVersion.Version11,
        VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        Content = empty ? new ByteArrayContent([]) : null
    };
    request.Headers.Add("X-Operation-Id", "demo");
    try
    {
        using var response = await client.SendAsync(request, deadline.Token);
        throw new InvalidOperationException("The server never sends a response");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Content={(empty ? "empty" : "null")} error={ex.HttpRequestError}");
    }
    finally
    {
        stop.Cancel();
        await server;
    }
    if (applied == 0) throw new InvalidOperationException("No complete POST observed");
    Console.WriteLine($"SendAsync=1 completePOSTs={applied} changes={applied}");
}
