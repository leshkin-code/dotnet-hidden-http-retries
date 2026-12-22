# Measurement protocol

One logical call increments SendAsync immediately before invoking HttpClient. RequestStart marks a runtime operation. RequestHeadersStart signals an attempt to write request headers. Neither event proves delivery. Tcp counts successful accepts. Started counts request boundaries where the parser consumed at least one byte, including incomplete messages. Complete requires a valid request line, headers and the entire declared body.

Connection IDs in events belong to the runtime. IDs in Connections are local accept ordinals. Compare counts independently. There is no shared identifier. Outcomes follow call order. Status is available only after buffered completion. ResponseHeadersStop may record a status even if reading the body fails. Error trees preserve types and categories without messages or stacks.

| ID | CLI fault | Server action |
|---|---|---|
| F01 | success200 | 200 with four bytes |
| F02 | status503 | 503 with four bytes |
| F03 | close-before-headers | Read the entire request, send zero bytes |
| F04 | close-after-headers | Declare four bytes, send headers only |
| F05 | partial-headers | Stop inside the Content-Length field name |
| F06 | close-after-body-part | Send two of four bytes |
| F07 | keep-alive-then-close | Return 200 on the first request per connection, close before answering the second |
| F08 | immediate-reset | Request abortive close immediately after accept, before parsing |

HEAD always omits response content. F04 and F06 therefore produce valid HEAD responses. F07 starts over on a new connection. F01–F06 and the second F07 request use Shutdown(Send) followed by disposal.

Run the matrix from the root as described in the README. To audit a saved series use `pwsh -File scripts/check-matrix.ps1 -Directory results/<directory> -Iterations 5`. Without arguments it checks the archived series. The script checks fixture lengths, counters, framing and termination without fixing a retry count.
