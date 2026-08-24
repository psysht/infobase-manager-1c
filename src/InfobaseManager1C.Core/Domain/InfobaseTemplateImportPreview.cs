namespace InfobaseManager1C.Core.Domain;

public enum InfobaseTemplateImportDisposition
{
    Add,
    AlreadyExists,
    Conflict
}

public enum InfobaseTemplateImportConflictKind
{
    None,
    Name,
    LogicalIdentity
}

public sealed record InfobaseTemplateImportPreview(
    InfobaseTemplateImportDisposition Disposition,
    InfobaseTemplateImportConflictKind ConflictKind,
    InfobaseSectionData Candidate,
    InfobaseSectionData? Existing);
