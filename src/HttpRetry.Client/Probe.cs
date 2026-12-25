using System.Net;
using System.Net.Sockets;

namespace HttpRetry.Client;

public enum ContentMode { None, Empty, Data }
public record Failure(string Type, string Category, Failure[] Inner)
{
    public string? SocketErrorCode => Type == typeof(SocketException).FullName ? Category : null;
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

public record ReadSample(long Tick, int Bytes);

public sealed class Probe : IDisposable
{
    readonly HttpClient client;
    public System.Collections.Concurrent.ConcurrentQueue<int> Reads { get; } = new();
    public System.Collections.Concurrent.ConcurrentQueue<ReadSample> ReadSamples { get; } = new();

    void RecordRead(int count)
    {
        ReadSamples.Enqueue(new(System.Diagnostics.Stopwatch.GetTimestamp(), count));
        Reads.Enqueue(count);
    }

    public int Calls { get; private set; }

    public Probe(TimeSpan timeout, TimeSpan? poolLifetime = null, bool observeReads = false, int? expectTimeoutMs = null, StreamTrace? trace = null)
    {
        var handler = new SocketsHttpHandler
        {
            PlaintextStreamFilter = trace != null
                ? (context, _) => ValueTask.FromResult(trace.Wrap(context.PlaintextStream, RecordRead))
                : observeReads
                ? (context, _) => ValueTask.FromResult<Stream>(new ReadObserver(context.PlaintextStream, RecordRead))
                : null,
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = timeout,
            MaxConnectionsPerServer = 1,
            PooledConnectionLifetime = poolLifetime ?? Timeout.InfiniteTimeSpan,
            MaxResponseHeadersLength = 8
        };
        if (expectTimeoutMs.HasValue) handler.Expect100ContinueTimeout = TimeSpan.FromMilliseconds(expectTimeoutMs.Value);
        client = new(handler)
        { Timeout = timeout, MaxResponseContentBufferSize = 65536 };
    }

    public async Task<Outcome> SendAsync(Uri address, string method, ContentMode content, bool explicitLength, CancellationToken token, bool operation = false, bool expect = false, int? dataBytes = null, string? callId = null)
    {
        if (address.Scheme != "http" || address.Host != "127.0.0.1" ||
            address.UserInfo != "" || address.PathAndQuery != "/" || address.Fragment != "")
            throw new ArgumentException("Only http://127.0.0.1:port/ is supported");
        if (dataBytes is < 0 or > 65536) throw new ArgumentOutOfRangeException(nameof(dataBytes));
        using var request = new HttpRequestMessage(new HttpMethod(method), address)
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = content switch
            {
                ContentMode.None => null,
                ContentMode.Empty => new ByteArrayContent([]),
                ContentMode.Data => new ByteArrayContent(dataBytes is int size ? new byte[size] : "test"u8.ToArray()),
                _ => throw new ArgumentOutOfRangeException(nameof(content))
            }
        };
        if (callId != null)
        {
            if (callId is not ("warmup" or "measured")) throw new ArgumentException("Invalid call ID");
            request.Headers.Add("X-Probe-Call", callId);
        }
        if (expect) request.Headers.ExpectContinue = true;
        if (operation) request.Headers.Add("X-Operation-Id", "synthetic-1");
        if (explicitLength)
        {
            if (request.Content == null) throw new ArgumentException("Explicit length requires content");
            request.Content.Headers.ContentLength = content == ContentMode.Empty ? 0 : dataBytes ?? 4;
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
