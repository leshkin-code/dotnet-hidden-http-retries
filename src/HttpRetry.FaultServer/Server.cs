using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Serialization;

namespace HttpRetry.FaultServer;

public enum Fault
{
    Success200, Status503, CloseBeforeHeaders, CloseAfterHeaders, PartialHeaders,
    CloseAfterBodyPart, KeepAliveThenClose, ImmediateReset, ExpectExchange, ConnectionSession
}

public record RequestInfo(string Method, int? ContentLength, string? TransferEncoding, int HeaderBytes, bool Close, string? OperationId = null, bool ExpectContinue = false, string? CallId = null);

public static class Parser
{
    const int MaxHeaders = 8192, MaxBody = 65536;

    public static async Task<RequestInfo?> ReadAsync(Stream input, MemoryStream capture, CancellationToken token)
    {
        var headers = await ReadHeadersAsync(input, capture, token);
        if (headers != null && await ReadBodyAsync(input, capture, headers.ContentLength ?? 0, token) != headers.ContentLength.GetValueOrDefault())
            throw new EndOfStreamException();
        return headers;
    }

    public static async Task<RequestInfo?> ReadHeadersAsync(Stream input, MemoryStream capture, CancellationToken token,
        bool allowExpect = false, Action? started = null, bool allowCallId = false)
    {
        int start = checked((int)capture.Length);
        byte[] one = new byte[1];
        uint tail = 0;
        do
        {
            if (capture.Length - start >= MaxHeaders) throw new InvalidDataException("Header limit");
            if (await input.ReadAsync(one, token) == 0)
            {
                if (capture.Length == start) return null;
                throw new EndOfStreamException();
            }
            if (capture.Length == start) started?.Invoke();
            capture.WriteByte(one[0]);
            if (one[0] > 126) throw new InvalidDataException("ASCII required");
            tail = (tail << 8) | one[0];
        } while (tail != 0x0d0a0d0a);

        int size = (int)capture.Length - start;
        var lines = Encoding.ASCII.GetString(capture.GetBuffer(), start, size - 4).Split("\r\n");
        var parts = lines[0].Split(' ');
        if (parts.Length != 3 || parts[1] != "/" || parts[2] != "HTTP/1.1" ||
            parts[0] is not ("GET" or "HEAD" or "POST" or "PUT" or "DELETE"))
            throw new InvalidDataException("Unsupported request line");

        int? length = null;
        string? operationId = null, callId = null;
        bool host = false, close = false, expect = false;
        foreach (var line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon < 1 || line[..colon].Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') ||
                line.Any(c => c < 32 && c != '\t'))
                throw new InvalidDataException("Invalid field");
            string value = line[(colon + 1)..].Trim(' ', '\t');
            switch (line[..colon].ToLowerInvariant())
            {
                case "x-probe-call" when allowCallId:
                    if (callId != null || value is not ("warmup" or "measured")) throw new InvalidDataException("Invalid call ID");
                    callId = value;
                    break;
                case "x-operation-id":
                    if (operationId != null || value != "synthetic-1") throw new InvalidDataException("Invalid synthetic ID");
                    operationId = value;
                    break;
                case "host":
                    if (host || value.Length == 0) throw new InvalidDataException("Invalid Host");
                    host = true;
                    break;
                case "expect":
                    if (!allowExpect || expect || !value.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Unsupported Expect");
                    expect = true;
                    break;
                case "transfer-encoding":
                case "upgrade":
                    throw new InvalidDataException("Unsupported framing or handshake");
                case "connection":
                    close |= value.Split(',').Any(v => v.Trim().Equals("close", StringComparison.OrdinalIgnoreCase));
                    break;
                case "content-length":
                    if (length != null || !value.All(char.IsAsciiDigit) ||
                        !int.TryParse(value, out int n) || n > MaxBody)
                        throw new InvalidDataException("Invalid Content-Length");
                    length = n;
                    break;
            }
        }
        if (!host) throw new InvalidDataException("Missing Host");
        return new(parts[0], length, null, size, close, operationId, expect, callId);
    }

    internal static async Task<int> ReadBodyAsync(Stream input, MemoryStream capture, int length, CancellationToken token, Action<int>? onRead = null)
    {
        if (length is < 0 or > MaxBody) throw new InvalidDataException("Body limit");
        byte[] body = new byte[length];
        int offset = 0;
        while (offset < length)
        {
            int n = await input.ReadAsync(body.AsMemory(offset), token);
            if (n == 0) break;
            capture.Write(body, offset, n);
            onRead?.Invoke(n);
            offset += n;
        }
        return offset;
    }
}

public sealed class Connection(int id)
{
    public int Id => id;
    public SessionLog? Session { get; internal set; }
    public ExpectExchange? Exchange { get; internal set; }
    internal TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    [JsonIgnore] public MemoryStream Received { get; } = new();
    [JsonIgnore] public MemoryStream Sent { get; } = new();
    public OperationResult? Operation { get; internal set; }
    public string? NormalizedSha256 { get; internal set; }
    public long ReceivedBytes => Received.Length;
    public long SentBytes => Sent.Length;
    public List<RequestInfo> Requests { get; } = [];
    public int StartedRequests { get; internal set; }
    public string End { get; internal set; } = "Pending";
}

public sealed class Server : IAsyncDisposable
{
    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    readonly CancellationTokenSource stop = new();
    readonly Task loop;
    readonly Fault fault;
    readonly TimeSpan deadline;
    public ConcurrentQueue<Connection> Connections { get; } = new();
    public Uri Address { get; }

    public ConnectionSession? Session { get; }
    readonly ExpectAction? exchange;
    readonly int? prefix;
    readonly bool fingerprint;
    public OperationCounter? Operations { get; }

