# A single bodyless POST can apply the same operation more than once

Independent local reproduction for [dotnet/runtime#86714](https://github.com/dotnet/runtime/issues/86714). The server completes the operation **before** closing its send side. Both variants send an HTTP/1.1 POST with Content-Length 0. Only the presence of the HttpContent object changes in the client code.

## Run

Copy [Program.cs](Program.cs), [Repro.csproj](Repro.csproj) and [global.json](global.json) into an empty directory. Use the .NET 11 SDK and Microsoft.NETCore.App 11.0.0 x64 for the exact run. No project references, external services or NuGet packages are needed.

```sh
dotnet build -c Release
dotnet --fx-version 11.0.0 bin/Release/net11.0/Repro.dll
```

With a different installed .NET 11 patch, use `dotnet run -c Release` and record the runtime printed by the program. The observations below apply to 11.0.0.

Each variant creates a fresh loopback listener, client and connection pool. A single SendAsync targets /increment with a synthetic operation ID. The server accepts only a bounded zero-length POST, increments an in-memory counter, calls Shutdown(Send) and closes without sending response bytes. No application retry, proxy, redirect or Expect header is configured. The server's accept loop observes additional connections. It never issues requests.

## Observed independently on Windows x64 and Linux x64 in Docker

```text
Content=null error=ResponseEnded
SendAsync=1 completePOSTs=4 changes=4
Content=empty error=ResponseEnded
SendAsync=1 completePOSTs=1 changes=1
```

SDK 11.0.100, Windows 10.0.26300 and Ubuntu 24.04.5 LTS container. The example prints an OS-specific banner first. It fails on an unexpected response, malformed input, timeout or zero deliveries. It deliberately does not assert a particular retry count.

For this non-idempotent operation, I would expect the client to avoid replay once the server may have applied the request. An exception alone cannot establish that the operation was never performed. The two cases have the same failure category but different server state. Adding empty content is a control for this comparison, not a general mitigation.

Relevant implementation in [HttpConnection.SendAsync](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L652-L664) and [HttpConnectionPool](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/ConnectionPool/HttpConnectionPool.cs#L517-L538). This test observes EOF-related application behavior. It makes no claim about TCP flags or other HTTP versions.
