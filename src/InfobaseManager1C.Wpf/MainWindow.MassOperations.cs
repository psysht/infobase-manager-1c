using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
        UpdateOperationSummary();
    }

    private void ClearAddButton_Click(object sender, RoutedEventArgs e)
    {
        AddGrid.UnselectAll();
        UpdateAddSelectionSummary();
        UpdateOperationSummary();
    }

    private void AddGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateAddSelectionSummary();
        UpdateOperationSummary();
    }

    private void RowSelectionCheckBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox checkBox)
        {
            return;
        }

        DependencyObject? current = checkBox;
        while (current is not null && current is not DataGridRow)
        {
            current = VisualTreeHelper.GetParent(current);
        }

        if (current is DataGridRow row)
        {
            row.IsSelected = !row.IsSelected;
            row.Focus();
            e.Handled = true;
        }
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
        UpdateOperationSummary();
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

    private void AddScopeCurrent_Checked(object sender, RoutedEventArgs e)
    {
        _viewModel.AddBasesToAllProfiles = false;
        UpdateOperationSummary();
    }

    private void AddScopeAll_Checked(object sender, RoutedEventArgs e)
    {
        _viewModel.AddBasesToAllProfiles = true;
        UpdateOperationSummary();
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

            var preview = _previewMutationService.PreviewAddBasesToSelectedProfiles(selected, syncOptions, availableUsers);
            var previewDetails = _previewMutationService.PreviewAddBasesDetailsForSelectedProfiles(selected, syncOptions, availableUsers);

            previewDetails = new OperationPreviewDetails
            {
                Title = previewDetails.Title,
                Summary =
                    $"Выбрано баз: {selected.Count}. Найдено профилей Windows: {preview.Checked}. " +
                    $"Планируется добавлений: {preview.PlannedAdds}; обновлений: {preview.PlannedUpdates}. " +
                    "Фактическое количество выбранных пользователей показано над таблицей.",
                Rows = previewDetails.Rows,
                AllowSelection = previewDetails.AllowSelection,
                ShowCreateMissingFiles = previewDetails.ShowCreateMissingFiles,
                CreateMissingFiles = previewDetails.CreateMissingFiles,
                MissingFilesHint = previewDetails.MissingFilesHint,
                ShowSyncOptions = true,
                ShowBackupOption = true,
                SyncUpdateName = syncOptions.UpdateName,
                SyncUpdateRef = false,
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

}
