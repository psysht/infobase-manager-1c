using InfobaseManager1C.Wpf.Infrastructure;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;

namespace InfobaseManager1C.Wpf.Models;

public sealed class WindowsProfileItem : ObservableObject
{
    private bool _hasIbasesFile;
    private bool _isIbasesStatusVerified;
    private bool _requiresElevationForIbases;
    public string Name { get; init; } = string.Empty;
    public string ProfilePath { get; init; } = string.Empty;
    public string IbasesPath { get; init; } = string.Empty;
    public bool HasIbasesFile
    {
        get => _hasIbasesFile;
        set
        {
            if (SetProperty(ref _hasIbasesFile, value))
            {
                RaisePropertyChanged(nameof(FileStatusLabel));
                RaisePropertyChanged(nameof(FileStatusBrush));
            }
        }
    }

    public bool IsIbasesStatusVerified
    {
        get => _isIbasesStatusVerified;
        set
        {
            if (SetProperty(ref _isIbasesStatusVerified, value))
            {
                RaisePropertyChanged(nameof(FileStatusLabel));
                RaisePropertyChanged(nameof(FileStatusBrush));
            }
        }
    }

    public bool RequiresElevationForIbases
    {
        get => _requiresElevationForIbases;
        set
        {
            if (SetProperty(ref _requiresElevationForIbases, value))
            {
                RaisePropertyChanged(nameof(FileStatusLabel));
                RaisePropertyChanged(nameof(FileStatusBrush));
            }
        }
    }

    public string FileStatusLabel => RequiresElevationForIbases && !IsIbasesStatusVerified
        ? "Нет доступа — требуются права администратора"
        : RequiresElevationForIbases
            ? HasIbasesFile
                ? "Файл найден · нужны права администратора"
                : "Файл не найден · проверено с правами администратора"
        : !IsIbasesStatusVerified
            ? "Проверяется доступ к файлу"
        : HasIbasesFile
            ? "Файл ibases.v8i найден"
            : "Файл ibases.v8i не найден";
    public MediaBrush FileStatusBrush => RequiresElevationForIbases && !IsIbasesStatusVerified
        ? MediaBrushes.DarkOrange
        : IsIbasesStatusVerified
            ? MediaBrushes.SeaGreen
            : MediaBrushes.DimGray;
    public string DisplayLabel => Name;
}
