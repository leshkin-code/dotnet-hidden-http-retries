namespace HttpRetry.FaultServer;

public record OperationResult(string OperationId, bool Duplicate, bool Applied);

public sealed class OperationCounter(bool deduplicate)
{
    readonly HashSet<string> seen = [];
    public int Changes { get; private set; }
    public int Duplicates { get; private set; }

    public OperationResult Apply(string id)
    {
        lock (seen)
        {
            bool duplicate = !seen.Add(id);
            if (duplicate) Duplicates++;
            bool apply = !duplicate || !deduplicate;
            if (apply) Changes++;
            return new(id, duplicate, apply);
        }
    }
}
