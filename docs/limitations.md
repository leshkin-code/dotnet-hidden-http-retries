# Limits of the evidence

- This is a local HTTP/1.1 experiment. No TLS, HTTP/2, HTTP/3, real application side effects or external proxies are modeled. Other local processes could interfere. Use a quiet machine.
- The parser accepts GET, HEAD, PUT, POST and DELETE on / with a single nonempty Host. Header names use ASCII letters, digits and hyphens. Headers including the request line are limited to 8192 bytes and bodies to 65536. Duplicate lengths, invalid lengths, Transfer-Encoding, Expect and Upgrade are rejected. TransferEncoding is null for all accepted requests. Rejected headers are never exported.
- Each listener accepts at most 32 connections. Each connection has a 10-second default deadline and the current fixtures serve at most two requests per connection. The client limits response headers to 8 KiB and buffered bodies to 64 KiB.
- Raw request bytes read and response bytes successfully written remain in memory. JSON exports byte counts and selected metadata. Partial writes on I/O failure are indeterminate. Application writes do not establish peer receipt. F08 reads no bytes by design.
- ShutdownSend and ResetRequested describe socket operations. Exact FIN/RST verification is unsupported by this harness. F08 checks zero-time linger and reports Unsupported if unavailable. No packet capture was performed.
- Events are process-wide. Concurrent unrelated HTTP activity would contaminate counts. Avoid parallel probes. Multi-call totals cannot assign every connection to a unique logical call.
- Five trials on one runtime measure repeatability within a narrow configuration. The observations cannot establish a general retry policy or a safe way to disable retries. The file scan detects common patterns only.
