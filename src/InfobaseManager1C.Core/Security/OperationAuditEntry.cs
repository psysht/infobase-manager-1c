namespace InfobaseManager1C.Core.Security;

public sealed record OperationAuditEntry(
    DateTimeOffset Timestamp,
    string Operation,
    IReadOnlyList<string> ProfileNames,
    int SelectedOperations,
    int SuccessfulOperations,
    int Errors,
    bool CreateBackup);
