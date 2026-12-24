using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Serialization;

namespace HttpRetry.FaultServer;

public enum Fault
{
    Success200, Status503, CloseBeforeHeaders, CloseAfterHeaders, PartialHeaders,
    CloseAfterBodyPart, KeepAliveThenClose, ImmediateReset
}

public record RequestInfo(string Method, int? ContentLength, string? TransferEncoding, int HeaderBytes, bool Close, string? OperationId = null);

public static class Parser
{
    const int MaxHeaders = 8192, MaxBody = 65536;

    public static async Task<RequestInfo?> ReadAsync(Stream input, MemoryStream capture, CancellationToken token)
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
        string? operationId = null;
        bool host = false, close = false;
        foreach (var line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon < 1 || line[..colon].Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') ||
                line.Any(c => c < 32 && c != '\t'))
                throw new InvalidDataException("Invalid field");
            string value = line[(colon + 1)..].Trim(' ', '\t');
            switch (line[..colon].ToLowerInvariant())
            {
                case "x-operation-id":
                    if (operationId != null || value != "synthetic-1") throw new InvalidDataException("Invalid synthetic ID");
                    operationId = value;
                    break;
                case "host":
                    if (host || value.Length == 0) throw new InvalidDataException("Invalid Host");
                    host = true;
                    break;
                case "transfer-encoding":
                case "expect":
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
        byte[] body = new byte[length ?? 0];
        for (int offset = 0; offset < body.Length;)
        {
            int n = await input.ReadAsync(body.AsMemory(offset), token);
            if (n == 0) throw new EndOfStreamException();
            capture.Write(body, offset, n);
            offset += n;
        }
        return new(parts[0], length, null, size, close, operationId);
    }
}

public sealed class Connection(int id)
{
    public int Id => id;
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

    readonly int? prefix;
    readonly bool fingerprint;
    public OperationCounter? Operations { get; }

    public Server(Fault fault, TimeSpan? deadline = null, int? prefix = null, bool? deduplicate = null, bool fingerprint = false)
    {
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
        catch (Exception ex) when (ex is IOException or SocketException) { log.End = "IoError"; }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try { await loop; }
        finally { listener.Stop(); stop.Dispose(); }
    }
}
