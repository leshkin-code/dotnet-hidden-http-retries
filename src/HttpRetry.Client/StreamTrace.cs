using System.Collections.Concurrent;
using System.Diagnostics;

namespace HttpRetry.Client;

public record StreamOperation(int StreamId, string Kind, long Start, long End, int Requested,
    int? Bytes, bool CompletedAtCheck, Failure? Error);

public sealed class StreamTrace
{
    readonly ConcurrentQueue<StreamOperation> operations = new();
    int nextStream;
    public StreamOperation[] Snapshot() => operations.OrderBy(o => o.Start).ToArray();

    internal Stream Wrap(Stream inner, Action<int> record) =>
        new TracedStream(inner, record, Interlocked.Increment(ref nextStream), operations);

    sealed class TracedStream(Stream inner, Action<int> record, int id, ConcurrentQueue<StreamOperation> log)
        : ReadObserver(inner, record)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            long start = Stopwatch.GetTimestamp();
            bool completed = false;
            try
            {
                var read = Inner.ReadAsync(buffer, token);
                completed = read.IsCompleted;
                int n = await read.ConfigureAwait(false);
                log.Enqueue(new(id, "Read", start, Stopwatch.GetTimestamp(), buffer.Length, n, completed, null));
                if (!buffer.IsEmpty) Record(n);
                return n;
            }
            catch (Exception ex)
            {
                log.Enqueue(new(id, "Read", start, Stopwatch.GetTimestamp(), buffer.Length, null, completed, Failure.From(ex)));
                throw;
            }
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        {
            long start = Stopwatch.GetTimestamp();
            bool completed = false;
            try
            {
                var write = Inner.WriteAsync(buffer, token);
                completed = write.IsCompleted;
                await write.ConfigureAwait(false);
                log.Enqueue(new(id, "Write", start, Stopwatch.GetTimestamp(), buffer.Length, buffer.Length, completed, null));
            }
            catch (Exception ex)
            {
                log.Enqueue(new(id, "Write", start, Stopwatch.GetTimestamp(), buffer.Length, null, completed, Failure.From(ex)));
                throw;
            }
        }
    }
}
