using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using HttpRetry.Client;
using HttpRetry.Diagnostics;
using HttpRetry.FaultServer;

namespace HttpRetry.Runner;

public record Scenario(string Id, string Method, ContentMode Content, Fault Fault, bool ExplicitLength = false, int TimeoutMs = 5000, int Calls = 1,
    int? Prefix = null, bool? Deduplicate = null, bool Fingerprint = false);
public record Trial(int Iteration, int SendAsync, Outcome[] Outcomes, Observation[] Events, Connection[] Connections, int[]? Reads, int? Changes, int? Duplicates)
{
    public int RequestStart => Events.Count(e => e.Name == "RequestStart");
    public int RequestHeadersStart => Events.Count(e => e.Name == "RequestHeadersStart");
    public int Tcp => Connections.Length;
    public int Started => Connections.Sum(c => c.StartedRequests);
    public int Complete => Connections.Sum(c => c.Requests.Count);
}

public static class Program
{
    static readonly Scenario[] Matrix = [
        new("T01","GET",ContentMode.None,Fault.Success200),
        new("T02","GET",ContentMode.None,Fault.CloseBeforeHeaders),
        new("T03","GET",ContentMode.Empty,Fault.CloseBeforeHeaders),
        new("T04","GET",ContentMode.Data,Fault.CloseBeforeHeaders),
        new("T05","GET",ContentMode.None,Fault.Status503),
        new("T06","GET",ContentMode.None,Fault.CloseAfterHeaders),
        new("T07","POST",ContentMode.None,Fault.CloseBeforeHeaders),
        new("T08","POST",ContentMode.Data,Fault.CloseBeforeHeaders),
        new("T09","HEAD",ContentMode.None,Fault.CloseBeforeHeaders),
        new("T10","PUT",ContentMode.Data,Fault.CloseBeforeHeaders),
        new("T11","DELETE",ContentMode.None,Fault.CloseBeforeHeaders),
        new("T12","GET",ContentMode.None,Fault.PartialHeaders)
    ];

    static IEnumerable<Scenario> ResearchCases()
    {
        int i = 0;
        foreach (string method in new[] { "GET", "POST", "PUT", "DELETE", "HEAD" })
        {
            foreach (var mode in new[] { ContentMode.None, ContentMode.Empty })
                yield return new($"A{++i:00}", method, mode, Fault.CloseBeforeHeaders, Fingerprint: true);
            if (method is "GET" or "POST")
            {
                yield return new($"A{++i:00}", method, ContentMode.Empty, Fault.CloseBeforeHeaders, ExplicitLength: true, Fingerprint: true);
                yield return new($"A{++i:00}", method, ContentMode.Data, Fault.CloseBeforeHeaders, Fingerprint: true);
            }
        }
        i = 0;
        foreach (int length in new[] { 0, 1, 7, 17, 28, 36, 57, 59, 61 })
            yield return new($"B{++i:00}", "GET", ContentMode.None, Fault.Success200, Prefix: length);
        yield return new("C01", "POST", ContentMode.None, Fault.CloseBeforeHeaders, Deduplicate: false);
        yield return new("C02", "POST", ContentMode.Empty, Fault.CloseBeforeHeaders, Deduplicate: false);
        yield return new("C03", "POST", ContentMode.Data, Fault.CloseBeforeHeaders, Deduplicate: false);
        yield return new("C04", "POST", ContentMode.None, Fault.CloseBeforeHeaders, Deduplicate: true);
    }

    static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    static string Label<T>(T value) where T : Enum => JsonNamingPolicy.KebabCaseLower.ConvertName(value.ToString());
    static T Parse<T>(string value) where T : struct, Enum =>
        Enum.GetValues<T>().Single(x => Label(x) == value);

    public static async Task<Trial> Measure(Scenario scenario, int iteration, CancellationToken token)
    {
        using var listener = new HttpEvents();
        var server = new Server(scenario.Fault, prefix: scenario.Prefix, deduplicate: scenario.Deduplicate, fingerprint: scenario.Fingerprint);
        int[]? reads = null;
        List<Outcome> outcomes = [];
        int calls;
        await using (server)
        {
            using var probe = new Probe(TimeSpan.FromMilliseconds(scenario.TimeoutMs), observeReads: scenario.Prefix.HasValue);
            for (int i = 0; i < scenario.Calls; i++)
            {
                outcomes.Add(await probe.SendAsync(server.Address, scenario.Method, scenario.Content, scenario.ExplicitLength, token, scenario.Deduplicate.HasValue));
                token.ThrowIfCancellationRequested();
            }
            calls = probe.Calls;
            if (scenario.Prefix.HasValue) reads = probe.Reads.ToArray();
        }
        return new(iteration, calls, outcomes.ToArray(), listener.Snapshot(), server.Connections.ToArray(), reads, server.Operations?.Changes, server.Operations?.Duplicates);
    }

