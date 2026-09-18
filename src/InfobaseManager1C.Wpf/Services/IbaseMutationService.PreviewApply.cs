using System.Collections.ObjectModel;
using System.IO;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed partial class IbaseMutationService
{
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
                if (!fileExists && (!selection.CreateMissingFiles || selection.UpdateExistingOnly))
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
                    var similarMatchIndex = currentSections.FindIndex(item =>
                        IbaseSectionDomainAdapter.IsSameLogicalBase(item, section));
                    if (similarMatchIndex >= 0)
                    {
                        var merged = IbaseSectionDomainAdapter.Merge(
                            currentSections[similarMatchIndex],
                            section,
                            options);
                        if (IbaseSectionDomainAdapter.AreExactlySame(currentSections[similarMatchIndex], merged))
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

                    if (selection.UpdateExistingOnly)
                    {
                        unchanged++;
                        rows.Add(new PreviewDiffRow
                        {
                            Target = row.Target,
                            ItemName = row.ItemName,
                            BeforeValue = "Нет записи",
                            AfterValue = "Без изменений",
                            Status = "Пропущено: базы нет",
                            CanSelect = false
                        });
                        continue;
                    }

                    currentSections.Add(IbaseSectionDomainAdapter.Clone(section));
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
}
