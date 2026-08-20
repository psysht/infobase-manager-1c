using System.IO;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed partial class IbaseMutationService
{
    private OperationResult AddBasesToProfiles(
        List<IbaseSection> sections,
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
                    var similarMatchIndex = currentSections.FindIndex(item =>
                        IbaseSectionDomainAdapter.IsSameLogicalBase(item, section));
                    if (similarMatchIndex >= 0)
                    {
                        var mergedSection = IbaseSectionDomainAdapter.Merge(
                            currentSections[similarMatchIndex],
                            section,
                            options);
                        if (!IbaseSectionDomainAdapter.AreExactlySame(currentSections[similarMatchIndex], mergedSection))
                        {
                            currentSections[similarMatchIndex] = mergedSection;
                            updatedCount++;
                        }
                        continue;
                    }

                    currentSections.Add(IbaseSectionDomainAdapter.Clone(section));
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
                    var similarMatch = currentSections.FirstOrDefault(item =>
                        IbaseSectionDomainAdapter.IsSameLogicalBase(item, section));
                    if (similarMatch is not null)
                    {
                        var mergedSection = IbaseSectionDomainAdapter.Merge(similarMatch, section, options);
                        if (!IbaseSectionDomainAdapter.AreExactlySame(similarMatch, mergedSection))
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

}
