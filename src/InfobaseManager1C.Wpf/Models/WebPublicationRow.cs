using InfobaseManager1C.Core.WebPublishing;
using InfobaseManager1C.Wpf.Infrastructure;

namespace InfobaseManager1C.Wpf.Models;

public sealed class WebPublicationRow : ObservableObject
{
    private IisWebPublication? _baselinePublication;
    private bool _isSelected;
    private string _status;
    private IisWebPublication _publication;
    private OneCPlatformInstallation? _targetPlatform;

    public WebPublicationRow(IisWebPublication publication, OneCPlatformInstallation? targetPlatform = null)
    {
        _publication = publication;
        _baselinePublication = publication.IsExisting ? publication : null;
        _targetPlatform = targetPlatform;
        _status = publication.IsExisting ? "Опубликована в IIS" : "Черновик";
    }

    public IisWebPublication Publication
    {
        get => _publication;
        set
        {
            if (SetProperty(ref _publication, value))
            {
                RaisePropertyChanged(nameof(Name));
                RaisePropertyChanged(nameof(Platform));
                RaisePropertyChanged(nameof(ApplicationPool));
                RaisePropertyChanged(nameof(ApplicationPoolDisplay));
                RaisePropertyChanged(nameof(Directory));
                RaisePropertyChanged(nameof(HealthCheckUrl));
                RaisePropertyChanged(nameof(Action));
                RaiseChangeStateProperties();
            }
        }
    }

    public OneCPlatformInstallation? TargetPlatform
    {
        get => _targetPlatform;
        set
        {
            if (SetProperty(ref _targetPlatform, value))
            {
                RaisePropertyChanged(nameof(TargetPlatformDisplay));
                RaisePropertyChanged(nameof(Platform));
                RaiseChangeStateProperties();
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public string Name => Publication.Name;
    public string Platform
    {
        get
        {
            var target = TargetPlatform?.DisplayName ?? "Не выбрана";
            if (!Publication.IsExisting || string.IsNullOrWhiteSpace(Publication.CurrentPlatformVersion))
            {
                return target;
            }

            var current = $"{Publication.CurrentPlatformVersion} · " +
                          $"{(Publication.CurrentArchitecture == OneCPlatformArchitecture.X86 ? "x86" : "x64")}";
            return TargetPlatform is not null &&
                   (!string.Equals(Publication.CurrentPlatformVersion, TargetPlatform.Version, StringComparison.OrdinalIgnoreCase) ||
                    Publication.CurrentArchitecture != TargetPlatform.Architecture)
                ? $"{current} → {target}"
                : current;
        }
    }
    public string ApplicationPool => Publication.ApplicationPool;
    public string ApplicationPoolDisplay =>
        _baselinePublication is not null &&
        !string.Equals(_baselinePublication.ApplicationPool, Publication.ApplicationPool, StringComparison.OrdinalIgnoreCase)
            ? $"{_baselinePublication.ApplicationPool} → {Publication.ApplicationPool}"
            : Publication.ApplicationPool;
    public string Directory => Publication.Directory;
    public string HealthCheckUrl => Publication.HealthCheckUrl;
    public string Action => Publication.IsExisting ? "Переопубликовать" : "Создать";
    public string TargetPlatformDisplay => TargetPlatform?.DisplayName ?? "Не выбрана";

    public bool HasPendingChanges => _baselinePublication is null || GetChangeParts().Count > 0;

    public string ChangeSummary
    {
        get
        {
            var changes = GetChangeParts();
            return changes.Count == 0 ? "Без изменения параметров; повторная публикация" : string.Join(Environment.NewLine, changes);
        }
    }

    public string DefaultStatus => !Publication.IsExisting
        ? "Черновик"
        : HasPendingChanges
            ? "Изменена · ожидает применения"
            : "Опубликована в IIS";

    public void AcceptAppliedState()
    {
        _baselinePublication = Publication;
        RaisePropertyChanged(nameof(ApplicationPoolDisplay));
        RaiseChangeStateProperties();
    }

    private List<string> GetChangeParts()
    {
        if (_baselinePublication is null)
        {
            return
            [
                "Создать новую публикацию",
                $"Платформа: {TargetPlatformDisplay}",
                $"Пул IIS: {Publication.ApplicationPool}",
                $"База: {WebPublicationSecurity.RedactConnectionString(Publication.ConnectionString)}"
            ];
        }

        var changes = new List<string>();
        var currentPlatform = $"{_baselinePublication.CurrentPlatformVersion} · " +
                              $"{(_baselinePublication.CurrentArchitecture == OneCPlatformArchitecture.X86 ? "x86" : "x64")}";
        if (TargetPlatform is not null &&
            (!string.Equals(_baselinePublication.CurrentPlatformVersion, TargetPlatform.Version, StringComparison.OrdinalIgnoreCase) ||
             _baselinePublication.CurrentArchitecture != TargetPlatform.Architecture))
        {
            changes.Add($"Платформа: {currentPlatform} → {TargetPlatform.DisplayName}");
        }

        if (!WebPublicationSecurity.RefersToSameInfobase(
                _baselinePublication.ConnectionString,
                Publication.ConnectionString))
        {
            changes.Add(
                $"База: {WebPublicationSecurity.RedactConnectionString(_baselinePublication.ConnectionString)} → " +
                WebPublicationSecurity.RedactConnectionString(Publication.ConnectionString));
        }

        if (!string.Equals(_baselinePublication.ApplicationPool, Publication.ApplicationPool, StringComparison.OrdinalIgnoreCase))
        {
            changes.Add($"Пул IIS: {_baselinePublication.ApplicationPool} → {Publication.ApplicationPool}");
        }

        if (!string.Equals(_baselinePublication.HealthCheckUrl, Publication.HealthCheckUrl, StringComparison.OrdinalIgnoreCase))
        {
            changes.Add($"URL проверки: {_baselinePublication.HealthCheckUrl} → {Publication.HealthCheckUrl}");
        }

        return changes;
    }

    private void RaiseChangeStateProperties()
    {
        RaisePropertyChanged(nameof(HasPendingChanges));
        RaisePropertyChanged(nameof(ChangeSummary));
        RaisePropertyChanged(nameof(DefaultStatus));
    }
}
