using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using HttpRetry.Client;
using HttpRetry.FaultServer;
using HttpRetry.Runner;
using Xunit;

namespace HttpRetry.Tests;

[Collection("Process-wide HTTP events")]
public class HarnessTests
{
    const string Get = "GET / HTTP/1.1\r\nHost: localhost\r\n\r\n";
    static MemoryStream Input(string data) => new(Encoding.ASCII.GetBytes(data));

    [Fact]
    public async Task ParserPreservesBoundaries()
    {
        string first = "PUT / HTTP/1.1\r\nHost: localhost\r\ncOnTent-Length:\t4\r\n\r\ntest";
        using var input = Input(first + Get);
        using var capture = new MemoryStream();
        var request = await Parser.ReadAsync(input, capture, default);
        Assert.Equal(4, request!.ContentLength);
        Assert.Equal(first, Encoding.ASCII.GetString(capture.ToArray()));
        Assert.Equal("GET", (await Parser.ReadAsync(input, capture, default))!.Method);
        Assert.Null(await Parser.ReadAsync(input, capture, default));
    }

    [Theory]
    [InlineData("Content-Length: 1\r\nContent-Length: 1")]
    [InlineData("Content-Length: 1\r\nTransfer-Encoding: chunked")]
    [InlineData("Content-Length: 65537")]
    [InlineData("Content-Length: 999999999999999999999")]
    [InlineData("Content-Length: -1")]
    [InlineData("Content-Length: 1, 2")]
    [InlineData("Transfer-Encoding: chunked")]
    [InlineData("Expect: 100-continue")]
    [InlineData(" folded: value")]
    [InlineData("Host: duplicate")]
    [InlineData("X: value\nbad")]
    public async Task RejectsAmbiguity(string field)
    {
        using var input = Input(Get[..^2] + field + "\r\n\r\n");
        await Assert.ThrowsAsync<InvalidDataException>(() => Parser.ReadAsync(input, new(), default));
    }

    [Fact]
    public async Task RejectsOversizeHeadersAndTruncatedBody()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => Parser.ReadAsync(Input(new string('x', 8193)), new(), default));
        await Assert.ThrowsAsync<EndOfStreamException>(() => Parser.ReadAsync(Input(Get[..^2] + "Content-Length: 2\r\n\r\nx"), new(), default));
    }

    [Fact]
    public async Task KeepAliveClosesAfterSecondRequest()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var server = new Server(Fault.KeepAliveThenClose);
        await using (server)
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, server.Address.Port, deadline.Token);
            var stream = client.GetStream();
            await stream.WriteAsync(Encoding.ASCII.GetBytes(Get), deadline.Token);
            const string response = "HTTP/1.1 200 OK\r\nContent-Length: 4\r\nConnection: keep-alive\r\n\r\ndata";
            byte[] buffer = new byte[response.Length];
            await stream.ReadExactlyAsync(buffer, deadline.Token);
            Assert.Equal(response, Encoding.ASCII.GetString(buffer));
            await stream.WriteAsync(Encoding.ASCII.GetBytes(Get), deadline.Token);
            Assert.Equal(0, await stream.ReadAsync(buffer, deadline.Token));
        }
        var c = Assert.Single(server.Connections);
        Assert.Equal(2, c.Requests.Count);
        Assert.Equal(Get + Get, Encoding.ASCII.GetString(c.Received.ToArray()));
        Assert.Equal("ShutdownSend", c.End);
    }

    [Fact]
    public async Task CountConnectionsAndReadRedactedJson()
    {
        var t = await Program.Measure(new("test", "POST", ContentMode.Data, Fault.Success200, true, Calls: 2), 1, default);
        Assert.Equal(2, t.SendAsync);
        Assert.Equal(2, t.RequestStart);
        Assert.Equal(2, t.Complete);
        Assert.Equal(2, t.Connections.Select(c => c.Id).Distinct().Count());
        Assert.All(t.Connections, c => Assert.Equal(4, Assert.Single(c.Requests).ContentLength));
        Assert.All(t.Outcomes, o => Assert.Equal(200, o.Status));
        var json = JsonSerializer.Serialize(t);
        Assert.DoesNotContain("test", json);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(t.Tcp, doc.RootElement.GetProperty("Tcp").GetInt32());
        Assert.Equal(2, doc.RootElement.GetProperty("RequestHeadersStart").GetInt32());
    }

    [Theory]
    [InlineData(Fault.CloseBeforeHeaders)]
    [InlineData(Fault.CloseAfterHeaders)]
    [InlineData(Fault.PartialHeaders)]
    [InlineData(Fault.CloseAfterBodyPart)]
    public async Task IncompleteResponseRecordsFailure(Fault fault)
    {
        var t = await Program.Measure(new("test", "GET", ContentMode.None, fault), 1, default);
        Assert.True(t.Complete >= 1);
        Assert.True(t.RequestHeadersStart >= 1);
        var failure = Assert.Single(t.Outcomes).Error;
        Assert.NotNull(failure);
        Assert.NotEmpty(failure.Category);
        Assert.Equal(typeof(HttpRequestException).FullName, failure.Type);
    }

    [Fact]
    public async Task NoExternalTargetsOrRedirectsRequired()
    {
        using var client = new Probe(TimeSpan.FromSeconds(3));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SendAsync(new("http://192.0.2.1/"), "GET", ContentMode.None, false, default));
        Assert.Equal(0, client.Calls);
        await using var server = new Server(Fault.Status503);
        var result = await client.SendAsync(server.Address, "GET", ContentMode.None, false, default);
        Assert.Equal(503, result.Status);
        Assert.Null(result.Error);
        var canceled = await client.SendAsync(server.Address, "GET", ContentMode.None, false, new CancellationToken(true));
        Assert.Equal("Canceled", canceled.Error!.Category);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SilentPeerCannotBlockShutdown(bool cancel)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var server = new Server(Fault.Success200, TimeSpan.FromMilliseconds(cancel ? 30000 : 200));
        using var peer = new TcpClient();
        await using (server)
        {
            await peer.ConnectAsync(IPAddress.Loopback, server.Address.Port, timeout.Token);
            while (server.Connections.IsEmpty) await Task.Delay(10, timeout.Token);
            if (!cancel) Assert.Equal(0, await peer.GetStream().ReadAsync(new byte[1], timeout.Token));
        }
        Assert.Equal(cancel ? "Stopped" : "Deadline", Assert.Single(server.Connections).End);
    }
}
