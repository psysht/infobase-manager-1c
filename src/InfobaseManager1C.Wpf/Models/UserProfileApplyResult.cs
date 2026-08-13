namespace InfobaseManager1C.Wpf.Models;

public sealed class UserProfileApplyResult
{
    public int Added { get; init; }
    public int Updated { get; init; }
    public int Unchanged { get; init; }
    public string BackupPath { get; init; } = string.Empty;
}
