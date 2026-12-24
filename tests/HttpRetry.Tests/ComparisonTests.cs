using HttpRetry.Runner;
using Xunit;

namespace HttpRetry.Tests;

public class ComparisonTests
{
    [Fact]
    public async Task RuntimeMustMatchExactPatchAndTarget()
    {
        // AppContext in testhost describes testhost. Exercise the successful path inside the real worker.
        var start = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            ArgumentList = { "--fx-version", Environment.Version.ToString(), typeof(Program).Assembly.Location, "worker", "V01", "1" }
        };
        start.Environment["HTTP_RETRY_EXPECTED"] = Environment.Version.ToString();
        using var worker = System.Diagnostics.Process.Start(start)!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            string output = await worker.StandardOutput.ReadToEndAsync(deadline.Token);
            await worker.WaitForExitAsync(deadline.Token);
            Assert.Equal(0, worker.ExitCode);
            using var json = System.Text.Json.JsonDocument.Parse(output);
            Assert.Equal(Environment.Version.ToString(), json.RootElement.GetProperty("Worker").GetProperty("Runtime").GetString());
        }
        finally { if (!worker.HasExited) worker.Kill(); }
        Assert.Throws<InvalidOperationException>(() => Program.VerifyRuntime("0.0.0"));
        Assert.Throws<InvalidOperationException>(() => Program.VerifyRuntime(null));
    }

    [Fact]
    public void ComparisonPlansPreserveWarmupAndOperationSemantics()
    {
        var plans = Program.ComparisonCases().ToDictionary(s => s.Id);
        Assert.Equal(Enumerable.Range(1, 16).Select(n => $"V{n:00}"), plans.Keys);
        Assert.Equal(new[] { "V12", "V13" }, plans.Values.Where(p => p.Calls == 2).Select(p => p.Id));
        Assert.True(plans["V14"].Session!.DirectAbort);
        Assert.False(plans["V15"].Deduplicate);
        Assert.True(plans["V16"].Deduplicate);
        Assert.Equal(1, plans["V07"].Prefix);
        Assert.Equal(0, plans["V10"].Expect!.Bytes);
        Assert.Equal(4, plans["V09"].Expect!.Bytes);
    }
}
