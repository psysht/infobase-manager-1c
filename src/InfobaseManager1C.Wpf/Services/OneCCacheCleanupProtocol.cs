using InfobaseManager1C.Core.Maintenance;

namespace InfobaseManager1C.Wpf.Services;

public sealed record OneCCacheSelection(
    string ProfilePath,
    OneCCacheScope Scope,
    bool RequiresElevation = false);

internal enum OneCCacheElevatedOperation
{
    Preview,
    Clear
}

internal sealed record OneCCacheCleanupRequest(
    int Version,
    OneCCacheElevatedOperation Operation,
    IReadOnlyList<OneCCacheSelection> Selections);

public enum OneCCacheCleanupError
{
    None,
    AccessDenied,
    InUse,
    UnsafePath,
    Failed
}

public sealed record OneCCacheProfileResult(
    string ProfilePath,
    OneCCacheScope Scope,
    int CacheDirectories,
    int DeletedFiles,
    long FreedBytes,
    OneCCacheCleanupError Error);

public sealed record OneCCacheInspectionResult(
    string ProfilePath,
    OneCCacheScope Scope,
    int CacheDirectories,
    int Files,
    long Bytes,
    OneCCacheCleanupError Error);

internal sealed record OneCCacheCleanupResponse(
    int Version,
    IReadOnlyList<OneCCacheProfileResult> Results,
    IReadOnlyList<OneCCacheInspectionResult> Inspections,
    string? FatalError = null);
