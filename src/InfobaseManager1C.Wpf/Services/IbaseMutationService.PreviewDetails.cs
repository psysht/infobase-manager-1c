using System.Collections.ObjectModel;
using System.IO;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed partial class IbaseMutationService
{
    private OperationPreviewDetails PreviewAddBasesDetails(
        List<IbaseSection> sections,
        SyncUpdateOptions options,
        IEnumerable<WindowsProfileItem> profiles)
    {
        var rows = new List<PreviewDiffRow>();

        foreach (var profile in profiles)
        {
            var filePath = profile.IbasesPath;

            if (!profile.IsIbasesStatusVerified || profile.RequiresElevationForIbases)
            {
                foreach (var section in sections)
                {
                    rows.Add(new PreviewDiffRow
                    {
                        Target = profile.Name,
                        ProfilePath = profile.ProfilePath,
                        ItemName = section.Name,
                        BeforeValue = profile.IsIbasesStatusVerified
                            ? "Список проверен с правами администратора"
                            : "Статус файла не проверен",
                        AfterValue = section.ConnectValue,
                        Status = profile.IsIbasesStatusVerified
                            ? "Будет выполнена с правами администратора"
                            : "Доступ будет проверен при выполнении",
                        CanSelect = true,
                        IsSelected = true,
                        SourceSection = IbaseSectionDomainAdapter.Clone(section)
                    });
                }

                continue;
            }

            if (!File.Exists(filePath))
            {
                var missingSnapshot = _parserService.CaptureSnapshot(filePath);
                foreach (var section in sections)
                {
                    rows.Add(new PreviewDiffRow
                    {
                        Target = profile.Name,
                        ProfilePath = profile.ProfilePath,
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
                        ProfilePath = profile.ProfilePath,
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
                        ProfilePath = profile.ProfilePath,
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
