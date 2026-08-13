namespace InfobaseManager1C.Wpf.Models;

public sealed class WindowsProfileItem
{
    public string Name { get; init; } = string.Empty;
    public string ProfilePath { get; init; } = string.Empty;
    public string IbasesPath { get; init; } = string.Empty;
    public bool HasIbasesFile { get; init; }

    public string FileStatusLabel => HasIbasesFile ? "Файл ibases.v8i найден" : "Файл ibases.v8i не найден";
    public string DisplayLabel => Name;
}
