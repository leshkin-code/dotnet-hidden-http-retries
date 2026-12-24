using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using HttpRetry.Client;
using HttpRetry.FaultServer;
using HttpRetry.Runner;
using Xunit;

namespace HttpRetry.Tests;

[Collection("Process-wide HTTP events")]
public class ConnectionTests
{
    static Task<Trial> Run(Warmup warm, Termination action) =>
        Program.Measure(new("test", "GET", ContentMode.None, Fault.ConnectionSession, Calls: 2,
            Session: new(warm, action)), 1, default);

    [Fact]
    public async Task WarmAndMeasuredShareConnection()
    {
        var t = await Run(Warmup.Keep, Termination.Success);
        var connection = Assert.Single(t.Connections);
        Assert.Equal(new[] { "warmup", "measured" }, connection.Requests.Select(r => r.CallId));
        Assert.All(t.Session!.Calls, w => Assert.Equal(200, w.Outcome.Status));
        Assert.Equal(2, t.SendAsync);
        Assert.Equal(2, t.HeaderBlocks);
        Assert.Equal(2, t.Complete);
        Assert.Single(t.Events.Where(e => e.Name == "RequestHeadersStart").Select(e => e.ConnectionId).Distinct());
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(t));
        var session = doc.RootElement.GetProperty("Session");
        Assert.Equal("measured", session.GetProperty("Calls")[1].GetProperty("CallId").GetString());
        Assert.True(session.GetProperty("Operations")[0].GetProperty("Start").GetInt64() > 0);
    }

    [Theory]
    [InlineData(Warmup.IdleClose)]
    [InlineData(Warmup.AfterResponse)]
    [InlineData(Warmup.DeclaredClose)]
    public async Task DisposalBarrierPrecedesMeasuredCall(Warmup warm)
    {
        var t = await Run(warm, Termination.Success);
        var calls = t.Session!.Calls;
        Assert.Equal(200, calls[0].Outcome.Status);
        Assert.Equal("warmup", Assert.Single(t.Connections[0].Requests).CallId);
        var last = t.Connections[0].Session!.Stages.Last();
        Assert.Equal("Disposed", last.Name);
        Assert.True(last.Tick <= calls[1].Start);
        if (warm == Warmup.IdleClose)
        {
            Assert.True(t.Session.ReleaseTick >= calls[0].End);
            Assert.True(t.Session.ReleaseTick <= last.Tick);
        }
    }

    [Fact]
    public async Task FullCloseFollowsReceipt()
    {
        var t = await Run(Warmup.Keep, Termination.FullClose);
        Assert.Contains(t.Connections.SelectMany(c => c.Requests), h => h.CallId == "measured");
        Assert.All(t.Connections, c =>
        {
            var session = c.Session!;
            Assert.True(session.Receipts.Last().CompleteTick <= session.Stages.Single(s => s.Name == "ShutdownSend").Tick);
        });
    }

    [Fact]
    public async Task StopAfterHeadersDoesNotInventBody()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var server = new Server(Fault.ConnectionSession, session: new(Warmup.Fresh, Termination.HeadersClose));
        await using (server)
        {
            using var peer = new TcpClient();
            await peer.ConnectAsync(IPAddress.Loopback, server.Address.Port, timeout.Token);
            var stream = peer.GetStream();
            await stream.WriteAsync("POST / HTTP/1.1\r\nHost: localhost\r\nX-Probe-Call: measured\r\nContent-Length: 4\r\n\r\n"u8.ToArray(), timeout.Token);
            Assert.Equal(0, await stream.ReadAsync(new byte[1], timeout.Token));
        }
        var c = Assert.Single(server.Connections);
        Assert.Empty(c.Requests);
        var receipt = Assert.Single(c.Session!.Receipts);
        Assert.Equal(0, receipt.BodyBytes);
        Assert.Null(receipt.CompleteTick);
    }

    [Fact]
    public async Task CancelIdleBarrierReleasesPeer()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var server = new Server(Fault.ConnectionSession, session: new(Warmup.IdleClose, Termination.Success));
        using var peer = new TcpClient();
        await using (server)
        {
            await peer.ConnectAsync(IPAddress.Loopback, server.Address.Port, timeout.Token);
            var stream = peer.GetStream();
            await stream.WriteAsync("GET / HTTP/1.1\r\nHost: localhost\r\nX-Probe-Call: warmup\r\n\r\n"u8.ToArray(), timeout.Token);
            await stream.ReadExactlyAsync(new byte[66], timeout.Token);
        }
        Assert.Equal("Stopped", Assert.Single(server.Connections).End);
        Assert.Equal(0, await peer.GetStream().ReadAsync(new byte[1], timeout.Token));
    }
}
