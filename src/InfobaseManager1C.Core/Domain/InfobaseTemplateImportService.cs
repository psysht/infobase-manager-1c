namespace InfobaseManager1C.Core.Domain;

public sealed class InfobaseTemplateImportService
{
    public InfobaseTemplateImportPreview Preview(
        InfobaseSectionData candidate,
        IReadOnlyList<InfobaseSectionData> templateSections)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(templateSections);

        if (string.IsNullOrWhiteSpace(candidate.Name))
        {
            throw new ArgumentException("The candidate name cannot be empty.", nameof(candidate));
        }

        if (string.IsNullOrWhiteSpace(candidate.Body))
        {
            throw new ArgumentException("The candidate body cannot be empty.", nameof(candidate));
        }

        var exactMatch = templateSections.FirstOrDefault(existing =>
            NamesEqual(existing.Name, candidate.Name) &&
            string.Equals(existing.Body.Trim(), candidate.Body.Trim(), StringComparison.OrdinalIgnoreCase));
        if (exactMatch is not null)
        {
            return new InfobaseTemplateImportPreview(
                InfobaseTemplateImportDisposition.AlreadyExists,
                InfobaseTemplateImportConflictKind.None,
                candidate,
                exactMatch);
        }

        var nameConflict = templateSections.FirstOrDefault(existing =>
            NamesEqual(existing.Name, candidate.Name));
        if (nameConflict is not null)
        {
            return new InfobaseTemplateImportPreview(
                InfobaseTemplateImportDisposition.Conflict,
                InfobaseTemplateImportConflictKind.Name,
                candidate,
                nameConflict);
        }

        var candidateIdentity = ToIdentity(candidate);
        var logicalConflict = templateSections.FirstOrDefault(existing =>
        {
            var existingIdentity = ToIdentity(existing);
            return InfobaseIdentityComparer.IsSameLogicalBase(existingIdentity, candidateIdentity) ||
                   InfobaseIdentityComparer.AreEquivalent(existingIdentity, candidateIdentity);
        });
        if (logicalConflict is not null)
        {
            return new InfobaseTemplateImportPreview(
                InfobaseTemplateImportDisposition.Conflict,
                InfobaseTemplateImportConflictKind.LogicalIdentity,
                candidate,
                logicalConflict);
        }

        return new InfobaseTemplateImportPreview(
            InfobaseTemplateImportDisposition.Add,
            InfobaseTemplateImportConflictKind.None,
            candidate,
            Existing: null);
    }

    private static bool NamesEqual(string left, string right) =>
        string.Equals(left.Trim(), right.Trim(), StringComparison.CurrentCultureIgnoreCase);

    private static InfobaseIdentity ToIdentity(InfobaseSectionData section) => new(
        section.Kind,
        section.ConnectionValue,
        section.Server,
        section.Reference,
        section.Body);
}
