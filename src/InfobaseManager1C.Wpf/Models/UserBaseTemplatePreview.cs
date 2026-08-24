using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;

namespace InfobaseManager1C.Wpf.Models;

public sealed record UserBaseTemplatePreview(
    InfobaseTemplateImportDisposition Disposition,
    InfobaseTemplateImportConflictKind ConflictKind,
    IbaseSection Candidate,
    IbaseSection? Existing,
    IbasesFileSnapshot ExpectedTemplateSnapshot);
