using System.Collections.ObjectModel;
using System.IO;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed partial class IbaseMutationService
{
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
        List<IbaseSection> sections,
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
                        SourceSection = IbaseSectionDomainAdapter.Clone(section),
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
                    var similarMatch = currentSections.FirstOrDefault(item =>
                        IbaseSectionDomainAdapter.IsSameLogicalBase(item, section));
                    var mergedSection = similarMatch is null
                        ? null
                        : IbaseSectionDomainAdapter.Merge(similarMatch, section, options);
                    var isAlreadyOk = similarMatch is not null &&
                                      mergedSection is not null &&
                                      IbaseSectionDomainAdapter.AreExactlySame(similarMatch, mergedSection);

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
                        SourceSection = IbaseSectionDomainAdapter.Clone(section),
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
                        SourceSection = IbaseSectionDomainAdapter.Clone(section)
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

}
