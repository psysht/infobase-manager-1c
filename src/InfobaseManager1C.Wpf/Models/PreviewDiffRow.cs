using InfobaseManager1C.Wpf.Infrastructure;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Core.Maintenance;

namespace InfobaseManager1C.Wpf.Models;

public sealed class PreviewDiffRow : ObservableObject
{
    private bool _isSelected;

    public string Target { get; init; } = string.Empty;
    public string ProfilePath { get; init; } = string.Empty;
    public string ItemName { get; init; } = string.Empty;
    public string BeforeValue { get; init; } = string.Empty;
    public string AfterValue { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public bool CanSelect { get; init; } = true;
    public IbaseSection? SourceSection { get; init; }
    public IbaseSection? ExistingSection { get; init; }
    public IbasesFileSnapshot? ExpectedFileSnapshot { get; init; }
    public string? ExpectedContentHash { get; init; }
    public bool RequiresElevation { get; init; }
    public OneCCacheScope CacheScope { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string StatusKind
    {
        get
        {
            if (Status.Contains("правами администратора", StringComparison.OrdinalIgnoreCase))
            {
                return "Uac";
            }

            if (Status.StartsWith("Ошибка", StringComparison.OrdinalIgnoreCase) ||
                Status.Contains("Нет файла", StringComparison.OrdinalIgnoreCase) ||
                Status.Contains("не найдена", StringComparison.OrdinalIgnoreCase))
            {
                return "Error";
            }

            if (Status.Contains("Будет", StringComparison.OrdinalIgnoreCase))
            {
                return "Change";
            }

            if (Status.Contains("Уже", StringComparison.OrdinalIgnoreCase) ||
                Status.Contains("Без изменений", StringComparison.OrdinalIgnoreCase))
            {
                return "Ok";
            }

            return "Neutral";
        }
    }
}
