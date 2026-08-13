namespace InfobaseManager1C.Wpf.Models;

public sealed class OperationResult
{
    public int Checked { get; init; }
    public int Changed { get; init; }
    public int Added { get; init; }
    public int Updated { get; init; }
    public int AlreadyOk { get; init; }
    public int NotFound { get; init; }
    public int NoFile { get; init; }
    public int Errors { get; init; }
    public string LogPath { get; init; } = string.Empty;
}
