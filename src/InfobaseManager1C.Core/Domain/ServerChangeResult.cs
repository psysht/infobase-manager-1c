namespace InfobaseManager1C.Core.Domain;

public sealed record ServerChangeResult(string Content, int FoundCount, int ChangedCount)
{
    public bool WasFound => FoundCount > 0;
    public bool HasChanges => ChangedCount > 0;
}
