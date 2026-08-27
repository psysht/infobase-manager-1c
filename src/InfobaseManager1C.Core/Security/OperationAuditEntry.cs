namespace InfobaseManager1C.Core.Security;

public sealed record OperationAuditEntry(
    DateTimeOffset Timestamp,
    string Operation,
    IReadOnlyList<string> ProfileNames,
    int SelectedOperations,
    int SuccessfulOperations,
    int Errors,
    bool CreateBackup,
    IReadOnlyList<OperationAuditDetail>? Details = null);

public sealed record OperationAuditDetail(
    string ProfileName,
    string ItemName,
    string BeforeValue,
    string AfterValue,
    string Status);
