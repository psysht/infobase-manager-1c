namespace InfobaseManager1C.Wpf.Models;

public sealed class TemplateValidationResult
{
    public int TotalSections { get; init; }
    public int ErrorsCount => Errors.Count;
    public int WarningsCount => Warnings.Count;
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public bool HasProblems => ErrorsCount > 0 || WarningsCount > 0;
}
