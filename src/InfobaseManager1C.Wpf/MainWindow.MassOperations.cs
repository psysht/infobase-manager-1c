using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using InfobaseManager1C.Core.Domain;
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
                        resultDetails = await Task.Run(
                            () => _previewMutationService.ApplyAddBasesFromPreview(
                                request,
                                selectedOptions,
                                AppPaths.AppDirectory,
                                cancellationToken),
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
                    BeforeValue = user.HasIbasesFile ? "Файл найден" : "Нет файла",
                    AfterValue = "Удалить найденные совпадения",
                    Status = user.HasIbasesFile ? "Будет проверен" : "Нет файла ibases.v8i",
                    CanSelect = user.HasIbasesFile,
                    IsSelected = user.HasIbasesFile,
                    ExpectedFileSnapshot = user.HasIbasesFile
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
                    var selectedPaths = request.SelectedRows
                        .Select(row => row.ProfilePath)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var selectedUsers = availableUsers
                        .Where(user => selectedPaths.Contains(user.ProfilePath))
                        .ToList();
                    var expectedSnapshots = request.SelectedRows
                        .Where(row => row.ExpectedFileSnapshot is not null)
                        .ToDictionary(
                            row => row.ProfilePath,
                            row => row.ExpectedFileSnapshot!,
                            StringComparer.OrdinalIgnoreCase);

                    MultiProfileDeleteResult result;
                    try
                    {
                        result = await Task.Run(
                            () => _viewModel.DeleteBasesFromProfiles(
                                selectedUsers,
                                selectedBases,
                                request.CreateBackup,
                                expectedSnapshots,
                                reloadProfiles: false,
                                cancellationToken),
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
                        result.ProfileStatuses.Values.Count(status =>
                            !status.StartsWith("Ошибка", StringComparison.OrdinalIgnoreCase)),
                        result.Errors,
                        request.CreateBackup);

                    return new OperationPreviewDetails
                    {
                        Title = "Результат удаления баз",
                        Summary =
                            $"Проверено пользователей: {result.ProfilesChecked}{Environment.NewLine}" +
                            $"Изменено пользователей: {result.ProfilesChanged}{Environment.NewLine}" +
                            $"Удалено баз: {result.BasesRemoved}{Environment.NewLine}" +
                            $"Без изменений: {result.ProfilesUnchanged}{Environment.NewLine}" +
                            $"Ошибок: {result.Errors}{Environment.NewLine}" +
                            $"Создано резервных копий: {result.BackupPaths.Count}",
                        Rows = new ObservableCollection<PreviewDiffRow>(selectedUsers.Select(user =>
                            new PreviewDiffRow
                            {
                                Target = user.Name,
                                ItemName = $"Выбрано баз: {selectedBases.Count}",
                                BeforeValue = "Проверено",
                                AfterValue = "Операция завершена",
                                Status = result.ProfileStatuses.GetValueOrDefault(user.ProfilePath, "Не обработан")
                            }))
                    };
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

}
