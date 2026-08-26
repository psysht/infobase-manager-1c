using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Maintenance;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private void SelectAllAddButton_Click(object sender, RoutedEventArgs e)
    {
        AddGrid.SelectAll();
        UpdateAddSelectionSummary();
    }

    private void ClearAddButton_Click(object sender, RoutedEventArgs e)
    {
        AddGrid.UnselectAll();
        UpdateAddSelectionSummary();
    }

    private void AddGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateVisibleCounts();
        UpdateAddSelectionSummary();
    }

    private void SelectionGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid dataGrid || e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        var cell = FindVisualParent<DataGridCell>(source);
        if (cell?.Column.DisplayIndex != 0)
        {
            return;
        }

        var row = FindVisualParent<DataGridRow>(cell);
        if (row is not null)
        {
            row.IsSelected = !row.IsSelected;
            row.Focus();
            dataGrid.CurrentCell = new DataGridCellInfo(row.Item, cell.Column);
            e.Handled = true;
        }
    }

    private static T? FindVisualParent<T>(DependencyObject? child)
        where T : DependencyObject
    {
        while (child is not null && child is not T)
        {
            child = VisualTreeHelper.GetParent(child);
        }

        return child as T;
    }

    private void SelectionGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid dataGrid || e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        var row = FindVisualParent<DataGridRow>(source);
        if (row is null)
        {
            return;
        }

        if (!row.IsSelected)
        {
            dataGrid.UnselectAll();
            row.IsSelected = true;
        }

        dataGrid.CurrentItem = row.Item;
        row.Focus();
    }

    private void AddGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_addSourceMode == AddSourceMode.Manual && AddGrid.SelectedItem is IbaseSection section)
        {
            OpenManualSourceEditor(section);
        }
    }

    private void AddGrid_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_addSourceMode != AddSourceMode.Manual)
        {
            return;
        }

        if (e.Key == Key.Insert)
        {
            OpenManualSourceEditor(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            DeleteManualSourceSelection();
            e.Handled = true;
        }
    }

    private void AddSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _addView?.Refresh();
        UpdateVisibleCounts();
        UpdateAddSelectionSummary();
    }

    private void ManualNewSourceButton_Click(object sender, RoutedEventArgs e)
    {
        OpenManualSourceEditor(null);
    }

    private void ManualEditSourceButton_Click(object sender, RoutedEventArgs e)
    {
        if (AddGrid.SelectedItem is not IbaseSection section)
        {
            MessageBox.Show(
                "Выберите базу, добавленную вручную, для редактирования.",
                "Ручной источник",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        OpenManualSourceEditor(section);
    }

    private void ManualDuplicateSourceButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (AddGrid.SelectedItem is not IbaseSection section)
            {
                MessageBox.Show(
                    "Выберите базу, добавленную вручную, для создания копии.",
                    "Ручной источник",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var copy = CloneSection(section);
            copy.Name = BuildManualCopyName(copy.Name);
            OpenManualSourceEditor(copy, true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ручной источник", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ManualDeleteSourceButton_Click(object sender, RoutedEventArgs e)
    {
        DeleteManualSourceSelection();
    }

    private void ManualClearSourceButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_manualSourceSections.Count == 0)
            {
                MessageBox.Show(
                    "Ручной источник уже пуст.",
                    "Ручной источник",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                $"Удалить все базы, добавленные вручную?{Environment.NewLine}{Environment.NewLine}Записей: {_manualSourceSections.Count}",
                "Ручной источник",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            _manualSourceSections.Clear();
            SetAddSourceMode(AddSourceMode.Manual);
            _viewModel.SetStatus("Ручной источник очищен.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ручной источник", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void TemplateSourceRadioButton_Checked(object sender, RoutedEventArgs e)
    {
        SetAddSourceMode(AddSourceMode.Template);
    }

    private void ActiveProfileSourceRadioButton_Checked(object sender, RoutedEventArgs e)
    {
        SetAddSourceMode(AddSourceMode.ActiveProfile);
    }

    private void ManualSourceRadioButton_Checked(object sender, RoutedEventArgs e)
    {
        SetAddSourceMode(AddSourceMode.Manual);

        if (_manualSourceSections.Count == 0)
        {
            OpenManualSourceEditor(null);
        }
    }

    private void AddBasesButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selected = AddGrid.SelectedItems.Cast<IbaseSection>().ToList();
            if (selected.Count == 0)
            {
                throw new InvalidOperationException("Выберите хотя бы одну базу для синхронизации.");
            }

            var syncOptions = _viewModel.BuildSyncUpdateOptions();
            var availableUsers = _viewModel.UserProfiles.ToList();

            if (availableUsers.Count == 0)
            {
                throw new InvalidOperationException("Не найдены пользователи Windows, к которым можно применить операцию.");
            }

            var previewDetails = _previewMutationService.PreviewAddBasesDetailsForSelectedProfiles(selected, syncOptions, availableUsers);
            var plannedAdds = previewDetails.Rows.Count(row =>
                string.Equals(row.Status, "Будет добавлена", StringComparison.OrdinalIgnoreCase));
            var plannedUpdates = previewDetails.Rows.Count(row =>
                string.Equals(row.Status, "Будет обновлена", StringComparison.OrdinalIgnoreCase));

            previewDetails = new OperationPreviewDetails
            {
                Title = previewDetails.Title,
                Summary =
                    $"Выбрано баз: {selected.Count}. Найдено профилей Windows: {availableUsers.Count}. " +
                    $"Планируется добавлений: {plannedAdds}; обновлений: {plannedUpdates}. " +
                    "Фактическое количество выбранных пользователей показано над таблицей.",
                Rows = previewDetails.Rows,
                PresetKind = InfobaseOperationKind.AddOrUpdate,
                AllowSelection = previewDetails.AllowSelection,
                ShowCreateMissingFiles = previewDetails.ShowCreateMissingFiles,
                CreateMissingFiles = previewDetails.CreateMissingFiles,
                MissingFilesHint = previewDetails.MissingFilesHint,
                ShowSyncOptions = true,
                ShowBackupOption = true,
                SyncUpdateName = syncOptions.UpdateName,
                SyncUpdateConnection = syncOptions.UpdateConnection,
                SyncUpdateAdditionalLines = syncOptions.UpdateAdditionalLines
            };

            var previewWindow = new PreviewWindow(
                previewDetails,
                async (request, cancellationToken) =>
                {
                    var selectedOptions = request.SyncOptions ?? syncOptions;
                    _viewModel.SyncUpdateName = selectedOptions.UpdateName;
                    _viewModel.SyncUpdateConnection = selectedOptions.UpdateConnection;
                    _viewModel.SyncUpdateAdditionalLines = selectedOptions.UpdateAdditionalLines;

                    OperationPreviewDetails resultDetails;
                    try
                    {
                        resultDetails = await ApplyMassProfileMergeAsync(
                            request,
                            selectedOptions,
                            availableUsers,
                            cancellationToken);
                    }
                    finally
                    {
                        _viewModel.LoadAll();
                        InitializeCollectionViews();
                        SetAddSourceMode(_addSourceMode);
                        RefreshAllViews();
                    }

                    AppendOperationAudit(
                        "Добавление и изменение баз",
                        request.SelectedRows,
                        resultDetails.Rows,
                        request.CreateBackup);

                    _viewModel.SetStatus("Добавление и изменение баз завершено.");
                    return resultDetails;
                })
            {
                Owner = this
            };

            previewWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка добавления или изменения баз", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteBasesFromProfilesButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selectedBases = AddGrid.SelectedItems.Cast<IbaseSection>().ToList();
            if (selectedBases.Count == 0)
            {
                throw new InvalidOperationException("Выберите хотя бы одну базу для удаления.");
            }

            var availableUsers = _viewModel.UserProfiles.ToList();
            if (availableUsers.Count == 0)
            {
                throw new InvalidOperationException("Не найдены пользователи Windows.");
            }

            var rows = new ObservableCollection<PreviewDiffRow>(availableUsers.Select(user =>
                new PreviewDiffRow
                {
                    Target = user.Name,
                    ProfilePath = user.ProfilePath,
                    ItemName = $"Выбрано баз: {selectedBases.Count}",
                    BeforeValue = user.RequiresElevationForIbases && user.IsIbasesStatusVerified
                        ? "Список проверен через UAC"
                        : !user.IsIbasesStatusVerified
                        ? "Статус файла не проверен"
                        : user.HasIbasesFile ? "Файл найден" : "Нет файла",
                    AfterValue = "Удалить найденные совпадения",
                    Status = user.RequiresElevationForIbases && user.IsIbasesStatusVerified
                        ? "Будет выполнен через UAC"
                        : !user.IsIbasesStatusVerified
                        ? "Доступ будет проверен при выполнении"
                        : user.HasIbasesFile ? "Будет проверен" : "Нет файла ibases.v8i",
                    CanSelect = user.RequiresElevationForIbases || !user.IsIbasesStatusVerified || user.HasIbasesFile,
                    IsSelected = user.RequiresElevationForIbases || !user.IsIbasesStatusVerified || user.HasIbasesFile,
                    ExpectedFileSnapshot = user.IsIbasesStatusVerified && user.HasIbasesFile &&
                                           !user.RequiresElevationForIbases
                        ? _viewModel.CaptureIbasesSnapshot(user.IbasesPath)
                        : null
                }));

            var previewDetails = new OperationPreviewDetails
            {
                Title = "Предпросмотр удаления баз",
                Summary =
                    $"Выбрано баз: {selectedBases.Count}. Отметьте пользователей Windows для удаления совпадений по Ref, пути или URL.",
                Rows = rows,
                PresetKind = InfobaseOperationKind.Delete,
                AllowSelection = true,
                ShowBackupOption = true
            };

            var previewWindow = new PreviewWindow(
                previewDetails,
                async (request, cancellationToken) =>
                {
                    OperationPreviewDetails resultDetails;
                    try
                    {
                        resultDetails = await ApplyMassProfileDeleteAsync(
                            request,
                            selectedBases,
                            availableUsers,
                            cancellationToken);
                    }
                    finally
                    {
                        _viewModel.LoadAll();
                        InitializeCollectionViews();
                        SetAddSourceMode(_addSourceMode);
                        RefreshAllViews();
                    }

                    AppendOperationAudit(
                        "Удаление баз",
                        request.SelectedRows,
                        resultDetails.Rows,
                        request.CreateBackup);
                    return resultDetails;
                })
            {
                Owner = this
            };

            previewWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Удаление баз", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AppendOperationAudit(
        string operation,
        IReadOnlyCollection<PreviewDiffRow> selectedRows,
        IReadOnlyCollection<PreviewDiffRow> resultRows,
        bool createBackup)
    {
        var errors = resultRows.Count(row => row.Status.StartsWith("Ошибка", StringComparison.OrdinalIgnoreCase));
        AppendOperationAudit(operation, selectedRows, resultRows.Count - errors, errors, createBackup);
    }

    private void AppendOperationAudit(
        string operation,
        IReadOnlyCollection<PreviewDiffRow> selectedRows,
        int successfulOperations,
        int errors,
        bool createBackup)
    {
        _auditLogService.TryAppend(new OperationAuditEntry(
            DateTimeOffset.Now,
            operation,
            selectedRows.Select(row => row.Target).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList(),
            selectedRows.Count,
            successfulOperations,
            errors,
            createBackup));
    }

    private async Task<OperationPreviewDetails> ApplyMassProfileMergeAsync(
        PreviewApplySelection selection,
        SyncUpdateOptions options,
        IReadOnlyCollection<WindowsProfileItem> availableUsers,
        CancellationToken cancellationToken)
    {
        var profiles = availableUsers.ToDictionary(item => item.ProfilePath, StringComparer.OrdinalIgnoreCase);
        var groups = selection.SelectedRows
            .Where(row => row.SourceSection is not null && !string.IsNullOrWhiteSpace(row.ProfilePath))
            .GroupBy(row => row.ProfilePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var operations = groups.Select(group =>
        {
            profiles.TryGetValue(group.Key, out var profile);
            var snapshot = group.First().ExpectedFileSnapshot;
            return new ProfileIbasesMutationRequest(
                group.Key,
                ProfileIbasesMutationKind.Merge,
                group.Select(row => IbaseSectionDomainAdapter.ToCoreSection(row.SourceSection!)).ToList(),
                UpdateOptions: new InfobaseUpdateOptions(
                    options.UpdateName,
                    options.UpdateRef,
                    options.UpdateConnection,
                    options.UpdateAdditionalLines),
                CreateMissingFile: selection.CreateMissingFiles,
                CreateBackup: selection.CreateBackup,
                ExpectedContentHash: profile?.IsIbasesStatusVerified == true
                    ? snapshot?.ContentHash
                    : null);
        }).ToList();

        var requiresElevation = groups.Any(group =>
            !profiles.TryGetValue(group.Key, out var profile) ||
            !profile.IsIbasesStatusVerified ||
            profile.RequiresElevationForIbases);
        var results = await _profileMutationCoordinator.ApplyAsync(
            operations,
            requiresElevation,
            cancellationToken);
        return BuildMassMutationResult(
            "Результат добавления и изменения баз",
            groups,
            results,
            result => result.Added,
            result => result.Updated,
            "Добавлено баз",
            "Обновлено баз");
    }

    private async Task<OperationPreviewDetails> ApplyMassProfileDeleteAsync(
        PreviewApplySelection selection,
        IReadOnlyCollection<IbaseSection> selectedBases,
        IReadOnlyCollection<WindowsProfileItem> availableUsers,
        CancellationToken cancellationToken)
    {
        var profiles = availableUsers.ToDictionary(item => item.ProfilePath, StringComparer.OrdinalIgnoreCase);
        var groups = selection.SelectedRows
            .Where(row => !string.IsNullOrWhiteSpace(row.ProfilePath))
            .GroupBy(row => row.ProfilePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var operations = groups.Select(group =>
        {
            profiles.TryGetValue(group.Key, out var profile);
            return new ProfileIbasesMutationRequest(
                group.Key,
                ProfileIbasesMutationKind.Delete,
                selectedBases.Select(IbaseSectionDomainAdapter.ToCoreSection).ToList(),
                CreateBackup: selection.CreateBackup,
                ExpectedContentHash: profile?.IsIbasesStatusVerified == true
                    ? group.First().ExpectedFileSnapshot?.ContentHash
                    : null);
        }).ToList();

        var requiresElevation = groups.Any(group =>
            !profiles.TryGetValue(group.Key, out var profile) ||
            !profile.IsIbasesStatusVerified ||
            profile.RequiresElevationForIbases);
        var results = await _profileMutationCoordinator.ApplyAsync(
            operations,
            requiresElevation,
            cancellationToken);
        return BuildMassMutationResult(
            "Результат удаления баз",
            groups,
            results,
            result => result.Removed,
            _ => 0,
            "Удалено баз",
            null);
    }

    private static OperationPreviewDetails BuildMassMutationResult(
        string title,
        IReadOnlyList<IGrouping<string, PreviewDiffRow>> groups,
        IReadOnlyList<ProfileIbasesMutationOperationResult> operations,
        Func<ProfileIbasesMutationResult, int> primaryCounter,
        Func<ProfileIbasesMutationResult, int> secondaryCounter,
        string primaryLabel,
        string? secondaryLabel)
    {
        var operationByPath = operations.ToDictionary(item => item.ProfilePath, StringComparer.OrdinalIgnoreCase);
        var rows = new ObservableCollection<PreviewDiffRow>();
        var changedProfiles = 0;
        var unchangedProfiles = 0;
        var primary = 0;
        var secondary = 0;
        var backups = 0;
        var errors = 0;

        foreach (var group in groups)
        {
            var operation = operationByPath[group.Key];
            var source = group.First();
            if (operation.Error != ProfileIbasesMutationError.None || operation.Result is null)
            {
                errors++;
                rows.Add(new PreviewDiffRow
                {
                    Target = source.Target,
                    ProfilePath = group.Key,
                    ItemName = $"Выбрано записей: {group.Count()}",
                    BeforeValue = "Проверено",
                    AfterValue = "Изменения не применены",
                    Status = $"Ошибка: {GetProfileMutationErrorText(operation.Error)}",
                    CanSelect = false
                });
                continue;
            }

            var result = operation.Result;
            changedProfiles += result.Changed ? 1 : 0;
            unchangedProfiles += result.Changed ? 0 : 1;
            primary += primaryCounter(result);
            secondary += secondaryCounter(result);
            backups += string.IsNullOrWhiteSpace(result.BackupPath) ? 0 : 1;
            rows.Add(new PreviewDiffRow
            {
                Target = source.Target,
                ProfilePath = group.Key,
                ItemName = $"Выбрано записей: {group.Count()}",
                BeforeValue = "Проверено",
                AfterValue = "Операция завершена",
                Status = result.Changed ? "Изменено" : "Без изменений",
                CanSelect = false
            });
        }

        var summaryLines = new List<string>
        {
            $"Проверено пользователей: {groups.Count}",
            $"Изменено пользователей: {changedProfiles}",
            $"{primaryLabel}: {primary}"
        };
        if (secondaryLabel is not null)
        {
            summaryLines.Add($"{secondaryLabel}: {secondary}");
        }
        summaryLines.Add($"Без изменений: {unchangedProfiles}");
        summaryLines.Add($"Ошибок: {errors}");
        summaryLines.Add($"Создано резервных копий: {backups}");

        return new OperationPreviewDetails
        {
            Title = title,
            Summary = string.Join(Environment.NewLine, summaryLines),
            Rows = rows,
            IsResultMode = true
        };
    }

    private static string GetProfileMutationErrorText(ProfileIbasesMutationError error) => error switch
    {
        ProfileIbasesMutationError.AccessDenied => "нет доступа даже после повышения прав",
        ProfileIbasesMutationError.FileChanged => "файл изменился после предпросмотра",
        ProfileIbasesMutationError.InvalidRequest => "операция неприменима к текущему файлу",
        _ => "не удалось изменить файл"
    };

}
