# Architecture

The runner owns the experiment lifecycle. The other three libraries have no project dependencies.

- `HttpRetry.FaultServer` binds a TcpListener to 127.0.0.1 port zero. Raw streams let the experiment stop at a specific response byte. Each accept owns a log, deadline and socket. The parser reads to CRLF CRLF without consuming a subsequent request, then reads exactly the declared length. Cancellation stops acceptance and joins handlers before reporting.
- `HttpRetry.Client` builds an exact HTTP/1.1 message for the generated root URI. The host must be the literal IPv4 loopback address. Proxy, redirects and cookies are disabled. Each Probe owns a SocketsHttpHandler with one connection at a time and configurable pool lifetime. The application never retries. Buffered reads expose truncated bodies to the caller.
- `HttpRetry.Diagnostics` listens to System.Net.Http at informational level. A concurrent queue retains event names, connection IDs and status codes. The listener spans client creation through disposal.
- `HttpRetry.Runner` starts each matrix worker from the same executable with a fixed scenario ID and iteration. Each worker runs both endpoints, writes one JSON trial to stdout and exits. The parent enforces a 20-second deadline and records the build SDK from assembly metadata and runtime from its own process. Custom runs avoid process startup overhead.
- `HttpRetry.Tests` exercises stream boundaries and loopback behavior independently of the measured retry count. PowerShell scripts are optional evidence and repository checks. They are outside the execution path.
