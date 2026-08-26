using System.Collections.ObjectModel;
using System.IO;
using InfobaseManager1C.Wpf.Infrastructure;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;

namespace InfobaseManager1C.Wpf.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IbasesParserService _parserService;
    private readonly ShellService _shellService;
    private readonly ProfileService _profileService;
    private IbaseSection? _selectedTemplateSection;
    private string _sourcePath = AppPaths.DefaultListPath;
    private string _templateName = string.Empty;
    private IbaseConnectType _templateConnectType = IbaseConnectType.Server;
    private string _templateServer = string.Empty;
    private string _templateRef = string.Empty;
    private string _templateFilePath = string.Empty;
    private string _templateWebUrl = string.Empty;
    private string _templateAdditionalBody = string.Empty;
    private string _templateRawBody = string.Empty;
    private string _templatePreviewBody = string.Empty;
    private string _statusText = "Готово к работе.";
    private bool _syncUpdateName = true;
    private bool _syncUpdateConnection = true;
    private bool _syncUpdateAdditionalLines = true;
    private bool _isCreatingTemplateItem;
    private WindowsProfileItem? _selectedUserProfile;
    private string? _selectedUserProfileContentHash;

    public MainWindowViewModel(
        IbasesParserService parserService,
        ShellService shellService,
        ProfileService profileService)
    {
        _parserService = parserService;
        _shellService = shellService;
        _profileService = profileService;

        AddableBases = new ObservableCollection<IbaseSection>();
        TemplateSections = new ObservableCollection<IbaseSection>();
        UserProfiles = new ObservableCollection<WindowsProfileItem>();
        UserProfileSections = new ObservableCollection<IbaseSection>();

        RefreshTemplatePreview();
    }

    public void LoadAll()
    {
        SourcePath = AppPaths.DefaultListPath;
        var addableBases = _parserService.ParseAllSections(SourcePath).ToList();
        ApplyCurrentProfileComparison(addableBases);
        ReplaceCollection(AddableBases, addableBases);
        ReplaceCollection(TemplateSections, _parserService.ParseAllSections(AppPaths.DefaultListPath));
        ReloadUserProfiles();
        StatusText = "Список баз загружен.";
    }

    public SyncUpdateOptions BuildSyncUpdateOptions()
    {
        return new SyncUpdateOptions
        {
            UpdateName = SyncUpdateName,
            UpdateRef = false,
            UpdateConnection = SyncUpdateConnection,
            UpdateAdditionalLines = SyncUpdateAdditionalLines
        };
    }

    public void SetStatus(string message) => StatusText = message;

    public string? SelectedUserProfileContentHash => _selectedUserProfileContentHash;

    private static void ReplaceCollection<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var item in source)
        {
            target.Add(item);
        }
    }

    private void ApplyCurrentProfileComparison(IReadOnlyList<IbaseSection> sourceSections)
    {
        try
        {
            var profile = _profileService.GetCurrentProfile();
            var currentProfilePath = _profileService.GetIbasesPath(profile);

            if (!File.Exists(currentProfilePath))
            {
                foreach (var section in sourceSections)
                {
                    section.CurrentProfileStatus = UserProfileComparisonStatus.ProfileListMissing;
                    section.CurrentProfileConnection = string.Empty;
                    section.CurrentProfileBaseName = string.Empty;
                }

                return;
            }

            var currentSections = _parserService.ParseAllSections(currentProfilePath).ToList();
            foreach (var section in sourceSections)
            {
                ApplyCurrentProfileComparison(section, currentSections);
            }
        }
        catch
        {
            foreach (var section in sourceSections)
            {
                section.CurrentProfileStatus = UserProfileComparisonStatus.Error;
                section.CurrentProfileConnection = string.Empty;
                section.CurrentProfileBaseName = string.Empty;
            }
        }
    }

    private static void ApplyCurrentProfileComparison(IbaseSection sourceSection, IReadOnlyList<IbaseSection> currentSections)
    {
        var exactMatch = currentSections.FirstOrDefault(item =>
            IbaseSectionDomainAdapter.AreEquivalent(item, sourceSection));
        if (exactMatch is not null)
        {
            sourceSection.CurrentProfileStatus = UserProfileComparisonStatus.ExactMatch;
            sourceSection.CurrentProfileConnection = exactMatch.ConnectValue;
            sourceSection.CurrentProfileBaseName = exactMatch.Name;
            return;
        }

        var similarMatch = currentSections.FirstOrDefault(item =>
            IbaseSectionDomainAdapter.IsSameLogicalBase(item, sourceSection));
        if (similarMatch is not null)
        {
            sourceSection.CurrentProfileStatus = UserProfileComparisonStatus.Different;
            sourceSection.CurrentProfileConnection = similarMatch.ConnectValue;
            sourceSection.CurrentProfileBaseName = similarMatch.Name;
            return;
        }

        sourceSection.CurrentProfileStatus = UserProfileComparisonStatus.Missing;
        sourceSection.CurrentProfileConnection = string.Empty;
        sourceSection.CurrentProfileBaseName = string.Empty;
    }
}
