using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace HttpRetry.Runner;

public static partial class Program
{
    static readonly string[] Originals =
        "T01 T02 T03 A05 A06 A08 B02 T05 E02 E09 E17 P09 P06 XN03 C01 C04".Split(' ');

    static IEnumerable<Scenario> HistoricalCases() =>
        Matrix.Concat(ResearchCases()).Concat(ExpectCases).Concat(ConnectionCases).Concat(AbortiveCases());

    public static IEnumerable<Scenario> ComparisonCases() =>
        Originals.Select((id, i) => HistoricalCases().Single(s => s.Id == id) with { Id = $"V{i + 1:00}" });

    public static string VerifyRuntime(string? expected)
    {
        string actual = Environment.Version.ToString();
        if (expected != actual || AppContext.TargetFrameworkName != $".NETCoreApp,Version=v{Environment.Version.Major}.0")
            throw new InvalidOperationException($"Expected --runtime x.y.z matching TFM and actual {actual}");
        return actual;
    }

    static object Identity()
    {
        var http = typeof(HttpClient).Assembly;
        var runner = typeof(Program).Assembly;
        return new
        {
            Runtime = Environment.Version.ToString(),
            Framework = AppContext.TargetFrameworkName,
            OS = RuntimeInformation.OSDescription,
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            HttpAssembly = http.GetName().Version?.ToString(),
            HttpFile = http.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version,
            HttpInformational = http.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            HttpSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(http.Location))),
            RunnerSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(runner.Location))),
            Configuration = runner.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration,
            BuildSdk = runner.GetCustomAttributes<AssemblyMetadataAttribute>().Single(x => x.Key == "BuildSdk").Value,
            HttpVersion = "1.1",
            StopwatchFrequency = System.Diagnostics.Stopwatch.Frequency
        };
    }

    static bool IsComparison(string id) => id.StartsWith('V');

    static async Task WriteWorker(string id, int iteration, CancellationToken token)
    {
        if (!IsComparison(id))
        {
            Console.WriteLine(JsonSerializer.Serialize(await Measure(HistoricalCases().Single(s => s.Id == id), iteration, token), Json));
            return;
        }

        var scenario = ComparisonCases().Single(s => s.Id == id);
        VerifyRuntime(Environment.GetEnvironmentVariable("HTTP_RETRY_EXPECTED"));
        var identity = Identity();
        var result = await Measure(scenario, iteration, token);
        Console.WriteLine(JsonSerializer.Serialize(result with { Worker = identity, CaseId = id }, Json));
    }
}
