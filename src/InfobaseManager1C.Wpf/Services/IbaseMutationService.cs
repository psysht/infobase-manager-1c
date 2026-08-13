using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed class IbaseMutationService
{
    private readonly ProfileService _profileService;
    private readonly IbasesParserService _parserService;
    private readonly IbasesTextMutationService _textMutationService = new();

    public IbaseMutationService(ProfileService profileService, IbasesParserService parserService)
    {
        _profileService = profileService;
        _parserService = parserService;
    }

    public OperationResult ChangeServerForCurrentProfile(string targetRef, string newServer, string appDirectory)
    {
        return ChangeServerForProfiles(
            targetRef,
            newServer,
            new[] { _profileService.GetCurrentProfile() },
            "Текущий пользователь Windows",
            "wpf_change_server_current_profile_log",
            appDirectory);
    }

    public OperationResult ChangeServerForAllProfiles(string targetRef, string newServer, string appDirectory)
    {
        return ChangeServerForProfiles(
            targetRef,
            newServer,
            _profileService.GetAllProfiles(),
            "Все пользователи Windows",
            "wpf_change_server_all_profiles_log",
            appDirectory);
    }

    public OperationResult AddBasesToCurrentProfile(IEnumerable<IbaseSection> sections, SyncUpdateOptions options, string appDirectory)
    {
        return AddBasesToProfiles(
            sections.ToList(),
            options,
            new[] { _profileService.GetCurrentProfile() },
            "Текущий пользователь Windows",
            "wpf_add_bases_current_profile_log",
            appDirectory);
    }

    public OperationResult AddBasesToAllProfiles(IEnumerable<IbaseSection> sections, SyncUpdateOptions options, string appDirectory)
    {
        return AddBasesToProfiles(
            sections.ToList(),
            options,
            _profileService.GetAllProfiles(),
            "Все пользователи Windows",
            "wpf_add_bases_all_profiles_log",
            appDirectory);
    }

    public OperationPreviewResult PreviewChangeServerForCurrentProfile(string targetRef, string newServer)
    {
        return PreviewChangeServerForProfiles(targetRef, newServer, new[] { _profileService.GetCurrentProfile() });
    }

    public OperationPreviewResult PreviewChangeServerForAllProfiles(string targetRef, string newServer)
    {
        return PreviewChangeServerForProfiles(targetRef, newServer, _profileService.GetAllProfiles());
    }

    public OperationPreviewResult PreviewAddBasesToCurrentProfile(IEnumerable<IbaseSection> sections, SyncUpdateOptions options)
    {
        return PreviewAddBasesToProfiles(sections.ToList(), options, new[] { _profileService.GetCurrentProfile() });
    }

    public OperationPreviewResult PreviewAddBasesToAllProfiles(IEnumerable<IbaseSection> sections, SyncUpdateOptions options)
    {
        return PreviewAddBasesToProfiles(sections.ToList(), options, _profileService.GetAllProfiles());
    }

    public OperationPreviewDetails PreviewChangeServerDetailsForCurrentProfile(string targetRef, string newServer)
    {
        return PreviewChangeServerDetails(targetRef, newServer, new[] { _profileService.GetCurrentProfile() });
    }

    public OperationPreviewDetails PreviewChangeServerDetailsForAllProfiles(string targetRef, string newServer)
    {
        return PreviewChangeServerDetails(targetRef, newServer, _profileService.GetAllProfiles());
    }

    public OperationPreviewDetails PreviewAddBasesDetailsForCurrentProfile(IEnumerable<IbaseSection> sections, SyncUpdateOptions options)
    {
        return PreviewAddBasesDetails(sections.ToList(), options, new[] { _profileService.GetCurrentProfile() });
    }

    public OperationPreviewDetails PreviewAddBasesDetailsForAllProfiles(IEnumerable<IbaseSection> sections, SyncUpdateOptions options)
    {
        return PreviewAddBasesDetails(sections.ToList(), options, _profileService.GetAllProfiles());
    }

    public OperationPreviewResult PreviewAddBasesToSelectedProfiles(
        IEnumerable<IbaseSection> sections,
        SyncUpdateOptions options,
        IEnumerable<WindowsProfileItem> profiles)
    {
        return PreviewAddBasesToProfiles(
            sections.ToList(),
            options,
            profiles.Select(profile => new DirectoryInfo(profile.ProfilePath)));
    }

    public OperationPreviewDetails PreviewAddBasesDetailsForSelectedProfiles(
        IEnumerable<IbaseSection> sections,
        SyncUpdateOptions options,
        IEnumerable<WindowsProfileItem> profiles)
    {
        return PreviewAddBasesDetails(
            sections.ToList(),
            options,
            profiles.Select(profile => new DirectoryInfo(profile.ProfilePath)));
    }

    public OperationPreviewDetails ApplyAddBasesFromPreview(
        PreviewApplySelection selection,
        SyncUpdateOptions options,
        string appDirectory,
        CancellationToken cancellationToken = default)
    {
        var rows = new List<PreviewDiffRow>();
        var checkedProfiles = 0;
        var changedProfiles = 0;
        var added = 0;
        var updated = 0;
        var unchanged = 0;
        var noFile = 0;
        var errors = 0;
        var errorItems = new List<string>();

        var rowsByProfile = selection.SelectedRows
            .Where(row => row.SourceSection is not null && !string.IsNullOrWhiteSpace(row.ProfilePath))
            .GroupBy(row => row.ProfilePath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var profileGroup in rowsByProfile)
        {
            cancellationToken.ThrowIfCancellationRequested();
            checkedProfiles++;
            var profilePath = profileGroup.Key;
            var profileName = profileGroup.First().Target;
            var filePath = _profileService.GetIbasesPath(profilePath);

            try
            {
                var fileExists = File.Exists(filePath);
                if (!fileExists && !selection.CreateMissingFiles)
                {
                    noFile++;
                    rows.AddRange(profileGroup.Select(row => new PreviewDiffRow
                    {
                        Target = row.Target,
                        ItemName = row.ItemName,
                        BeforeValue = "Нет файла",
                        AfterValue = row.AfterValue,
                        Status = "Пропущено: файл не создан",
                        CanSelect = false
                    }));
                    continue;
                }

                var expectedSnapshot = profileGroup.First().ExpectedFileSnapshot;
                var currentSections = fileExists
                    ? _parserService.ParseAllSections(filePath, expectedSnapshot).ToList()
                    : expectedSnapshot is { Exists: true }
                        ? throw new InfobaseManager1C.Core.Files.IbasesFileChangedException(filePath)
                        : new List<IbaseSection>();

                if (!fileExists)
                {
                    var missingSnapshot = _parserService.CaptureSnapshot(filePath);
                    if (missingSnapshot.Exists)
                    {
                        throw new InfobaseManager1C.Core.Files.IbasesFileChangedException(filePath);
                    }
                }
                var profileChanged = false;

                foreach (var row in profileGroup)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var section = row.SourceSection!;
                    var similarMatchIndex = currentSections.FindIndex(item => IsSameLogicalBase(item, section));
                    if (similarMatchIndex >= 0)
                    {
                        var merged = MergeSection(currentSections[similarMatchIndex], section, options);
                        if (AreSectionsExactlySame(currentSections[similarMatchIndex], merged))
                        {
                            unchanged++;
                            rows.Add(new PreviewDiffRow
                            {
                                Target = row.Target,
                                ItemName = row.ItemName,
                                BeforeValue = currentSections[similarMatchIndex].ConnectValue,
                                AfterValue = merged.ConnectValue,
                                Status = "Без изменений",
                                CanSelect = false
                            });
                        }
                        else
                        {
                            currentSections[similarMatchIndex] = merged;
                            updated++;
                            profileChanged = true;
                            rows.Add(new PreviewDiffRow
                            {
                                Target = row.Target,
                                ItemName = row.ItemName,
                                BeforeValue = row.BeforeValue,
                                AfterValue = merged.ConnectValue,
                                Status = "Обновлена",
                                CanSelect = false
                            });
                        }

                        continue;
                    }

                    currentSections.Add(CloneSection(section));
                    added++;
                    profileChanged = true;
                    rows.Add(new PreviewDiffRow
                    {
                        Target = row.Target,
                        ItemName = row.ItemName,
                        BeforeValue = "Нет записи",
                        AfterValue = section.ConnectValue,
                        Status = "Добавлена",
                        CanSelect = false
                    });
                }

                if (profileChanged)
                {
                    _parserService.SaveSections(currentSections, filePath, selection.CreateBackup);
                    changedProfiles++;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                errors++;
                errorItems.Add($"{SensitiveDataRedactor.ProfileLabel(profileName)} - {SensitiveDataRedactor.ErrorMessage(ex.Message, profileName, profilePath)}");
                rows.AddRange(profileGroup.Select(row => new PreviewDiffRow
                {
                    Target = row.Target,
                    ItemName = row.ItemName,
                    BeforeValue = row.BeforeValue,
                    AfterValue = row.AfterValue,
                    Status = $"Ошибка: {ex.Message}",
                    CanSelect = false
                }));
            }
        }

        var logPath = WriteLog(
            appDirectory,
            "wpf_sync_bases_preview_apply_log",
            new[]
            {
                "========== ПАРАМЕТРЫ ЗАПУСКА ==========",
                $"Дата/время            : {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                "Операция              : Добавление и изменение баз",
                $"Проверено пользователей: {checkedProfiles}",
                $"Изменено пользователей : {changedProfiles}",
                $"Добавлено баз         : {added}",
                $"Обновлено баз         : {updated}",
                $"Без изменений         : {unchanged}",
                $"Нет файла             : {noFile}",
                $"Ошибок                : {errors}",
                string.Empty
            },
            ("===== ОШИБКИ (КРАТКО) =====", errorItems));

        return new OperationPreviewDetails
        {
            Title = "Результат добавления и изменения баз",
            Summary = string.Join(
                Environment.NewLine,
                $"Проверено пользователей: {checkedProfiles}",
                $"Изменено пользователей: {changedProfiles}",
                $"Добавлено баз: {added}",
                $"Обновлено баз: {updated}",
                $"Без изменений: {unchanged}",
                $"Нет файла: {noFile}",
                $"Ошибок: {errors}",
                $"Лог: {logPath}"),
            Rows = new ObservableCollection<PreviewDiffRow>(rows),
            IsResultMode = true
        };
    }

    private OperationResult ChangeServerForProfiles(
        string targetRef,
        string newServer,
        IEnumerable<DirectoryInfo> profiles,
        string scopeTitle,
        string logPrefix,
        string appDirectory)
    {
        var checkedCount = 0;
        var changed = 0;
        var alreadyOk = 0;
        var notFound = 0;
        var noFile = 0;
        var errors = 0;

        var changedUsers = new List<string>();
        var alreadyOkUsers = new List<string>();
        var notFoundUsers = new List<string>();
        var noFileUsers = new List<string>();
        var accessDeniedUsers = new List<string>();
        var errorUsers = new List<string>();

        foreach (var profile in profiles)
        {
            checkedCount++;
            var filePath = _profileService.GetIbasesPath(profile);

            try
            {
                if (!File.Exists(filePath))
                {
                    noFile++;
                    noFileUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                    continue;
                }

                var text = _parserService.ReadText(filePath, requireUnchangedSinceLastRead: true);
                var mutation = _textMutationService.ChangeServer(text, targetRef, newServer);
                if (mutation.WasFound && !mutation.HasChanges)
                {
                    alreadyOk++;
                    alreadyOkUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                    continue;
                }

                if (!mutation.WasFound)
                {
                    notFound++;
                    notFoundUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                    continue;
                }

                _parserService.SaveText(mutation.Content, filePath);
                changed++;
                changedUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
            }
            catch (Exception ex)
            {
                errors++;
                errorUsers.Add($"{SensitiveDataRedactor.ProfileLabel(profile.Name)} - {SensitiveDataRedactor.ErrorMessage(ex.Message, profile.Name, profile.FullName)}");

                if (ex is UnauthorizedAccessException ||
                    ex.Message.Contains("access", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("доступ", StringComparison.OrdinalIgnoreCase))
                {
                    accessDeniedUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                }
            }
        }

        var logPath = WriteLog(
            appDirectory,
            logPrefix,
            new[]
            {
                "========== ПАРАМЕТРЫ ЗАПУСКА ==========",
                $"Дата/время          : {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                "Операция            : Смена сервера",
                $"Область применения  : {scopeTitle}",
                "Целевая база (Ref)  : <скрыто>",
                "Новый сервер (Srvr) : <скрыто>",
                string.Empty,
                "========== РЕЗУЛЬТАТ ==========",
                $"Проверено пользователей: {checkedCount}",
                $"Изменено            : {changed}",
                $"Уже корректно       : {alreadyOk}",
                $"База не найдена     : {notFound}",
                $"Нет файла           : {noFile}",
                $"Ошибок              : {errors}",
                string.Empty
            },
            ("===== ИЗМЕНЕНЫ =====", changedUsers),
            ("===== УЖЕ КОРРЕКТНО =====", alreadyOkUsers),
            ("===== БАЗА НЕ НАЙДЕНА =====", notFoundUsers),
            ("===== НЕТ ФАЙЛА =====", noFileUsers),
            ("===== НЕТ ДОСТУПА =====", accessDeniedUsers),
            ("===== ОШИБКИ (КРАТКО) =====", errorUsers));

        return new OperationResult
        {
            Checked = checkedCount,
            Changed = changed,
            AlreadyOk = alreadyOk,
            NotFound = notFound,
            NoFile = noFile,
            Errors = errors,
            LogPath = logPath
        };
    }

    private OperationPreviewResult PreviewChangeServerForProfiles(
        string targetRef,
        string newServer,
        IEnumerable<DirectoryInfo> profiles)
    {
        var checkedCount = 0;
        var willChange = 0;
        var alreadyOk = 0;
        var notFound = 0;
        var noFile = 0;
        var errors = 0;
        var changeTargets = new List<string>();

        foreach (var profile in profiles)
        {
            checkedCount++;
            var filePath = _profileService.GetIbasesPath(profile);

            try
            {
                if (!File.Exists(filePath))
                {
                    noFile++;
                    continue;
                }

                var text = _parserService.ReadText(filePath);
                var mutation = _textMutationService.ChangeServer(text, targetRef, newServer);
                if (mutation.WasFound && !mutation.HasChanges)
                {
                    alreadyOk++;
                }
                else if (mutation.WasFound)
                {
                    willChange++;
                    changeTargets.Add(profile.Name);
                }
                else
                {
                    notFound++;
                }
            }
            catch
            {
                errors++;
            }
        }

        return new OperationPreviewResult
        {
            Checked = checkedCount,
            WillChange = willChange,
            PlannedItemChanges = willChange,
            AlreadyOk = alreadyOk,
            NotFound = notFound,
            NoFile = noFile,
            Errors = errors,
            ChangeTargets = changeTargets
        };
    }

    private OperationResult AddBasesToProfiles(
        IReadOnlyList<IbaseSection> sections,
        SyncUpdateOptions options,
        IEnumerable<DirectoryInfo> profiles,
        string scopeTitle,
        string logPrefix,
        string appDirectory)
    {
        var checkedCount = 0;
        var changed = 0;
        var added = 0;
        var updated = 0;
        var alreadyOk = 0;
        var noFile = 0;
        var errors = 0;

        var changedUsers = new List<string>();
        var alreadyOkUsers = new List<string>();
        var noFileUsers = new List<string>();
        var errorUsers = new List<string>();

        foreach (var profile in profiles)
        {
            checkedCount++;
            var filePath = _profileService.GetIbasesPath(profile);

            try
            {
                if (!File.Exists(filePath))
                {
                    noFile++;
                    noFileUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                    continue;
                }

                var currentSections = _parserService.ParseAllSections(filePath).ToList();
                var addedCount = 0;
                var updatedCount = 0;

                foreach (var section in sections)
                {
                    var similarMatchIndex = currentSections.FindIndex(item => IsSameLogicalBase(item, section));
                    if (similarMatchIndex >= 0)
                    {
                        var mergedSection = MergeSection(currentSections[similarMatchIndex], section, options);
                        if (!AreSectionsExactlySame(currentSections[similarMatchIndex], mergedSection))
                        {
                            currentSections[similarMatchIndex] = mergedSection;
                            updatedCount++;
                        }
                        continue;
                    }

                    currentSections.Add(CloneSection(section));
                    addedCount++;
                }

                if (addedCount == 0 && updatedCount == 0)
                {
                    alreadyOk++;
                    alreadyOkUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                    continue;
                }

                _parserService.SaveSections(currentSections, filePath);
                changed++;
                added += addedCount;
                updated += updatedCount;
                changedUsers.Add($"{SensitiveDataRedactor.ProfileLabel(profile.Name)} (+{addedCount}, обновлено {updatedCount})");
            }
            catch (Exception ex)
            {
                errors++;
                errorUsers.Add($"{SensitiveDataRedactor.ProfileLabel(profile.Name)} - {SensitiveDataRedactor.ErrorMessage(ex.Message, profile.Name, profile.FullName)}");
            }
        }

        var logPath = WriteLog(
            appDirectory,
            logPrefix,
            new[]
            {
                "========== ПАРАМЕТРЫ ЗАПУСКА ==========",
                $"Дата/время            : {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                "Операция              : Добавление и изменение баз",
                $"Область применения    : {scopeTitle}",
                $"Выбрано эталонных баз : {sections.Count}",
                string.Empty,
                "========== РЕЗУЛЬТАТ ==========",
                $"Проверено пользователей: {checkedCount}",
                $"Изменено пользователей : {changed}",
                $"Добавлено баз         : {added}",
                $"Обновлено баз         : {updated}",
                $"Без изменений         : {alreadyOk}",
                $"Нет файла             : {noFile}",
                $"Ошибок                : {errors}",
                string.Empty
            },
            ("===== ДОБАВЛЕНЫ =====", changedUsers),
            ("===== БЕЗ ИЗМЕНЕНИЙ =====", alreadyOkUsers),
            ("===== НЕТ ФАЙЛА =====", noFileUsers),
            ("===== ОШИБКИ (КРАТКО) =====", errorUsers));

        return new OperationResult
        {
            Checked = checkedCount,
            Changed = changed,
            Added = added,
            Updated = updated,
            AlreadyOk = alreadyOk,
            NoFile = noFile,
            Errors = errors,
            LogPath = logPath
        };
    }

    private OperationPreviewResult PreviewAddBasesToProfiles(
        IReadOnlyList<IbaseSection> sections,
        SyncUpdateOptions options,
        IEnumerable<DirectoryInfo> profiles)
    {
        var checkedCount = 0;
        var willChange = 0;
        var plannedItemChanges = 0;
        var plannedAdds = 0;
        var plannedUpdates = 0;
        var alreadyOk = 0;
        var noFile = 0;
        var errors = 0;
        var changeTargets = new List<string>();

        foreach (var profile in profiles)
        {
            checkedCount++;
            var filePath = _profileService.GetIbasesPath(profile);

            try
            {
                if (!File.Exists(filePath))
                {
                    noFile++;
                    continue;
                }

                var currentSections = _parserService.ParseAllSections(filePath).ToList();
                var plannedChanges = 0;
                var plannedAddsForProfile = 0;
                var plannedUpdatesForProfile = 0;

                foreach (var section in sections)
                {
                    var similarMatch = currentSections.FirstOrDefault(item => IsSameLogicalBase(item, section));
                    if (similarMatch is not null)
                    {
                        var mergedSection = MergeSection(similarMatch, section, options);
                        if (!AreSectionsExactlySame(similarMatch, mergedSection))
                        {
                            plannedChanges++;
                            plannedUpdatesForProfile++;
                        }
                        continue;
                    }

                    plannedChanges++;
                    plannedAddsForProfile++;
                }

                if (plannedChanges == 0)
                {
                    alreadyOk++;
                    continue;
                }

                willChange++;
                plannedItemChanges += plannedChanges;
                plannedAdds += plannedAddsForProfile;
                plannedUpdates += plannedUpdatesForProfile;
                changeTargets.Add($"{profile.Name} (+{plannedAddsForProfile}, обновить {plannedUpdatesForProfile})");
            }
            catch
            {
                errors++;
            }
        }

        return new OperationPreviewResult
        {
            Checked = checkedCount,
            WillChange = willChange,
            PlannedItemChanges = plannedItemChanges,
            PlannedAdds = plannedAdds,
            PlannedUpdates = plannedUpdates,
            AlreadyOk = alreadyOk,
            NoFile = noFile,
            Errors = errors,
            ChangeTargets = changeTargets
        };
    }

    private OperationPreviewDetails PreviewChangeServerDetails(
        string targetRef,
        string newServer,
        IEnumerable<DirectoryInfo> profiles)
    {
        var rows = new List<PreviewDiffRow>();

        foreach (var profile in profiles)
        {
            var filePath = _profileService.GetIbasesPath(profile);

            try
            {
                if (!File.Exists(filePath))
                {
                    rows.Add(new PreviewDiffRow
                    {
                        Target = profile.Name,
                        ItemName = targetRef,
                        BeforeValue = "-",
                        AfterValue = newServer,
                        Status = "Нет файла ibases.v8i"
                    });
                    continue;
                }

                var text = _parserService.ReadText(filePath);
                var servers = _textMutationService.GetServers(text, targetRef);

                if (servers.Count == 0)
                {
                    rows.Add(new PreviewDiffRow
                    {
                        Target = profile.Name,
                        ItemName = targetRef,
                        BeforeValue = "-",
                        AfterValue = newServer,
                        Status = "База не найдена"
                    });
                    continue;
                }

                var currentServer = servers[0];
                rows.Add(new PreviewDiffRow
                {
                    Target = profile.Name,
                    ItemName = targetRef,
                    BeforeValue = currentServer,
                    AfterValue = newServer,
                    Status = string.Equals(currentServer, newServer, StringComparison.OrdinalIgnoreCase)
                        ? "Уже корректно"
                        : "Будет изменено"
                });
            }
            catch (Exception ex)
            {
                rows.Add(new PreviewDiffRow
                {
                    Target = profile.Name,
                    ItemName = targetRef,
                    BeforeValue = "-",
                    AfterValue = newServer,
                    Status = $"Ошибка: {ex.Message}"
                });
            }
        }

        return new OperationPreviewDetails
        {
            Title = "Предпросмотр смены сервера",
            Summary = $"Ref: {targetRef}\r\nНовый сервер: {newServer}",
            Rows = new ObservableCollection<PreviewDiffRow>(rows)
        };
    }

    private OperationPreviewDetails PreviewAddBasesDetails(
        IReadOnlyList<IbaseSection> sections,
        SyncUpdateOptions options,
        IEnumerable<DirectoryInfo> profiles)
    {
        var rows = new List<PreviewDiffRow>();

        foreach (var profile in profiles)
        {
            var filePath = _profileService.GetIbasesPath(profile);

            if (!File.Exists(filePath))
            {
                var missingSnapshot = _parserService.CaptureSnapshot(filePath);
                foreach (var section in sections)
                {
                    rows.Add(new PreviewDiffRow
                    {
                        Target = profile.Name,
                        ProfilePath = profile.FullName,
                        ItemName = section.Name,
                        BeforeValue = "Нет файла",
                        AfterValue = section.ConnectValue,
                        Status = "Нет файла ibases.v8i",
                        CanSelect = true,
                        IsSelected = false,
                        SourceSection = CloneSection(section),
                        ExpectedFileSnapshot = missingSnapshot
                    });
                }

                continue;
            }

            try
            {
                var currentSections = _parserService.ParseAllSections(filePath).ToList();
                var expectedSnapshot = _parserService.GetLastSnapshot(filePath);
                foreach (var section in sections)
                {
                    var similarMatch = currentSections.FirstOrDefault(item => IsSameLogicalBase(item, section));
                    var mergedSection = similarMatch is null ? null : MergeSection(similarMatch, section, options);
                    var isAlreadyOk = similarMatch is not null && mergedSection is not null && AreSectionsExactlySame(similarMatch, mergedSection);

                    rows.Add(new PreviewDiffRow
                    {
                        Target = profile.Name,
                        ProfilePath = profile.FullName,
                        ItemName = section.Name,
                        BeforeValue = similarMatch is not null
                            ? similarMatch.ConnectValue
                            : "Нет записи",
                        AfterValue = section.ConnectValue,
                        Status = isAlreadyOk
                            ? "Без изменений"
                            : similarMatch is not null
                                ? "Будет обновлена"
                                : "Будет добавлена",
                        CanSelect = !isAlreadyOk,
                        IsSelected = !isAlreadyOk,
                        SourceSection = CloneSection(section),
                        ExpectedFileSnapshot = expectedSnapshot
                    });
                }
            }
            catch (Exception ex)
            {
                foreach (var section in sections)
                {
                    rows.Add(new PreviewDiffRow
                    {
                        Target = profile.Name,
                        ProfilePath = profile.FullName,
                        ItemName = section.Name,
                        BeforeValue = "-",
                        AfterValue = section.ConnectValue,
                        Status = $"Ошибка: {ex.Message}",
                        CanSelect = false,
                        IsSelected = false,
                        SourceSection = CloneSection(section)
                    });
                }
            }
        }

        return new OperationPreviewDetails
        {
            Title = "Предпросмотр добавления и изменения баз",
            Summary = $"Выбрано баз: {sections.Count}",
            Rows = new ObservableCollection<PreviewDiffRow>(rows),
            AllowSelection = true,
            ShowCreateMissingFiles = rows.Any(row => row.Status.Contains("Нет файла", StringComparison.OrdinalIgnoreCase)),
            MissingFilesHint = "У выбранного пользователя нет ibases.v8i. Включите создание файла, чтобы применить операцию."
        };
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

    private static string WriteLog(
        string appDirectory,
        string logPrefix,
        IEnumerable<string> headerLines,
        params (string Title, IEnumerable<string> Items)[] sections)
    {
        Directory.CreateDirectory(appDirectory);
        var logPath = Path.Combine(appDirectory, $"{logPrefix}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
        var lines = new List<string>(headerLines);

        foreach (var section in sections)
        {
            lines.Add(section.Title);
            var items = section.Items.ToList();
            if (items.Count == 0)
            {
                lines.Add("(нет)");
            }
            else
            {
                lines.AddRange(items);
            }

            lines.Add(string.Empty);
        }

        File.WriteAllLines(logPath, lines, new UTF8Encoding(false));
        return logPath;
    }

}
