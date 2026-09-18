namespace InfobaseManager1C.Core.Domain;

public enum InfobaseOperationKind
{
    None,
    AddOrUpdate,
    Delete
}

public sealed record InfobaseOperationPreset
{
    public const int CurrentVersion = 2;

    public int Version { get; init; } = CurrentVersion;
    public InfobaseOperationKind OperationKind { get; init; }
    public bool CreateMissingFiles { get; init; }
    public bool UpdateExistingOnly { get; init; }
    public bool CreateBackup { get; init; } = true;
    public bool UpdateName { get; init; } = true;
    public bool UpdateConnection { get; init; } = true;
    public bool UpdateAdditionalLines { get; init; } = true;
    public IReadOnlyList<InfobaseOperationPresetItem> Items { get; init; } = Array.Empty<InfobaseOperationPresetItem>();
}

public sealed record InfobaseOperationPresetItem(string Target, string ItemName);
