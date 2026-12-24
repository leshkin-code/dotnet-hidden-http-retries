using System.Net;
using System.Net.Sockets;

namespace HttpRetry.Client;

public enum ContentMode { None, Empty, Data }
public record Failure(string Type, string Category, Failure[] Inner)
{
    public static Failure From(Exception ex) => new(ex.GetType().FullName!, ex switch
    {
        HttpRequestException http => http.HttpRequestError.ToString(),
        HttpIOException io => io.HttpRequestError.ToString(),
        SocketException socket => socket.SocketErrorCode.ToString(),
        TimeoutException => "Timeout",
        OperationCanceledException => "Canceled",
        _ => ex.GetType().Name
    }, ex is AggregateException group ? group.InnerExceptions.Select(From).ToArray()
        : ex.InnerException is { } cause ? [From(cause)] : []);
}

public record Outcome(int? Status, Failure? Error);

public sealed class Probe : IDisposable
{
    readonly HttpClient client;
    public System.Collections.Concurrent.ConcurrentQueue<int> Reads { get; } = new();
    public int Calls { get; private set; }

    public Probe(TimeSpan timeout, TimeSpan? poolLifetime = null, bool observeReads = false)
    {
        client = new(new SocketsHttpHandler
        {
            PlaintextStreamFilter = observeReads
                ? (context, _) => ValueTask.FromResult<Stream>(new ReadObserver(context.PlaintextStream, Reads.Enqueue))
                : null,
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = timeout,
            MaxConnectionsPerServer = 1,
            PooledConnectionLifetime = poolLifetime ?? Timeout.InfiniteTimeSpan,
            MaxResponseHeadersLength = 8
        })
        { Timeout = timeout, MaxResponseContentBufferSize = 65536 };
    }

    public async Task<Outcome> SendAsync(Uri address, string method, ContentMode content, bool explicitLength, CancellationToken token, bool operation = false)
    {
        if (address.Scheme != "http" || address.Host != "127.0.0.1" ||
            address.UserInfo != "" || address.PathAndQuery != "/" || address.Fragment != "")
            throw new ArgumentException("Only http://127.0.0.1:port/ is supported");
        using var request = new HttpRequestMessage(new HttpMethod(method), address)
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = content switch
            {
                ContentMode.None => null,
                ContentMode.Empty => new ByteArrayContent([]),
                ContentMode.Data => new ByteArrayContent("test"u8.ToArray()),
                _ => throw new ArgumentOutOfRangeException(nameof(content))
            }
        };
        if (operation) request.Headers.Add("X-Operation-Id", "synthetic-1");
        if (explicitLength)
        {
            if (request.Content == null) throw new ArgumentException("Explicit length requires content");
            request.Content.Headers.ContentLength = content == ContentMode.Empty ? 0 : 4;
        }
        try
        {
            Calls++;
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, token);
            return new((int)response.StatusCode, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or NotSupportedException or InvalidOperationException)
        {
            return new(null, Failure.From(ex));
        }
    }

    public void Dispose() => client.Dispose();
}
