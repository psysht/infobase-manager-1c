using InfobaseManager1C.Core.Maintenance;

namespace InfobaseManager1C.Wpf.Services;

public enum ProfileIbasesMutationError
{
    None,
    AccessDenied,
    FileChanged,
    InvalidRequest,
    Failed
}

public sealed record ProfileIbasesMutationOperationResult(
    string ProfilePath,
    ProfileIbasesMutationResult? Result,
    ProfileIbasesMutationError Error);

public sealed record ProfileIbasesReadOperationResult(
    string ProfilePath,
    ProfileIbasesReadResult? Result,
    ProfileIbasesMutationError Error);

public sealed record ProfileIbasesBackupListOperationResult(
    string ProfilePath,
    IReadOnlyList<ProfileIbasesBackupItemData>? Backups,
    ProfileIbasesMutationError Error);

public sealed record ProfileIbasesBackupRestoreOperationResult(
    string ProfilePath,
    ProfileIbasesBackupRestoreResult? Result,
    ProfileIbasesMutationError Error);

internal enum ProfileIbasesProtocolAction
{
    Read,
    Mutate,
    ListBackups,
    RestoreBackup
}

internal sealed record ProfileIbasesMutationProtocolRequest(
    int Version,
    ProfileIbasesProtocolAction Action,
    IReadOnlyList<ProfileIbasesMutationRequest> Operations,
    IReadOnlyList<string> ProfilePaths,
    string? BackupFileName = null,
    string? ExpectedContentHash = null);

internal sealed record ProfileIbasesMutationProtocolResponse(
    int Version,
    IReadOnlyList<ProfileIbasesMutationOperationResult> Results,
    IReadOnlyList<ProfileIbasesReadOperationResult> ReadResults,
    ProfileIbasesBackupListOperationResult? BackupListResult = null,
    ProfileIbasesBackupRestoreOperationResult? BackupRestoreResult = null,
    string? FatalError = null);
