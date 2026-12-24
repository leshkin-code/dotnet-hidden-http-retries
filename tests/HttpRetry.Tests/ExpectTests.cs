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
public class ExpectTests
{
    const string Headers = "POST / HTTP/1.1\r\nHost: localhost\r\nContent-Length: 4\r\nExpect: 100-continue\r\n\r\n";
    const string Interim = "HTTP/1.1 100 Continue\r\n\r\n";

    [Fact]
    public async Task HeadersLeaveBodyUnread()
    {
        using var input = new MemoryStream(Encoding.ASCII.GetBytes(Headers + "test"));
        var request = await Parser.ReadHeadersAsync(input, new(), default, allowExpect: true);
        Assert.True(request!.ExpectContinue);
        Assert.Equal(Headers.Length, input.Position);
        Assert.Equal(4, request.ContentLength);
    }

    [Theory]
    [InlineData("100-continue", false)]
    [InlineData("other", true)]
    [InlineData("100-continue\r\nExpect: 100-continue", true)]
    [InlineData("100-continue, other", true)]
    public async Task RestrictedHandshake(string value, bool enabled)
    {
        using var input = new MemoryStream(Encoding.ASCII.GetBytes(Headers.Replace("100-continue", value)));
        await Assert.ThrowsAsync<InvalidDataException>(() => Parser.ReadHeadersAsync(input, new(), default, enabled));
    }

    [Theory]
    [InlineData(ExpectAction.ContinueClose, 4)]
    [InlineData(ExpectAction.ContinuePartial, 1)]
    public async Task InterimPrecedesBody(ExpectAction action, int bytes)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var server = new Server(Fault.ExpectExchange, exchange: action);
        await using (server)
        {
            using var peer = new TcpClient();
            await peer.ConnectAsync(IPAddress.Loopback, server.Address.Port, timeout.Token);
            var stream = peer.GetStream();
            await stream.WriteAsync(Encoding.ASCII.GetBytes(Headers), timeout.Token);
            byte[] reply = new byte[Interim.Length];
            await stream.ReadExactlyAsync(reply, timeout.Token);
            Assert.Equal(Interim, Encoding.ASCII.GetString(reply));
            await stream.WriteAsync(new byte[bytes], timeout.Token);
            Assert.Equal(0, await stream.ReadAsync(reply, timeout.Token));
        }
        var c = Assert.Single(server.Connections);
        Assert.Equal(bytes, c.Exchange!.BodyBytes);
        Assert.Equal(bytes == 4 ? 1 : 0, c.Requests.Count);
        Assert.Equal("ShutdownSend", c.End);
    }

    [Fact]
    public async Task EarlyFinalIsRecordedWithoutInterim()
    {
        var scenario = new Scenario("test", "POST", ContentMode.Data, Fault.ExpectExchange,
            Expect: new(ExpectAction.Final200, 4, true, 2500));
        var t = await Program.Measure(scenario, 1, default);
        Assert.Equal(200, Assert.Single(t.Outcomes).Status);
        var stages = Assert.Single(t.Connections).Exchange!.Stages;
        Assert.DoesNotContain(stages, s => s.Name == "Interim");
        Assert.Contains(stages, s => s.Name == "Final" && s.Status == 200);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(t));
        Assert.Equal(t.HeaderBlocks, json.RootElement.GetProperty("HeaderBlocks").GetInt32());
        Assert.True(json.RootElement.GetProperty("ReadSamples")[0].GetProperty("Tick").GetInt64() > 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StopOrExpireWhileAwaitingBody(bool cancel)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var server = new Server(Fault.ExpectExchange, TimeSpan.FromMilliseconds(cancel ? 10000 : 500), exchange: ExpectAction.ContinueClose);
        using var peer = new TcpClient();
        await using (server)
        {
            await peer.ConnectAsync(IPAddress.Loopback, server.Address.Port, timeout.Token);
            var stream = peer.GetStream();
            await stream.WriteAsync(Encoding.ASCII.GetBytes(Headers), timeout.Token);
            await stream.ReadExactlyAsync(new byte[Interim.Length], timeout.Token);
            if (!cancel) await server.WaitForExchangesAsync(timeout.Token);
        }
        Assert.Equal(cancel ? "Stopped" : "Deadline", Assert.Single(server.Connections).End);
        Assert.Equal(0, await peer.GetStream().ReadAsync(new byte[1], timeout.Token));
    }
}
