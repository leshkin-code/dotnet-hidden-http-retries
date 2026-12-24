using System.Text;
using HttpRetry.Client;
using HttpRetry.FaultServer;
using HttpRetry.Runner;
using Xunit;

namespace HttpRetry.Tests;

[Collection("Process-wide HTTP events")]
public class ResearchTests
{
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public void CountDuplicatesSeparatelyFromEffects(bool deduplicate, int changes)
    {
        var state = new OperationCounter(deduplicate);
        Assert.True(state.Apply("synthetic-1").Applied);
        Assert.True(state.Apply("synthetic-1").Duplicate);
        Assert.Equal(changes, state.Changes);
        Assert.Equal(1, state.Duplicates);
        Assert.True(state.Apply("synthetic-2").Applied);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(17)]
    [InlineData(36)]
    [InlineData(61)]
    public async Task PrefixMatchesClientReads(int length)
    {
        var t = await Program.Measure(new("test", "GET", ContentMode.None, Fault.Success200, Prefix: length), 1, default);
        Assert.NotEmpty(t.Connections);
        Assert.All(t.Connections, c => Assert.Equal(length, c.SentBytes));
        Assert.Equal(length * t.Complete, t.Reads!.Sum());
    }

    [Fact]
    public async Task OperationRequiresSyntheticId()
    {
        var bytes = Encoding.ASCII.GetBytes("POST / HTTP/1.1\r\nHost: localhost\r\nX-Operation-Id: other\r\n\r\n");
        await Assert.ThrowsAsync<InvalidDataException>(() => Parser.ReadAsync(new MemoryStream(bytes), new(), default));
    }

    [Fact]
    public async Task OperationLoggedBeforeClose()
    {
        var t = await Program.Measure(new("test", "POST", ContentMode.Empty, Fault.CloseBeforeHeaders, Deduplicate: true), 1, default);
        Assert.Equal(1, t.Changes);
        Assert.Equal(t.Complete - 1, t.Duplicates);
        Assert.All(t.Connections, c => Assert.Equal("synthetic-1", c.Operation!.OperationId));
    }

    [Fact]
    public async Task DynamicPortIsNormalized()
    {
        var scenario = new Scenario("test", "POST", ContentMode.Data, Fault.Success200, Fingerprint: true);
        var first = await Program.Measure(scenario, 1, default);
        var second = await Program.Measure(scenario, 2, default);
        string? digest = Assert.Single(first.Connections).NormalizedSha256;
        Assert.NotNull(digest);
        Assert.Equal(digest, Assert.Single(second.Connections).NormalizedSha256);
    }
}
