namespace InfobaseManager1C.Wpf.Models;

public sealed class BackupFileItem
{
    public string FullPath { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public DateTime ModifiedAt { get; init; }
    public long SizeBytes { get; init; }

    public string ModifiedAtLabel => ModifiedAt.ToString("dd.MM.yyyy HH:mm:ss");
    public string SizeLabel => SizeBytes < 1024
        ? $"{SizeBytes} Б"
        : $"{SizeBytes / 1024d:N1} КБ";
}
