using System.Net;
using System.Net.Http.Json;

var builder = WebApplication.CreateSlimBuilder();
builder.Configuration.Sources.Clear();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
await using var app = builder.Build();
var plain = new Counter();
var guarded = new Counter();
app.MapPost("/plain", (Command command) => plain.Apply(command, false));
app.MapPost("/guarded", (Command command) => guarded.Apply(command, true));

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
await app.StartAsync(deadline.Token);
try
{
    var address = new Uri(app.Urls.Single());
    if (address.Host != "127.0.0.1" || address.Scheme != "http") throw new InvalidOperationException();
    using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    { BaseAddress = address };

    async Task<Receipt> Send(string route)
    {
        using var response = await client.PostAsJsonAsync(route, new Command("demo-1", 1), deadline.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Receipt>(deadline.Token) ?? throw new InvalidDataException();
    }

    foreach (string route in new[] { "plain", "guarded" })
    {
        var first = await Send(route);
        var second = await Send(route);
        var counter = route == "plain" ? plain : guarded;
        Console.WriteLine($"{route} received={counter.Received} changes={counter.Changes} results={first.Value},{second.Value}");
        if (counter.Received != 2 || first.Value != 1 || second.Value != (route == "plain" ? 2 : 1) ||
            counter.Changes != second.Value) throw new InvalidOperationException();
    }
    using var conflict = await client.PostAsJsonAsync("guarded", new Command("demo-1", 2), deadline.Token);
    Console.WriteLine($"changedParameters={(int)conflict.StatusCode}");
    if (conflict.StatusCode != HttpStatusCode.Conflict || guarded.Changes != 1) throw new InvalidOperationException();
}
finally { await app.StopAsync(); }

record Command(string Id, int Amount);
record Receipt(int Value);

// One synthetic client and one operation type. State lives only in this process.
sealed class Counter
{
    readonly Dictionary<string, (int Amount, Receipt Result)> saved = new();
    int value;
    public int Received { get; private set; }
    public int Changes { get; private set; }

    public IResult Apply(Command command, bool deduplicate)
    {
        if (command.Id != "demo-1" || command.Amount is not (1 or 2)) return Results.BadRequest();
        lock (saved)
        {
            Received++;
            if (deduplicate && saved.TryGetValue(command.Id, out var previous))
                return previous.Amount == command.Amount ? Results.Ok(previous.Result) : Results.Conflict();

            value += command.Amount;
            Changes++;
            var result = new Receipt(value);
            if (deduplicate) saved.Add(command.Id, (command.Amount, result));
            return Results.Ok(result);
        }
    }
}
