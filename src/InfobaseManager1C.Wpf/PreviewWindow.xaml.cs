using System.IO;
using System.Text;
using System.Windows;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class PreviewWindow : Window, IDisposable
{
    private static readonly InfobaseOperationPresetSerializer PresetSerializer = new();

    private readonly OperationPreviewDetails _details;
    private readonly Func<PreviewApplySelection, CancellationToken, Task<OperationPreviewDetails>>? _applyAction;
    private readonly bool _supportsSyncOptions;
    private CancellationTokenSource? _applyCancellation;
    private bool _isApplying;
    private List<PreviewDiffRow> _previewRows = new();
    private readonly HashSet<(string, string, string?)> _selectedRowKeys = new();
    private readonly Func<SyncUpdateOptions, bool, CancellationToken, Task<OperationPreviewDetails>>? _readPreview;
    private bool _hasRead;

    public bool WasApplied { get; private set; }

    private void UserSearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (PreviewGrid is null) return;
        System.Windows.Data.CollectionViewSource.GetDefaultView(_details.Rows).Refresh();
    }

    private void ExistingOnlyCheckBox_Click(object sender, RoutedEventArgs e) => ApplyOperationMode();

    private void ApplyOperationMode()
    {
        if (!_supportsSyncOptions || _details.IsResultMode) return;
        RememberSelection();
        _details.Rows.Clear();
        foreach (var row in _previewRows)
        {
            // Only confirmed matches belong to the existing-only preview.
            // Unknown profiles can be included after the explicit read operation.
            if (_details.UpdateExistingOnly && row.ExistingSection is null)
            {
                continue;
            }
            var unknown = row.ExpectedFileSnapshot is null && row.ExpectedContentHash is null && row.CanSelect;
            var merged = row.ExistingSection is not null && row.SourceSection is not null
                ? IbaseSectionDomainAdapter.Merge(row.ExistingSection, row.SourceSection, new SyncUpdateOptions
                {
                    UpdateName = _details.SyncUpdateName,
                    UpdateConnection = _details.SyncUpdateConnection,
                    UpdateAdditionalLines = _details.SyncUpdateAdditionalLines
                }) : null;
            var changed = merged is not null && !IbaseSectionDomainAdapter.AreExactlySame(row.ExistingSection!, merged);
            // A matching base remains selectable even when current options produce no changes.
            // Execution safely treats such a selection as a no-op.
            var canSelect = merged is not null || row.CanSelect;
            _details.Rows.Add(new PreviewDiffRow
            {
                Target = row.Target,
                ProfilePath = row.ProfilePath,
                ItemName = row.ItemName,
                BeforeValue = row.BeforeValue,
                AfterValue = merged is not null
                    ? $"{merged.Name}{Environment.NewLine}{merged.ConnectValue}" +
                      (_details.SyncUpdateAdditionalLines ? "\nДоп. строки: из источника" : string.Empty) : row.AfterValue,
                Status = merged is not null ? changed ? "Будет обновлена" : "Без изменений" : unknown && _details.UpdateExistingOnly
                    ? "Будет изменена только при наличии; требуется проверка" : row.Status,
                CanSelect = canSelect,
                IsSelected = canSelect && _selectedRowKeys.Contains(RowKey(row)),
                SourceSection = row.SourceSection,
                ExistingSection = row.ExistingSection,
                ExpectedFileSnapshot = row.ExpectedFileSnapshot,
                ExpectedContentHash = row.ExpectedContentHash,
                RequiresElevation = row.RequiresElevation
            });
        }
        OperationModeTextBlock.Text = _details.UpdateExistingOnly
            ? "Показаны только существующие базы. Недоступные профили учитываются отдельно. " +
              "Строки «Без изменений» можно выбрать — повторной записи не будет."
            : "Режим: добавление и изменение. Отсутствующие базы будут добавлены выбранным пользователям.";
        AddOrUpdateRadioButton.IsChecked = !_details.UpdateExistingOnly;
        UpdateSelectionSummary();
    }

    private static (string, string, string?) RowKey(PreviewDiffRow row) => (row.ProfilePath, row.ItemName, row.SourceSection?.Body);

    private void AddOrUpdateRadioButton_Click(object sender, RoutedEventArgs e)
    {
        _details.UpdateExistingOnly = false;
        ApplyOperationMode();
    }

    private void RememberSelection()
    {
        foreach (var row in _details.Rows.Where(row => row.CanSelect))
        {
            if (row.IsSelected) _selectedRowKeys.Add(RowKey(row));
            else _selectedRowKeys.Remove(RowKey(row));
        }
    }

    private async void ReadProfilesButton_Click(object sender, RoutedEventArgs e) => await ReadPreviewAsync(true);

    private async void RefreshPreviewButton_Click(object sender, RoutedEventArgs e) => await ReadPreviewAsync(false);

    private async Task ReadPreviewAsync(bool elevate)
    {
        if (_readPreview is null || _isApplying) return;
        RememberSelection();
        SetApplyingState(true);
        _applyCancellation = new CancellationTokenSource();
        try
        {
            var preview = await _readPreview(new SyncUpdateOptions
            {
                UpdateName = _details.SyncUpdateName,
                UpdateConnection = _details.SyncUpdateConnection,
                UpdateAdditionalLines = _details.SyncUpdateAdditionalLines
            }, elevate, _applyCancellation.Token);
            ReadSummaryTextBlock.Text = preview.ReadSummary;
            ReadProfilesButton.Visibility = preview.HasInaccessibleProfiles ? Visibility.Visible : Visibility.Collapsed;
            _previewRows = preview.Rows.ToList();
            _details.Rows.Clear();
            foreach (var row in _previewRows)
            {
                row.IsSelected = row.CanSelect && (!_hasRead ? row.IsSelected : _selectedRowKeys.Contains(RowKey(row)));
                _details.Rows.Add(row);
            }
            ApplyOperationMode();
            _hasRead = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Проверка списков", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _applyCancellation.Dispose();
            _applyCancellation = null;
            SetApplyingState(false);
        }
    }

    public PreviewWindow(OperationPreviewDetails details, Func<PreviewApplySelection, OperationPreviewDetails>? applyAction = null)
        : this(
            details,
            applyAction is null
                ? null
                : (selection, _) => Task.FromResult(applyAction(selection)))
    {
    }

    public PreviewWindow(
        OperationPreviewDetails details,
        Func<PreviewApplySelection, CancellationToken, Task<OperationPreviewDetails>>? applyAction,
        Func<SyncUpdateOptions, bool, CancellationToken, Task<OperationPreviewDetails>>? readPreview = null)
    {
        _details = details;
        _applyAction = applyAction;
        _readPreview = readPreview;
        _previewRows = details.Rows.ToList();
        _supportsSyncOptions = details.ShowSyncOptions;
        InitializeComponent();
        DataContext = details;
        System.Windows.Data.CollectionViewSource.GetDefaultView(_details.Rows).Filter = item =>
            item is PreviewDiffRow row && row.Target.Contains(UserSearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase);
        ReadProfilesButton.Visibility = Visibility.Collapsed;
        RefreshPreviewButton.Visibility = readPreview is null ? Visibility.Collapsed : Visibility.Visible;
        if (readPreview is not null) Loaded += async (_, _) => await ReadPreviewAsync(false);
        ApplyOperationMode();
        UpdateWindowState();
        UpdateSelectionSummary();
    }

    private void SavePresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selectedRows = _details.Rows.Where(row => row.IsSelected).ToList();
            if (selectedRows.Count == 0)
            {
                MessageBox.Show(this, "Выберите хотя бы одну строку.", "Сохранение выбора", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = "Сохранить выбор операции",
                Filter = "Выбор операции 1С (*.1cops.json)|*.1cops.json|JSON (*.json)|*.json",
                FileName = "selection.1cops.json"
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            var preset = new InfobaseOperationPreset
            {
                OperationKind = _details.PresetKind,
                CreateMissingFiles = _details.CreateMissingFiles,
                UpdateExistingOnly = _details.UpdateExistingOnly,
                CreateBackup = _details.CreateBackup,
                UpdateName = _details.SyncUpdateName,
                UpdateConnection = _details.SyncUpdateConnection,
                UpdateAdditionalLines = _details.SyncUpdateAdditionalLines,
                Items = selectedRows
                    .Select(row => new InfobaseOperationPresetItem(row.Target, row.ItemName))
                    .Distinct()
                    .ToList()
            };

            File.WriteAllText(dialog.FileName, PresetSerializer.Serialize(preset), new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Ошибка сохранения выбора", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadPresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new OpenFileDialog
            {
                Title = "Загрузить выбор операции",
                Filter = "Выбор операции 1С (*.1cops.json)|*.1cops.json|JSON (*.json)|*.json"
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            if (new FileInfo(dialog.FileName).Length > InfobaseOperationPresetSerializer.MaximumJsonLength)
            {
                throw new InvalidDataException("Файл сохранённого выбора слишком большой.");
            }

            var preset = PresetSerializer.Deserialize(File.ReadAllText(dialog.FileName, Encoding.UTF8));
            if (preset.OperationKind != _details.PresetKind)
            {
                throw new InvalidDataException("Выбор сохранён для другого вида операции.");
            }

            var selectedKeys = preset.Items
                .Select(item => BuildPresetItemKey(item.Target, item.ItemName))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            _selectedRowKeys.Clear();
            _details.CreateMissingFiles = preset.CreateMissingFiles;
            _details.UpdateExistingOnly = preset.UpdateExistingOnly;
            _details.CreateBackup = preset.CreateBackup;
            _details.SyncUpdateName = preset.UpdateName;
            _details.SyncUpdateConnection = preset.UpdateConnection;
            _details.SyncUpdateAdditionalLines = preset.UpdateAdditionalLines;
            ApplyOperationMode();
            var matched = 0;
            foreach (var row in _details.Rows)
            {
                row.IsSelected = row.CanSelect && selectedKeys.Contains(BuildPresetItemKey(row.Target, row.ItemName));
                if (row.IsSelected)
                {
                    matched++;
                }
            }

            _selectedRowKeys.Clear();
            RememberSelection();
            UpdateSelectionSummary();

            MessageBox.Show(
                this,
                $"Выбор загружен в текущий предпросмотр. Совпало операций: {matched} из {preset.Items.Count}.{Environment.NewLine}{Environment.NewLine}" +
                "Перед применением проверьте строки и параметры.",
                "Загрузка выбора",
                MessageBoxButton.OK,
                matched == preset.Items.Count ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Ошибка загрузки выбора", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string BuildPresetItemKey(string target, string itemName) => $"{target.Trim()}\u001f{itemName.Trim()}";

    private void SelectionCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.CheckBox { DataContext: PreviewDiffRow row } checkBox)
        {
            row.IsSelected = checkBox.IsChecked == true;
        }

        UpdateSelectionSummary();
    }

    private void SelectAvailableButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in PreviewGrid.Items.OfType<PreviewDiffRow>())
        {
            row.IsSelected = row.CanSelect &&
                             !row.Status.Contains("Нет файла", StringComparison.OrdinalIgnoreCase);
        }

        UpdateSelectionSummary();
    }

    private void ClearSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        _selectedRowKeys.Clear();
        foreach (var row in _details.Rows)
        {
            row.IsSelected = false;
        }

        UpdateSelectionSummary();
    }

    private void UpdateSelectionSummary()
    {
        if (SelectionSummaryTextBlock is null)
        {
            return;
        }

        var selectedRows = _details.Rows.Where(row => row.IsSelected).ToList();
        var usersCount = selectedRows
            .GroupBy(
                row => string.IsNullOrWhiteSpace(row.ProfilePath)
                    ? $"name:{row.Target.Trim()}"
                    : $"path:{Path.GetFullPath(row.ProfilePath).TrimEnd(Path.DirectorySeparatorChar)}",
                StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Key)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        SelectionSummaryTextBlock.Text =
            $"Выбрано пользователей: {usersCount}. Операций: {selectedRows.Count}.";

        UpdateContextualPanels(selectedRows);
    }

    private void UpdateContextualPanels(IReadOnlyCollection<PreviewDiffRow> selectedRows)
    {
        if (_details.IsResultMode)
        {
            _details.ShowCreateMissingFiles = false;
            _details.ShowSyncOptions = false;
            return;
        }

        _details.ShowCreateMissingFiles = _supportsSyncOptions && !_details.UpdateExistingOnly;
        _details.ShowSyncOptions = _supportsSyncOptions;
    }

    private async void ContinueButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isApplying)
        {
            return;
        }

        if (_details.IsResultMode)
        {
            DialogResult = WasApplied;
            Close();
            return;
        }

        if (_applyAction is null)
        {
            DialogResult = true;
            Close();
            return;
        }

        var selectedRows = _details.Rows
            .Where(row => row.IsSelected)
            .ToList();

        var selectedMissingFiles = selectedRows
            .Any(row => row.Status.Contains("Нет файла", StringComparison.OrdinalIgnoreCase));

        if (selectedRows.Count == 0)
        {
            MessageBox.Show(this, "Выберите хотя бы одну строку для применения.", "Предпросмотр", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (selectedMissingFiles && !_details.CreateMissingFiles)
        {
            MessageBox.Show(
                this,
                "Для выбранных строк без файла ibases.v8i включите опцию создания файла или снимите их с применения.",
                "Предпросмотр",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        try
        {
            SetApplyingState(true);
            _applyCancellation = new CancellationTokenSource();
            var resultDetails = await _applyAction(new PreviewApplySelection
            {
                SelectedRows = selectedRows,
                CreateMissingFiles = _details.CreateMissingFiles && !_details.UpdateExistingOnly,
                UpdateExistingOnly = _details.UpdateExistingOnly,
                CreateBackup = _details.CreateBackup,
                SyncOptions = _details.ShowSyncOptions
                    ? new SyncUpdateOptions
                    {
                        UpdateName = _details.SyncUpdateName,
                        UpdateRef = false,
                        UpdateConnection = _details.SyncUpdateConnection,
                        UpdateAdditionalLines = _details.SyncUpdateAdditionalLines
                    }
                    : null
            }, _applyCancellation.Token);

            _details.Title = resultDetails.Title;
            _details.Summary = resultDetails.Summary;
            _details.Rows.Clear();
            foreach (var row in resultDetails.Rows)
            {
                _details.Rows.Add(row);
            }

            _details.AllowSelection = false;
            _details.ShowCreateMissingFiles = false;
            _details.ShowSyncOptions = false;
            _details.ShowBackupOption = false;
            _details.IsResultMode = true;
            WasApplied = true;
            UpdateWindowState();
            UpdateSelectionSummary();
        }
        catch (OperationCanceledException)
        {
            MessageBox.Show(this, "Операция отменена. Уже завершённые изменения сохранены и показаны после обновления списков.", "Операция отменена", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Ошибка применения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _applyCancellation?.Dispose();
            _applyCancellation = null;
            SetApplyingState(false);
        }
    }

    private void SetApplyingState(bool isApplying)
    {
        _isApplying = isApplying;
        ContinueButton.IsEnabled = !isApplying;
        PreviewGrid.IsEnabled = !isApplying;
        ReadProfilesButton.IsEnabled = !isApplying;
        RefreshPreviewButton.IsEnabled = !isApplying;
        PreviewOptionsPanel.IsEnabled = !isApplying;
        ReadProgress.Visibility = isApplying ? Visibility.Visible : Visibility.Collapsed;
        ExistingOnlyCheckBox.IsEnabled = !isApplying;
        CancelButton.IsEnabled = true;
        CancelButton.Content = isApplying ? "Остановить" : "Отмена";
        CancelButton.ToolTip = isApplying
            ? "Остановить операцию после текущего файла"
            : "Закрыть окно без выполнения операции";

        if (isApplying)
        {
            ContinueButton.Content = "Выполняется…";
            SelectionSummaryTextBlock.Text = "Операция выполняется. Закрытие окна временно заблокировано.";
            return;
        }

        UpdateWindowState();
        UpdateSelectionSummary();
    }

    private void UpdateWindowState()
    {
        var showPresetActions = _details.AllowSelection && !_details.IsResultMode &&
                                _details.PresetKind != InfobaseOperationKind.None;
        SavePresetButton.Visibility = showPresetActions ? Visibility.Visible : Visibility.Collapsed;
        LoadPresetButton.Visibility = showPresetActions ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.Visibility = _details.IsResultMode ? Visibility.Collapsed : Visibility.Visible;
        SelectionColumn.Visibility = _details.AllowSelection && !_details.IsResultMode
            ? Visibility.Visible
            : Visibility.Collapsed;
        ContinueButton.Content = _details.IsResultMode
            ? "Закрыть"
            : _applyAction is null
                ? "Продолжить"
                : "Применить";
        ContinueButton.Width = _details.IsResultMode ? 120 : 140;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isApplying)
        {
            _applyCancellation?.Cancel();
            CancelButton.IsEnabled = false;
            CancelButton.Content = "Остановка…";
            return;
        }

        DialogResult = false;
        Close();
    }

    private void PreviewWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_isApplying)
        {
            return;
        }

        e.Cancel = true;
        _applyCancellation?.Cancel();
        CancelButton.IsEnabled = false;
        CancelButton.Content = "Остановка…";
    }

    protected override void OnClosed(EventArgs e)
    {
        Dispose();
        base.OnClosed(e);
    }

    public void Dispose()
    {
        _applyCancellation?.Dispose();
        _applyCancellation = null;
        GC.SuppressFinalize(this);
    }
}
