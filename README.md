# Hidden HTTP retries in .NET

How many complete HTTP/1.1 requests can a local server receive from a single buffered `HttpClient.SendAsync`? This educational repository contains the harness and evidence for a technical article.

On Windows x64 with .NET 10.0.16, closing before any response produced **four complete GETs** without content and **one** with empty content. A POST without content also arrived four times, even though its wire length was zero. These observations cover five fresh processes per condition. Runtime versions and failure timing can change the outcome. The internal retry decision remains open.

## Quick start

Install a stable .NET 10 SDK. The runner uses only the base libraries. Restoring the xUnit test project needs NuGet packages or a populated cache. Experiments need no external network, credentials, elevated privileges or separate server.

```sh
dotnet restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet format --verify-no-changes --no-restore
dotnet run -c Release --no-build --project src/HttpRetry.Runner -- list
dotnet run -c Release --no-build --project src/HttpRetry.Runner -- matrix --iterations 5
```

For a single condition, run from the repository root.

```sh
dotnet run --project src/HttpRetry.Runner -- run --method GET --content none --fault close-before-headers --iterations 5
dotnet run --project src/HttpRetry.Runner -- run --method GET --content empty --length explicit --fault close-before-headers --iterations 5
dotnet run --project src/HttpRetry.Runner -- run --method PUT --content data --timeout-ms 3000 --fault close-after-body-part
dotnet run --project src/HttpRetry.Runner -- run --fault keep-alive-then-close --calls 2
```

Use `--help` for names and ranges. Defaults are GET, no content, automatic framing, success200 and 5000 ms. `empty` creates a zero-byte ByteArrayContent and `data` sends four synthetic bytes. Explicit length sets the matching content header and requires content. Automatic mode lets the transport choose headers.

`matrix` runs T01–T12 sequentially in fresh child processes (default five trials per row). `run` defaults to one trial and repeats in the current process. Both accept 1–100 iterations and create a fresh listener and client per trial. Within a trial, `--calls` reuses that client (default two for keep-alive-then-close, one otherwise).

## Reading results

The first line gives the output directory under `results/`. Each series creates a JSON file with `Environment`, `Scenario` and `Trials`. Read `Complete` for server-confirmed requests. Compare with `SendAsync`, `RequestStart`, `RequestHeadersStart`, `Tcp` and `Started`. Inspect `Events`, `Connections` and `Outcomes` for details. Exit 0 includes measured HTTP failures, 1 indicates an execution or input error and 2 flags suspect measurements or unsupported reset configuration.

Only IPv4 loopback, plain HTTP/1.1 and limited fixed-length framing are supported. TCP flags are unverified. See [protocol](docs/protocol.md), [architecture](docs/architecture.md), [limitations](docs/limitations.md), [historical baseline](experiments/HTTP-RETRY-001/README.md) and [matrix results](experiments/HTTP-RETRY-002/README.md).
