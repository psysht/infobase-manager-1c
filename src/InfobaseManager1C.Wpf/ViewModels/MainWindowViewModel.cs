using System.Collections.ObjectModel;
using System.IO;
using InfobaseManager1C.Wpf.Infrastructure;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;

namespace InfobaseManager1C.Wpf.ViewModels;

public sealed class MainWindowViewModel : ObservableObject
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

    public ObservableCollection<IbaseSection> ServerBases { get; }
    public ObservableCollection<IbaseSection> AddableBases { get; }
    public ObservableCollection<IbaseSection> TemplateSections { get; }
    public ObservableCollection<WindowsProfileItem> UserProfiles { get; }
    public ObservableCollection<IbaseSection> UserProfileSections { get; }

    public string SourcePath
    {
        get => _sourcePath;
        private set => SetProperty(ref _sourcePath, value);
    }

    public string TargetRef
    {
        get => _targetRef;
        set => SetProperty(ref _targetRef, value);
    }

    public string NewServer
    {
        get => _newServer;
        set => SetProperty(ref _newServer, value);
    }

    public bool ApplyServerToAllProfiles
    {
        get => _applyServerToAllProfiles;
        set => SetProperty(ref _applyServerToAllProfiles, value);
    }

    public bool AddBasesToAllProfiles
    {
        get => _addBasesToAllProfiles;
        set => SetProperty(ref _addBasesToAllProfiles, value);
    }

    public bool SyncUpdateName
    {
        get => _syncUpdateName;
        set => SetProperty(ref _syncUpdateName, value);
    }

    public bool SyncUpdateRef
    {
        get => _syncUpdateRef;
        set => SetProperty(ref _syncUpdateRef, value);
    }

    public bool SyncUpdateConnection
    {
        get => _syncUpdateConnection;
        set => SetProperty(ref _syncUpdateConnection, value);
    }

    public bool SyncUpdateAdditionalLines
    {
        get => _syncUpdateAdditionalLines;
        set => SetProperty(ref _syncUpdateAdditionalLines, value);
    }

    public WindowsProfileItem? SelectedUserProfile
    {
        get => _selectedUserProfile;
        set
        {
            if (SetProperty(ref _selectedUserProfile, value))
            {
                RaisePropertyChanged(nameof(SelectedUserProfileFileStatus));
                RaisePropertyChanged(nameof(SelectedUserProfilePath));
                LoadSelectedUserProfileSections();
            }
        }
    }

    public string SelectedUserProfileFileStatus => SelectedUserProfile?.FileStatusLabel ?? "Пользователь не выбран";
    public string SelectedUserProfilePath => SelectedUserProfile?.IbasesPath ?? string.Empty;

    public string TemplateName
    {
        get => _templateName;
        set
        {
            if (SetProperty(ref _templateName, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public IbaseConnectType TemplateConnectType
    {
        get => _templateConnectType;
        set
        {
            if (SetProperty(ref _templateConnectType, value))
            {
                RaisePropertyChanged(nameof(IsTemplateServerSelected));
                RaisePropertyChanged(nameof(IsTemplateFileSelected));
                RaisePropertyChanged(nameof(IsTemplateWebSelected));
                RaisePropertyChanged(nameof(IsTemplateOtherSelected));
                RaisePropertyChanged(nameof(TemplateTypeHint));
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateServer
    {
        get => _templateServer;
        set
        {
            if (SetProperty(ref _templateServer, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateRef
    {
        get => _templateRef;
        set
        {
            if (SetProperty(ref _templateRef, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateFilePath
    {
        get => _templateFilePath;
        set
        {
            if (SetProperty(ref _templateFilePath, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateWebUrl
    {
        get => _templateWebUrl;
        set
        {
            if (SetProperty(ref _templateWebUrl, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateAdditionalBody
    {
        get => _templateAdditionalBody;
        set
        {
            if (SetProperty(ref _templateAdditionalBody, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateRawBody
    {
        get => _templateRawBody;
        set
        {
            if (SetProperty(ref _templateRawBody, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplatePreviewBody
    {
        get => _templatePreviewBody;
        private set => SetProperty(ref _templatePreviewBody, value);
    }

    public bool IsTemplateServerSelected => TemplateConnectType == IbaseConnectType.Server;
    public bool IsTemplateFileSelected => TemplateConnectType == IbaseConnectType.File;
    public bool IsTemplateWebSelected => TemplateConnectType == IbaseConnectType.Web;
    public bool IsTemplateOtherSelected => TemplateConnectType == IbaseConnectType.Other;
    public bool HasTemplateSelection => _selectedTemplateSection is not null;

    public string TemplateTypeHint => TemplateConnectType switch
    {
        IbaseConnectType.Server => "Заполните кластер серверов и имя информационной базы. Остальные строки, например ID или Version, можно оставить в дополнительных строках.",
        IbaseConnectType.File => "Укажите каталог информационной базы. Путь можно ввести вручную, вставить или выбрать кнопкой справа.",
        IbaseConnectType.Web => "Укажите адрес информационной базы на web-сервере. Остальные параметры можно добавить ниже.",
        _ => "Для нестандартной записи можно редактировать тело блока целиком."
    };

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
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
            IsSameLogicalBase(item, updatedSection));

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
            var matchIndex = currentSections.FindIndex(item => IsSameLogicalBase(item, section));
            if (matchIndex < 0)
            {
                currentSections.Add(CloneSection(section));
                added++;
                continue;
            }

            var merged = MergeSection(currentSections[matchIndex], section, options);
            if (AreSectionsExactlySame(currentSections[matchIndex], merged))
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
                    currentSections.Select(IbaseSectionIdentity.ToIdentity).ToList(),
                    sections.Select(IbaseSectionIdentity.ToIdentity).ToList());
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

    public void SelectTemplateSection(IbaseSection? section)
    {
        _selectedTemplateSection = section;
        _isCreatingTemplateItem = false;
        RaisePropertyChanged(nameof(HasTemplateSelection));

        if (section is null)
        {
            ClearTemplateEditor();
            return;
        }

        TemplateName = section.Name;
        TemplateConnectType = section.ConnectType;
        TemplateServer = section.Server;
        TemplateRef = section.Ref;
        TemplateFilePath = section.ConnectType == IbaseConnectType.File ? section.ConnectValue : string.Empty;
        TemplateWebUrl = section.ConnectType == IbaseConnectType.Web ? section.ConnectValue : string.Empty;
        TemplateAdditionalBody = _parserService.ExtractAdditionalBody(section.Body);
        TemplateRawBody = section.Body;
        RefreshTemplatePreview();
    }

    public void StartNewTemplateSection()
    {
        _isCreatingTemplateItem = true;
        _selectedTemplateSection = null;
        RaisePropertyChanged(nameof(HasTemplateSelection));
        ClearTemplateEditor();
        TemplateConnectType = IbaseConnectType.Server;
        StatusText = "Создание новой записи эталонного списка.";
    }

    public void DuplicateSelectedTemplateSection()
    {
        if (_selectedTemplateSection is null)
        {
            throw new InvalidOperationException("Выберите запись, которую нужно дублировать.");
        }

        var baseName = string.IsNullOrWhiteSpace(TemplateName) ? "Новая база" : TemplateName.Trim();
        _isCreatingTemplateItem = true;
        _selectedTemplateSection = null;
        RaisePropertyChanged(nameof(HasTemplateSelection));
        TemplateName = $"{baseName} (копия)";
        StatusText = "Создана копия выбранной записи. При необходимости измените имя и сохраните.";
    }

    public void ResetTemplateEditor()
    {
        StartNewTemplateSection();
        StatusText = "Форма очищена для новой записи.";
    }

    public string SaveTemplateSection()
    {
        if (string.IsNullOrWhiteSpace(TemplateName))
        {
            throw new InvalidOperationException("Введите имя базы.");
        }

        var body = BuildTemplateBodyForSave();
        var section = _parserService.CreateSection(TemplateName.Trim(), body);
        ValidateTemplateDuplicates(section);

        if (_isCreatingTemplateItem || _selectedTemplateSection is null)
        {
            TemplateSections.Add(section);
        }
        else
        {
            var index = TemplateSections.IndexOf(_selectedTemplateSection);
            if (index >= 0)
            {
                TemplateSections[index] = section;
            }
        }

        _parserService.SaveSections(TemplateSections, AppPaths.DefaultListPath);
        LoadAll();
        SelectTemplateSection(TemplateSections.FirstOrDefault(item => item.Name == section.Name));
        StatusText = $"Сохранена запись: {section.Name}";
        return FindLatestBackup(AppPaths.DefaultListPath);
    }

    public string DeleteTemplateSection(IbaseSection? section)
    {
        if (section is null)
        {
            throw new InvalidOperationException("Выберите запись для удаления.");
        }

        TemplateSections.Remove(section);
        _parserService.SaveSections(TemplateSections, AppPaths.DefaultListPath);
        LoadAll();
        _selectedTemplateSection = null;
        RaisePropertyChanged(nameof(HasTemplateSelection));
        ClearTemplateEditor();
        StatusText = "Запись удалена.";
        return FindLatestBackup(AppPaths.DefaultListPath);
    }

    public string SortTemplateSections()
    {
        var sorted = TemplateSections.OrderBy(item => item.Name, StringComparer.CurrentCulture).ToList();
        ReplaceCollection(TemplateSections, sorted);
        _parserService.SaveSections(TemplateSections, AppPaths.DefaultListPath);
        LoadAll();
        StatusText = "Эталонный список отсортирован.";
        return FindLatestBackup(AppPaths.DefaultListPath);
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

    public TemplateValidationResult ValidateTemplateFile()
    {
        var sections = _parserService.ParseAllSections(AppPaths.DefaultListPath).ToList();
        var errors = new List<string>();
        var warnings = new List<string>();

        foreach (var duplicateNameGroup in sections
                     .Where(section => !string.IsNullOrWhiteSpace(section.Name))
                     .GroupBy(section => section.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            errors.Add(
                $"Дублируется имя базы '{duplicateNameGroup.Key}': {string.Join(", ", duplicateNameGroup.Select(item => item.Name))}");
        }

        foreach (var duplicateRefGroup in sections
                     .Where(section => section.ConnectType == IbaseConnectType.Server && !string.IsNullOrWhiteSpace(section.Ref))
                     .GroupBy(section => section.Ref.Trim(), StringComparer.OrdinalIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            errors.Add(
                $"Дублируется Ref серверной базы '{duplicateRefGroup.Key}': {string.Join(", ", duplicateRefGroup.Select(item => item.Name))}");
        }

        foreach (var section in sections)
        {
            if (string.IsNullOrWhiteSpace(section.Name))
            {
                errors.Add("Найдена запись без имени базы.");
            }

            switch (section.ConnectType)
            {
                case IbaseConnectType.Server:
                    if (string.IsNullOrWhiteSpace(section.Server))
                    {
                        errors.Add($"Серверная база '{section.Name}' не содержит сервер.");
                    }

                    if (string.IsNullOrWhiteSpace(section.Ref))
                    {
                        errors.Add($"Серверная база '{section.Name}' не содержит Ref.");
                    }
                    break;

                case IbaseConnectType.File:
                    if (string.IsNullOrWhiteSpace(section.ConnectValue))
                    {
                        errors.Add($"Файловая база '{section.Name}' не содержит путь.");
                    }
                    else if (!Directory.Exists(section.ConnectValue))
                    {
                        warnings.Add($"Файловая база '{section.Name}' ссылается на несуществующий каталог: {section.ConnectValue}");
                    }
                    break;

                case IbaseConnectType.Web:
                    if (string.IsNullOrWhiteSpace(section.ConnectValue))
                    {
                        errors.Add($"Web-база '{section.Name}' не содержит адрес.");
                    }
                    else if (!Uri.TryCreate(section.ConnectValue, UriKind.Absolute, out var uri) ||
                             (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    {
                        warnings.Add($"Web-база '{section.Name}' содержит подозрительный адрес: {section.ConnectValue}");
                    }
                    break;

                case IbaseConnectType.Other:
                    warnings.Add($"Запись '{section.Name}' имеет нестандартный формат подключения и требует ручной проверки.");
                    break;
            }

            if (!section.Body.Contains("Connect=", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"Запись '{section.Name}' не содержит строки Connect=.");
            }
        }

        StatusText = errors.Count == 0 && warnings.Count == 0
            ? "Проверка эталонного файла завершена: проблем не найдено."
            : $"Проверка эталонного файла завершена: ошибок {errors.Count}, предупреждений {warnings.Count}.";

        return new TemplateValidationResult
        {
            TotalSections = sections.Count,
            Errors = errors,
            Warnings = warnings
        };
    }

    public void OpenTemplateListInNotepad() => _shellService.OpenInNotepad(AppPaths.DefaultListPath);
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

    private void ClearTemplateEditor()
    {
        TemplateName = string.Empty;
        TemplateServer = string.Empty;
        TemplateRef = string.Empty;
        TemplateFilePath = string.Empty;
        TemplateWebUrl = string.Empty;
        TemplateAdditionalBody = string.Empty;
        TemplateRawBody = string.Empty;
        TemplateConnectType = IbaseConnectType.Server;
        RaisePropertyChanged(nameof(TemplateTypeHint));
        RefreshTemplatePreview();
    }

    private string BuildTemplateBodyForSave()
    {
        return _parserService.BuildBody(
            TemplateConnectType,
            TemplateServer,
            TemplateRef,
            TemplateFilePath,
            TemplateWebUrl,
            TemplateAdditionalBody,
            TemplateRawBody);
    }

    private void RefreshTemplatePreview()
    {
        TemplatePreviewBody = _parserService.BuildBodyPreview(
            TemplateConnectType,
            TemplateServer,
            TemplateRef,
            TemplateFilePath,
            TemplateWebUrl,
            TemplateAdditionalBody,
            TemplateRawBody);
    }

    private void ValidateTemplateDuplicates(IbaseSection candidate)
    {
        var duplicateByName = TemplateSections.FirstOrDefault(item =>
            !ReferenceEquals(item, _selectedTemplateSection) &&
            string.Equals(item.Name.Trim(), candidate.Name.Trim(), StringComparison.CurrentCultureIgnoreCase));

        if (duplicateByName is not null)
        {
            throw new InvalidOperationException(
                $"Запись с именем '{candidate.Name}' уже существует в эталонном списке.");
        }

        if (candidate.ConnectType != IbaseConnectType.Server || string.IsNullOrWhiteSpace(candidate.Ref))
        {
            return;
        }

        var duplicateByRef = TemplateSections.FirstOrDefault(item =>
            !ReferenceEquals(item, _selectedTemplateSection) &&
            item.ConnectType == IbaseConnectType.Server &&
            !string.IsNullOrWhiteSpace(item.Ref) &&
            string.Equals(item.Ref.Trim(), candidate.Ref.Trim(), StringComparison.OrdinalIgnoreCase));

        if (duplicateByRef is not null)
        {
            throw new InvalidOperationException(
                $"Серверная база с Ref '{candidate.Ref}' уже есть в эталонном списке: '{duplicateByRef.Name}'.");
        }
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
        var exactMatch = currentSections.FirstOrDefault(item => AreEquivalent(item, sourceSection));
        if (exactMatch is not null)
        {
            sourceSection.CurrentProfileStatus = UserProfileComparisonStatus.ExactMatch;
            sourceSection.CurrentProfileConnection = exactMatch.ConnectValue;
            sourceSection.CurrentProfileBaseName = exactMatch.Name;
            return;
        }

        var similarMatch = currentSections.FirstOrDefault(item => IsSameLogicalBase(item, sourceSection));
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

    private static bool AreEquivalent(IbaseSection left, IbaseSection right)
    {
        return IbaseSectionIdentity.AreEquivalent(left, right);
    }

    private static bool IsSameLogicalBase(IbaseSection left, IbaseSection right)
    {
        return IbaseSectionIdentity.IsSameLogicalBase(left, right);
    }

    private IbaseSection MergeSection(IbaseSection existing, IbaseSection template, SyncUpdateOptions options)
    {
        return IbaseSectionIdentity.Merge(existing, template, options);
    }

    private static bool AreSectionsExactlySame(IbaseSection left, IbaseSection right)
    {
        return string.Equals(left.Name.Trim(), right.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) &&
               string.Equals(left.Body.Trim(), right.Body.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static IbaseSection CloneSection(IbaseSection source)
    {
        return new IbaseSection
        {
            Name = source.Name,
            Body = source.Body,
            ConnectType = source.ConnectType,
            ConnectValue = source.ConnectValue,
            Server = source.Server,
            Ref = source.Ref
        };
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
