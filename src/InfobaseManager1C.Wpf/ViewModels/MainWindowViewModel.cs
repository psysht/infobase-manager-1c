using System.Collections.ObjectModel;
using System.IO;
using InfobaseManager1C.Wpf.Infrastructure;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;

namespace InfobaseManager1C.Wpf.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private static readonly InfobaseCollectionMutationService CollectionMutations = new();
    private readonly IbasesParserService _parserService;
    private readonly IbaseMutationService _mutationService;
    private readonly ConfigService _configService;
    private readonly ShellService _shellService;
    private readonly ProfileService _profileService;
    private readonly string _appDirectory;
    private AppConfig _config;
    private IbaseSection? _selectedServerBase;
    private IbaseSection? _selectedTemplateSection;
    private string _sourcePath = AppPaths.DefaultListPath;
    private string _targetRef = string.Empty;
    private string _newServer = string.Empty;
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
    private bool _applyServerToAllProfiles;
    private bool _addBasesToAllProfiles;
    private bool _syncUpdateName = true;
    private bool _syncUpdateRef;
    private bool _syncUpdateConnection = true;
    private bool _syncUpdateAdditionalLines = true;
    private bool _isCreatingTemplateItem;
    private WindowsProfileItem? _selectedUserProfile;

    public MainWindowViewModel(
        IbasesParserService parserService,
        IbaseMutationService mutationService,
        ConfigService configService,
        ShellService shellService,
        ProfileService profileService)
    {
        _parserService = parserService;
        _mutationService = mutationService;
        _configService = configService;
        _shellService = shellService;
        _profileService = profileService;
        _appDirectory = AppPaths.AppDirectory;
        _config = _configService.Load();

        ServerBases = new ObservableCollection<IbaseSection>();
        AddableBases = new ObservableCollection<IbaseSection>();
        TemplateSections = new ObservableCollection<IbaseSection>();
        UserProfiles = new ObservableCollection<WindowsProfileItem>();
        UserProfileSections = new ObservableCollection<IbaseSection>();

        TargetRef = _config.LastTargetRef;
        NewServer = string.Empty;
        RefreshTemplatePreview();
    }

    public void LoadAll()
    {
        SourcePath = AppPaths.DefaultListPath;
        ReplaceCollection(ServerBases, _parserService.ParseServerSections(SourcePath));
        var addableBases = _parserService.ParseAllSections(SourcePath).ToList();
        ApplyCurrentProfileComparison(addableBases);
        ReplaceCollection(AddableBases, addableBases);
        ReplaceCollection(TemplateSections, _parserService.ParseAllSections(AppPaths.DefaultListPath));
        ReloadUserProfiles();
        StatusText = "Список баз загружен.";
    }

    public void ReloadUserProfiles()
    {
        var previousPath = SelectedUserProfile?.ProfilePath;
        var currentProfilePath = _profileService.GetCurrentProfile().FullName;
        var profiles = _profileService
            .GetAllProfiles()
            .Select(profile =>
            {
                var ibasesPath = _profileService.GetIbasesPath(profile);
                return new WindowsProfileItem
                {
                    Name = profile.Name,
                    ProfilePath = profile.FullName,
                    IbasesPath = ibasesPath,
                    HasIbasesFile = File.Exists(ibasesPath)
                };
            })
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        ReplaceCollection(UserProfiles, profiles);

        SelectedUserProfile = UserProfiles.FirstOrDefault(item =>
                                  string.Equals(item.ProfilePath, previousPath, StringComparison.OrdinalIgnoreCase)) ??
                              UserProfiles.FirstOrDefault(item =>
                                  string.Equals(item.ProfilePath, currentProfilePath, StringComparison.OrdinalIgnoreCase)) ??
                              UserProfiles.FirstOrDefault();
    }

    public void OpenSelectedUserProfileFile()
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        _shellService.OpenInNotepad(SelectedUserProfile.IbasesPath);
    }

    public string CreateSelectedUserIbasesFile()
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        if (File.Exists(SelectedUserProfile.IbasesPath))
        {
            throw new InvalidOperationException("У выбранного пользователя уже есть файл ibases.v8i.");
        }

        var createdPath = SelectedUserProfile.IbasesPath;
        _parserService.SaveSections(Array.Empty<IbaseSection>(), createdPath, createBackup: false);
        ReloadUserProfiles();
        StatusText = $"Создан пустой файл ibases.v8i для пользователя Windows: {SelectedUserProfile?.Name}.";
        return createdPath;
    }

    public string DeleteBasesFromSelectedUserProfile(IReadOnlyList<IbaseSection> sections, bool createBackup = true)
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        if (!SelectedUserProfile.HasIbasesFile || !File.Exists(SelectedUserProfile.IbasesPath))
        {
            throw new InvalidOperationException("У выбранного пользователя не найден файл ibases.v8i.");
        }

        if (sections.Count == 0)
        {
            throw new InvalidOperationException("Выберите хотя бы одну базу для удаления.");
        }

        var currentSections = _parserService.ParseAllSections(SelectedUserProfile.IbasesPath).ToList();
        var removedCount = 0;

        foreach (var selectedSection in sections)
        {
            var index = currentSections.FindIndex(item =>
                string.Equals(item.Name.Trim(), selectedSection.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) &&
                string.Equals(item.Body.Trim(), selectedSection.Body.Trim(), StringComparison.OrdinalIgnoreCase));

            if (index >= 0)
            {
                currentSections.RemoveAt(index);
                removedCount++;
            }
        }

        if (removedCount == 0)
        {
            throw new InvalidOperationException("Не удалось найти выбранные записи в файле пользователя.");
        }

        _parserService.SaveSections(currentSections, SelectedUserProfile.IbasesPath, createBackup);
        ReloadUserProfiles();
        StatusText = $"Удалено баз у пользователя Windows: {removedCount}.";
        return createBackup ? FindLatestBackup(SelectedUserProfile.IbasesPath) : string.Empty;
    }

    public string SaveUserProfileSection(IbaseSection? originalSection, IbaseSection updatedSection, bool createBackup = true)
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        if (!SelectedUserProfile.HasIbasesFile || !File.Exists(SelectedUserProfile.IbasesPath))
        {
            throw new InvalidOperationException("У выбранного пользователя не найден файл ibases.v8i.");
        }

        var currentSections = _parserService.ParseAllSections(SelectedUserProfile.IbasesPath).ToList();
        var replacementIndex = originalSection is null
            ? -1
            : currentSections.FindIndex(item =>
                string.Equals(item.Name.Trim(), originalSection.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) &&
                string.Equals(item.Body.Trim(), originalSection.Body.Trim(), StringComparison.OrdinalIgnoreCase));

        var currentReplacingSection = replacementIndex >= 0 ? currentSections[replacementIndex] : null;
        var conflict = currentSections.FirstOrDefault(item =>
            !ReferenceEquals(item, currentReplacingSection) &&
            IbaseSectionDomainAdapter.IsSameLogicalBase(item, updatedSection));

        if (conflict is not null)
        {
            throw new InvalidOperationException($"У пользователя уже есть база с таким же идентификатором: {conflict.Name}");
        }

        if (replacementIndex >= 0)
        {
            currentSections[replacementIndex] = updatedSection;
        }
        else
        {
            currentSections.Add(updatedSection);
        }

        _parserService.SaveSections(currentSections, SelectedUserProfile.IbasesPath, createBackup);
        ReloadUserProfiles();
        StatusText = replacementIndex >= 0
            ? $"База пользователя Windows сохранена: {updatedSection.Name}."
            : $"База пользователя Windows добавлена: {updatedSection.Name}.";
        return createBackup ? FindLatestBackup(SelectedUserProfile.IbasesPath) : string.Empty;
    }

    public UserProfileApplyResult AddTemplateSectionsToSelectedUserProfile(
        IReadOnlyList<IbaseSection> sections,
        bool createBackup = true)
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        if (!SelectedUserProfile.HasIbasesFile || !File.Exists(SelectedUserProfile.IbasesPath))
        {
            throw new InvalidOperationException("У выбранного пользователя не найден файл ibases.v8i.");
        }

        if (sections.Count == 0)
        {
            throw new InvalidOperationException("Выберите хотя бы одну базу из эталона.");
        }

        var currentSections = _parserService.ParseAllSections(SelectedUserProfile.IbasesPath).ToList();
        var added = 0;
        var updated = 0;
        var unchanged = 0;
        var options = new SyncUpdateOptions
        {
            UpdateName = true,
            UpdateRef = false,
            UpdateConnection = true,
            UpdateAdditionalLines = true
        };

        foreach (var section in sections)
        {
            var matchIndex = currentSections.FindIndex(item =>
                IbaseSectionDomainAdapter.IsSameLogicalBase(item, section));
            if (matchIndex < 0)
            {
                currentSections.Add(IbaseSectionDomainAdapter.Clone(section));
                added++;
                continue;
            }

            var merged = IbaseSectionDomainAdapter.Merge(currentSections[matchIndex], section, options);
            if (IbaseSectionDomainAdapter.AreExactlySame(currentSections[matchIndex], merged))
            {
                unchanged++;
                continue;
            }

            currentSections[matchIndex] = merged;
            updated++;
        }

        _parserService.SaveSections(currentSections, SelectedUserProfile.IbasesPath, createBackup);
        ReloadUserProfiles();
        StatusText = $"Добавление из эталона завершено. Добавлено: {added}, обновлено: {updated}.";
        return new UserProfileApplyResult
        {
            Added = added,
            Updated = updated,
            Unchanged = unchanged,
            BackupPath = createBackup ? FindLatestBackup(SelectedUserProfile.IbasesPath) : string.Empty
        };
    }

    public MultiProfileDeleteResult DeleteBasesFromProfiles(
        IReadOnlyList<WindowsProfileItem> profiles,
        IReadOnlyList<IbaseSection> sections,
        bool createBackup = true,
        IReadOnlyDictionary<string, IbasesFileSnapshot>? expectedSnapshots = null,
        bool reloadProfiles = true,
        CancellationToken cancellationToken = default)
    {
        if (profiles.Count == 0)
        {
            throw new InvalidOperationException("Выберите хотя бы одного пользователя Windows.");
        }

        if (sections.Count == 0)
        {
            throw new InvalidOperationException("Выберите хотя бы одну базу из источника.");
        }

        var distinctProfiles = profiles
            .GroupBy(item => item.ProfilePath, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        var result = new MultiProfileDeleteResult
        {
            ProfilesChecked = distinctProfiles.Count
        };

        foreach (var profile in distinctProfiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (!profile.HasIbasesFile || !File.Exists(profile.IbasesPath))
                {
                    result.ProfilesWithoutFile++;
                    result.ProfileStatuses[profile.ProfilePath] = "Пропущен: нет файла";
                    continue;
                }

                IbasesFileSnapshot? expectedSnapshot = null;
                expectedSnapshots?.TryGetValue(profile.ProfilePath, out expectedSnapshot);
                var currentSections = _parserService.ParseAllSections(profile.IbasesPath, expectedSnapshot).ToList();
                var removalIndexes = CollectionMutations.FindRemovalIndexes(
                    currentSections.Select(IbaseSectionDomainAdapter.ToIdentity).ToList(),
                    sections.Select(IbaseSectionDomainAdapter.ToIdentity).ToList());
                for (var index = removalIndexes.Count - 1; index >= 0; index--)
                {
                    currentSections.RemoveAt(removalIndexes[index]);
                }

                var removedHere = removalIndexes.Count;

                if (removedHere == 0)
                {
                    result.ProfilesUnchanged++;
                    result.ProfileStatuses[profile.ProfilePath] = "Без изменений";
                    continue;
                }

                _parserService.SaveSections(currentSections, profile.IbasesPath, createBackup);
                result.ProfilesChanged++;
                result.BasesRemoved += removedHere;
                result.ProfileStatuses[profile.ProfilePath] = $"Удалено баз: {removedHere}";

                var backupPath = createBackup ? FindLatestBackup(profile.IbasesPath) : string.Empty;
                if (!string.IsNullOrWhiteSpace(backupPath))
                {
                    result.BackupPaths.Add(backupPath);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                result.Errors++;
                result.ProfileStatuses[profile.ProfilePath] = $"Ошибка: {ex.Message}";
            }
        }

        if (reloadProfiles)
        {
            ReloadUserProfiles();
            StatusText = $"Удаление баз завершено. Изменено пользователей: {result.ProfilesChanged}.";
        }
        return result;
    }

    public IbasesFileSnapshot CaptureIbasesSnapshot(string path)
    {
        return _parserService.CaptureSnapshot(path);
    }

    public void SelectServerBase(IbaseSection? section)
    {
        _selectedServerBase = section;
        if (section is null)
        {
            return;
        }

        TargetRef = section.Ref;
    }

    public OperationResult ChangeServer()
    {
        if (string.IsNullOrWhiteSpace(TargetRef) || string.IsNullOrWhiteSpace(NewServer))
        {
            throw new InvalidOperationException("Заполните Ref базы и новый сервер (Srvr).");
        }

        var result = ApplyServerToAllProfiles
            ? _mutationService.ChangeServerForAllProfiles(TargetRef.Trim(), NewServer.Trim(), _appDirectory)
            : _mutationService.ChangeServerForCurrentProfile(TargetRef.Trim(), NewServer.Trim(), _appDirectory);

        _config.LastTargetRef = TargetRef.Trim();
        _config.LastNewServer = NewServer.Trim();
        _configService.Save(_config);
        ApplyServerValueToVisibleLists(TargetRef.Trim(), NewServer.Trim());
        StatusText = $"Сервер для базы '{TargetRef.Trim()}' обновлен на '{NewServer.Trim()}'.";
        return result;
    }

    public OperationResult AddBases(IReadOnlyList<IbaseSection> sections)
    {
        if (sections.Count == 0)
        {
            throw new InvalidOperationException("Выберите хотя бы одну базу для синхронизации.");
        }

        var options = BuildSyncUpdateOptions();

        var result = AddBasesToAllProfiles
            ? _mutationService.AddBasesToAllProfiles(sections, options, _appDirectory)
            : _mutationService.AddBasesToCurrentProfile(sections, options, _appDirectory);

        StatusText = $"Добавление и изменение баз завершено. Изменено пользователей: {result.Changed}.";
        return result;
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

    private void LoadSelectedUserProfileSections()
    {
        if (SelectedUserProfile is null)
        {
            ReplaceCollection(UserProfileSections, Array.Empty<IbaseSection>());
            return;
        }

        if (!SelectedUserProfile.HasIbasesFile || !File.Exists(SelectedUserProfile.IbasesPath))
        {
            ReplaceCollection(UserProfileSections, Array.Empty<IbaseSection>());
            return;
        }

        ReplaceCollection(UserProfileSections, _parserService.ParseAllSections(SelectedUserProfile.IbasesPath));
    }

    private static void ReplaceCollection<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var item in source)
        {
            target.Add(item);
        }
    }

    private static string FindLatestBackup(string path)
    {
        var directory = Path.GetDirectoryName(path) ?? AppContext.BaseDirectory;
        var fileName = Path.GetFileName(path);
        return Directory.EnumerateFiles(directory, $"{fileName}.*.bak")
            .OrderByDescending(item => item, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault() ?? string.Empty;
    }

    private void ApplyServerValueToVisibleLists(string targetRef, string newServer)
    {
        ReplaceServerValue(ServerBases, targetRef, newServer);
        ReplaceServerValue(AddableBases, targetRef, newServer);

        if (_selectedServerBase is not null &&
            string.Equals(_selectedServerBase.Ref, targetRef, StringComparison.OrdinalIgnoreCase))
        {
            _selectedServerBase = ServerBases.FirstOrDefault(item =>
                string.Equals(item.Ref, targetRef, StringComparison.OrdinalIgnoreCase));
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

    private static void ReplaceServerValue(ObservableCollection<IbaseSection> collection, string targetRef, string newServer)
    {
        for (var index = 0; index < collection.Count; index++)
        {
            var item = collection[index];
            if (!string.Equals(item.Ref, targetRef, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            collection[index] = new IbaseSection
            {
                Name = item.Name,
                Body = item.Body.Replace(
                    $"Connect=Srvr=\"{item.Server}\";Ref=\"{item.Ref}\";",
                    $"Connect=Srvr=\"{newServer}\";Ref=\"{item.Ref}\";",
                    StringComparison.OrdinalIgnoreCase),
                ConnectType = item.ConnectType,
                ConnectValue = item.ConnectType == IbaseConnectType.Server ? newServer : item.ConnectValue,
                Server = newServer,
                Ref = item.Ref
            };
        }
    }
}
