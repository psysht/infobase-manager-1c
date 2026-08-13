namespace InfobaseManager1C.Wpf.Models;

public sealed class OperationPreviewResult
{
    public int Checked { get; init; }
    public int WillChange { get; init; }
    public int PlannedItemChanges { get; init; }
    public int PlannedAdds { get; init; }
    public int PlannedUpdates { get; init; }
    public int AlreadyOk { get; init; }
    public int NotFound { get; init; }
    public int NoFile { get; init; }
    public int Errors { get; init; }
    public IReadOnlyList<string> ChangeTargets { get; init; } = Array.Empty<string>();
}
