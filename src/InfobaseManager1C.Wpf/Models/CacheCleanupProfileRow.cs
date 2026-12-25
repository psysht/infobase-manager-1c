using InfobaseManager1C.Wpf.Infrastructure;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace InfobaseManager1C.Wpf.Models;

public sealed class CacheCleanupProfileRow : ObservableObject
{
    private bool _isRoamingSelected;
    private bool _isLocalSelected;
    private bool _canSelectRoaming;
    private bool _canSelectLocal;
    private string _roamingAccessStatus = "Не проверен";
    private string _localAccessStatus = "Не проверен";
    private string _roamingSummary = "Не проверен";
    private string _localSummary = "Не проверен";
    private string _status = "Ожидает проверки";
    private long _roamingBytes;
    private long _localBytes;

    public string Name { get; init; } = string.Empty;
    public string ProfilePath { get; init; } = string.Empty;
    public bool CanSelectRoaming
    {
        get => _canSelectRoaming;
        set => SetProperty(ref _canSelectRoaming, value);
    }

    public bool CanSelectLocal
    {
        get => _canSelectLocal;
        set => SetProperty(ref _canSelectLocal, value);
    }
    public long RoamingBytes
    {
        get => _roamingBytes;
        set => SetProperty(ref _roamingBytes, value);
    }

    public long LocalBytes
    {
        get => _localBytes;
        set => SetProperty(ref _localBytes, value);
    }

    public bool IsRoamingSelected
    {
        get => _isRoamingSelected;
        set => SetProperty(ref _isRoamingSelected, value && CanSelectRoaming);
    }

    public bool IsLocalSelected
    {
        get => _isLocalSelected;
        set => SetProperty(ref _isLocalSelected, value && CanSelectLocal);
    }

    public string RoamingSummary
    {
        get => _roamingSummary;
        set => SetProperty(ref _roamingSummary, value);
    }

    public string RoamingAccessStatus
    {
        get => _roamingAccessStatus;
        set
        {
            if (SetProperty(ref _roamingAccessStatus, value))
            {
                RaisePropertyChanged(nameof(RoamingStatusBrush));
            }
        }
    }

    public string LocalAccessStatus
    {
        get => _localAccessStatus;
        set
        {
            if (SetProperty(ref _localAccessStatus, value))
            {
                RaisePropertyChanged(nameof(LocalStatusBrush));
            }
        }
    }

    public string LocalSummary
    {
        get => _localSummary;
        set => SetProperty(ref _localSummary, value);
    }

    public string Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                RaisePropertyChanged(nameof(StatusBrush));
            }
        }
    }

    public MediaBrush RoamingStatusBrush => GetStatusBrush(RoamingAccessStatus);
    public MediaBrush LocalStatusBrush => GetStatusBrush(LocalAccessStatus);
    public MediaBrush StatusBrush => GetStatusBrush(Status);

    private static MediaSolidColorBrush GetStatusBrush(string status) =>
        status.Contains("требуются права администратора", StringComparison.OrdinalIgnoreCase)
            ? MediaBrushes.DarkOrange
            : status.Contains("ошиб", StringComparison.OrdinalIgnoreCase) ||
              status.Contains("недоступ", StringComparison.OrdinalIgnoreCase)
                ? MediaBrushes.Firebrick
                : status.Contains("доступ", StringComparison.OrdinalIgnoreCase) ||
                  status.Contains("проверен", StringComparison.OrdinalIgnoreCase) ||
                  status.Contains("готов", StringComparison.OrdinalIgnoreCase)
                    ? MediaBrushes.SeaGreen
                    : MediaBrushes.DimGray;
}