    static async Task<JsonElement> Isolated(Scenario scenario, int iteration, CancellationToken token)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        info.ArgumentList.Add("worker");
        info.ArgumentList.Add(scenario.Id);
        info.ArgumentList.Add(iteration.ToString());
        using var worker = Process.Start(info) ?? throw new InvalidOperationException("Worker failed");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            var output = await worker.StandardOutput.ReadToEndAsync(deadline.Token);
            await worker.WaitForExitAsync(deadline.Token);
            if (worker.ExitCode != 0) throw new InvalidOperationException("Worker failed");
            return JsonSerializer.Deserialize<JsonElement>(output);
        }
        finally { if (!worker.HasExited) worker.Kill(); }
    }

    static Scenario Custom(Dictionary<string, string> options)
    {
        var method = options.GetValueOrDefault("--method", "GET").ToUpperInvariant();
        if (method is not ("GET" or "HEAD" or "POST" or "PUT" or "DELETE")) throw new ArgumentException("Invalid method");
        var content = Parse<ContentMode>(options.GetValueOrDefault("--content", "none"));
        var fault = Parse<Fault>(options.GetValueOrDefault("--fault", "success200"));
        string length = options.GetValueOrDefault("--length", "auto");
        if (length is not ("auto" or "explicit") || (length == "explicit" && content == ContentMode.None))
            throw new ArgumentException("Use auto or explicit with empty/data");
        int timeout = int.Parse(options.GetValueOrDefault("--timeout-ms", "5000"));
        int calls = int.Parse(options.GetValueOrDefault("--calls", fault == Fault.KeepAliveThenClose ? "2" : "1"));
        if (timeout is < 1 or > 10000 || calls is < 1 or > 4) throw new ArgumentException("Timeout or call count out of range");
        return new("custom", method, content, fault, length == "explicit", timeout, calls);
    }

    public static async Task<int> Main(string[] args)
    {
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        try
        {
            if (args is ["worker", var id, var index])
            {
                Console.WriteLine(JsonSerializer.Serialize(await Measure(Matrix.Concat(ResearchCases()).Single(s => s.Id == id), int.Parse(index), stop.Token), Json));
                return 0;
            }
            if (args.Length == 0 || args[0] is "help" or "--help" or "list")
            {
                Console.WriteLine("research [--iterations 5] | matrix [--iterations 5] | run [--iterations 1] [--method GET|HEAD|POST|PUT|DELETE] [--content none|empty|data] [--length auto|explicit] [--timeout-ms 1..10000] [--calls 1..4] [--fault NAME]");
                Console.WriteLine("Faults: " + string.Join(", ", Enum.GetValues<Fault>().Select(f => Label(f))));
                foreach (var s in Matrix.Concat(ResearchCases())) Console.WriteLine($"{s.Id} {s.Method} {Label(s.Content)} {Label(s.Fault)} explicit={s.ExplicitLength} prefix={s.Prefix} deduplicate={s.Deduplicate}");
                return 0;
            }
            bool matrix = args[0] is "matrix" or "research";
            if ((!matrix && args[0] != "run") || args.Length % 2 == 0) throw new ArgumentException("Expected run, research or matrix and option/value pairs");
            var options = args.Skip(1).Chunk(2).ToDictionary(a => a[0], a => a[1]);
            if (options.Keys.Any(k => k != "--iterations" && (matrix || k is not ("--method" or "--content" or "--fault" or "--length" or "--timeout-ms" or "--calls"))))
                throw new ArgumentException("Unknown option");
            int count = int.Parse(options.GetValueOrDefault("--iterations", matrix ? "5" : "1"));
            if (count is < 1 or > 100) throw new ArgumentException("Iterations must be 1..100");
            Scenario[] scenarios = args[0] == "research" ? ResearchCases().ToArray() : matrix ? Matrix : [Custom(options)];
            var environment = new
            {
                BuildSdk = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single(x => x.Key == "BuildSdk").Value,
                Runtime = RuntimeInformation.FrameworkDescription,
                HttpAssembly = typeof(HttpClient).Assembly.GetName().Version?.ToString(),
                HttpFile = typeof(HttpClient).Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version,
                HttpInformational = typeof(HttpClient).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                OS = RuntimeInformation.OSDescription,
                Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                HttpVersion = "1.1",
                ProcessPerTrial = matrix
            };
            var folder = Path.Combine("results", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            Console.WriteLine(folder);
            Console.WriteLine("ID      # calls start headers tcp begun full outcome");
            bool failed = false;
            foreach (var s in scenarios)
            {
                var trials = new List<JsonElement>();
                for (int i = 1; i <= count; i++)
                {
                    var t = matrix ? await Isolated(s, i, stop.Token) : JsonSerializer.SerializeToElement(await Measure(s, i, stop.Token), Json);
                    trials.Add(t);
                    int N(string key) => t.GetProperty(key).GetInt32();
                    var outcomes = t.GetProperty("Outcomes").EnumerateArray().Select(o => o.GetProperty("Status").ValueKind == JsonValueKind.Number ?
                        o.GetProperty("Status").ToString() : o.GetProperty("Error").GetProperty("Category").ToString()).ToArray();
                    var ends = t.GetProperty("Connections").EnumerateArray().Select(c => c.GetProperty("End").GetString()).ToArray();
                    Console.WriteLine($"{s.Id,-6} {i,2} {N("SendAsync"),5} {N("RequestStart"),5} {N("RequestHeadersStart"),7} {N("Tcp"),3} {N("Started"),5} {N("Complete"),4} {string.Join(",", outcomes)} {string.Join(",", ends.Distinct())}");
                    failed |= N("SendAsync") != s.Calls || N("RequestStart") == 0 || N("Tcp") == 0 ||
                        ends.Any(x => x is "Deadline" or "Unsupported" or "Rejected" or "IoError" or "Pending") ||
                        (s.Fault != Fault.ImmediateReset && (N("Complete") == 0 || N("RequestHeadersStart") == 0 || N("Started") != N("Complete"))) ||
                        outcomes.Contains("Canceled");
                }
                using var file = new FileStream(Path.Combine(folder, s.Id + ".json"), FileMode.CreateNew);
                JsonSerializer.Serialize(file, new { Environment = environment, Scenario = s, Trials = trials }, Json);
            }
            if (failed) Console.Error.WriteLine("Incomplete measurements or unsupported fault. Inspect JSON.");
            return failed ? 2 : 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"{ex.GetType().Name}: {ex.Message}. See --help.");
            return 1;
        }
    }
}
