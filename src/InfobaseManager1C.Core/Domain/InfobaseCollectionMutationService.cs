namespace InfobaseManager1C.Core.Domain;

public sealed class InfobaseCollectionMutationService
{
    public IReadOnlyList<int> FindRemovalIndexes(
        IReadOnlyList<InfobaseIdentity> current,
        IReadOnlyList<InfobaseIdentity> selected)
    {
        if (selected.Count == 0 || current.Count == 0)
        {
            return Array.Empty<int>();
        }

        var indexes = new List<int>();
        for (var index = 0; index < current.Count; index++)
        {
            if (selected.Any(candidate =>
                    InfobaseIdentityComparer.AreEquivalent(current[index], candidate) ||
                    InfobaseIdentityComparer.IsSameLogicalBase(current[index], candidate)))
            {
                indexes.Add(index);
            }
        }

        return indexes;
    }
}
