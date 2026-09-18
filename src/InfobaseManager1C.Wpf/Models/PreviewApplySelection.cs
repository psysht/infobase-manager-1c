namespace InfobaseManager1C.Wpf.Models;

public sealed class PreviewApplySelection
{
    public IReadOnlyList<PreviewDiffRow> SelectedRows { get; init; } = Array.Empty<PreviewDiffRow>();
    public bool CreateMissingFiles { get; init; }
    public bool UpdateExistingOnly { get; init; }
    public bool CreateBackup { get; init; } = true;
    public SyncUpdateOptions? SyncOptions { get; init; }
}
