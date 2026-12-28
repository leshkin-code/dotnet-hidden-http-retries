# Additional evidence for [dotnet/runtime#86714](https://github.com/dotnet/runtime/issues/86714)

> Private repository. Nothing posted. Before commenting, check the thread, verify both pinned links without signing in and omit this heading and note. Local files — [repro](repro/README.md), [V01–V16](../HTTP-RETRY-006/comparison.md).

---

I first saw unexpected retries in an S3 client with SDK retries set to zero. I reproduced this with just HttpClient and a loopback TcpListener. **The server applied a complete POST four times even without Expect: 100-continue.** Changing only Content from null to an empty ByteArrayContent reduced this to one. Both calls failed.

The [standalone repro](https://github.com/leshkin-code/dotnet-hidden-http-retries/tree/076bf9e3967103e3b2b0a3b4e40e48e9457eac33/experiments/HTTP-RETRY-UPSTREAM-001/repro) uses fresh pools, HTTP/1.1 and one SendAsync per case, without a proxy, redirects, AWS SDK or application retries. Each complete POST increments a counter before Shutdown(Send) with no response bytes. From the repro directory with SDK 11.0.100 and runtime 11.0.0

```sh
dotnet build -c Release
dotnet --fx-version 11.0.0 bin/Release/net11.0/Repro.dll
```

Observed on both Windows x64 and Linux x64 in Docker

| Content | SendAsync | Complete POSTs | Changes | Client |
|---|---:|---:|---:|---|
| null | 1 | 4 | 4 | ResponseEnded |
| new ByteArrayContent([]) | 1 | 1 | 1 | ResponseEnded |

In the separate [matrix](https://github.com/leshkin-code/dotnet-hidden-http-retries/blob/076bf9e3967103e3b2b0a3b4e40e48e9457eac33/experiments/HTTP-RETRY-006/comparison.md), V04/V05 gave 4 vs 1 complete POSTs in all five runs per case on Windows (8.0.33, 9.0.23, 10.0.16, 11.0.0) and Docker Linux (8.0.31, 9.0.0, 10.0.16, 11.0.0). On 11.0.0 the HTTP bytes matched after normalizing the Host port, including Content-Length: 0. With Expect enabled, V10 delivered four complete empty POSTs. Empty content is only a control. V15/V16 illustrate why delivery matters. Four deliveries caused four changes without deduplication and one with it.

On 11.0.0 the [initial EOF](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L652-L664) and [exception mapping](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L909-L945) allow the [pool](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/ConnectionPool/HttpConnectionPool.cs#L517-L538) to retry up to [three more times](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/ConnectionPool/HttpConnectionPool.cs#L25-L30). I see no method check on this path.

[RFC 9110 §9.2.2](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.2.2) advises clients against automatic retries of non-idempotent methods unless they know the semantics are idempotent or know the request was never applied. It also discourages retrying a failed automatic retry (SHOULD NOT). EOF alone leaves the outcome unknown. I'd prefer surfacing that uncertainty unless replay is explicitly allowed. I appreciate the compatibility concerns and would distinguish discarding an idle connection before sending from replay after sending.

1. Does this issue cover the null-content case, and is a fix planned?
2. Is the null vs empty distinction part of a supported contract?
3. Is there a supported way to prevent ambiguous HTTP/1.1 replays? If none exists, could you consider a per-request opt-out or document the limits?