    public Server(Fault fault, TimeSpan? deadline = null, int? prefix = null, bool? deduplicate = null, bool fingerprint = false, ExpectAction? exchange = null, ConnectionPlan? session = null)
    {
        if (exchange.HasValue != (fault == Fault.ExpectExchange))
            throw new ArgumentException("ExpectExchange requires an explicit action", nameof(exchange));
        if ((session != null) != (fault == Fault.ConnectionSession)) throw new ArgumentException("Session plan required");
        if (session != null) Session = new ConnectionSession(session);
        this.exchange = exchange;
        this.fault = fault;
        this.prefix = prefix;
        this.fingerprint = fingerprint;
        if (deduplicate.HasValue) Operations = new OperationCounter(deduplicate.Value);
        this.deadline = deadline ?? TimeSpan.FromSeconds(10);
        listener.Start(16);
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
        loop = AcceptAsync();
    }

    async Task AcceptAsync()
    {
        List<Task> handlers = [];
        try
        {
            while (handlers.Count < 32)
            {
                var socket = await listener.AcceptTcpClientAsync(stop.Token);
                var log = new Connection(handlers.Count + 1);
                if (Session != null)
                {
                    log.Session = new SessionLog();
                    log.Session.Mark("Accept");
                }
                Connections.Enqueue(log);
                handlers.Add(ServeAsync(socket, log));
            }
            listener.Stop();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally { await Task.WhenAll(handlers); }
    }

    async Task ServeAsync(TcpClient client, Connection log)
    {
        using var owner = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(deadline);
        try
        {
            if (Session != null)
            {
                await Session.ServeAsync(client, log, timeout.Token);
                return;
            }
            if (exchange is ExpectAction action)
            {
                log.Exchange = new ExpectExchange();
                await log.Exchange.RunAsync(client, log, action, timeout.Token);
                return;
            }
            if (fault == Fault.ImmediateReset)
            {
                try
                {
                    client.LingerState = new LingerOption(true, 0);
                    log.End = client.LingerState is { Enabled: true, LingerTime: 0 }
                        ? "ResetRequested" : "Unsupported";
                }
                catch (Exception ex) when (ex is SocketException or NotSupportedException)
                {
                    log.End = "Unsupported";
                }
                return;
            }

            var stream = client.GetStream();
            while (log.Requests.Count < 16)
            {
                long before = log.ReceivedBytes;
                RequestInfo? request;
                try { request = await Parser.ReadAsync(stream, log.Received, timeout.Token); }
                finally { if (log.ReceivedBytes > before) log.StartedRequests++; }
                if (request == null) { log.End = "PeerClosed"; return; }
                log.Requests.Add(request);
                if (fingerprint)
                {
                    // Series A has a single request per connection. Preserve order, casing and body.
                    string wire = Encoding.Latin1.GetString(log.Received.ToArray());
                    string normalized = wire.Replace($"\r\nHost: 127.0.0.1:{Address.Port}\r\n", "\r\nHost: 127.0.0.1:<port>\r\n", StringComparison.Ordinal);
                    if (wire == normalized) throw new InvalidDataException("Expected loopback Host");
                    log.NormalizedSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.Latin1.GetBytes(normalized)));
                }
                if (Operations != null)
                {
                    if (request.Method != "POST" || request.OperationId == null) throw new InvalidDataException("Expected synthetic POST");
                    log.Operation = Operations.Apply(request.OperationId);
                }
                bool keep = fault == Fault.KeepAliveThenClose && log.Requests.Count == 1 && !request.Close;
                string status = fault == Fault.Status503 ? "503 Service Unavailable" : "200 OK";
                string header = $"HTTP/1.1 {status}\r\nContent-Length: 4\r\nConnection: {(keep ? "keep-alive" : "close")}\r\n\r\n";
                string response = fault switch
                {
                    Fault.CloseBeforeHeaders => "",
                    Fault.KeepAliveThenClose when log.Requests.Count > 1 => "",
                    Fault.PartialHeaders => "HTTP/1.1 200 OK\r\nContent-Len",
                    Fault.CloseAfterHeaders => header,
                    Fault.CloseAfterBodyPart when request.Method != "HEAD" => header + "da",
                    _ => header + (request.Method == "HEAD" ? "" : "data")
                };
                if (prefix is int length) response = response[..length];
                if (response.Length > 0)
                {
                    var bytes = Encoding.ASCII.GetBytes(response);
                    await stream.WriteAsync(bytes, timeout.Token);
                    log.Sent.Write(bytes);
                }
                if (keep) continue;
                client.Client.Shutdown(SocketShutdown.Send);
                log.End = "ShutdownSend";
                return;
            }
        }
        catch (OperationCanceledException) { log.End = stop.IsCancellationRequested ? "Stopped" : "Deadline"; }
        catch (InvalidDataException) { log.End = "Rejected"; }
        catch (Exception ex) when (ex is IOException or SocketException)
        {
            log.End = "IoError";
            if (log.Session != null) log.Session.SocketErrorCode = ((ex as SocketException) ?? ex.InnerException as SocketException)?.SocketErrorCode.ToString();
        }
        finally
        {
            log.Exchange?.Mark(log.End);
            if (Session != null)
            {
                client.Dispose();
                Session.Disposed(log);
            }
            log.Finished.TrySetResult();
        }
    }

    // An early final response can complete SendAsync before the server observes the body or EOF.
    public Task WaitForExchangesAsync(CancellationToken token) =>
        Task.WhenAll(Connections.Select(c => c.Finished.Task)).WaitAsync(token);

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try { await loop; }
        finally { listener.Stop(); stop.Dispose(); }
    }
}
