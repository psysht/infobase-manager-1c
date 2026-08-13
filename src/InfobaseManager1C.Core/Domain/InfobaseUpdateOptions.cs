namespace InfobaseManager1C.Core.Domain;

public sealed record InfobaseUpdateOptions(
    bool UpdateName,
    bool UpdateReference,
    bool UpdateConnection,
    bool UpdateAdditionalLines);
