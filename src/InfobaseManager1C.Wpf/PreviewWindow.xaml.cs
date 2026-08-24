using System.IO;
using System.Text;
using System.Windows;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Wpf.Models;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class PreviewWindow : Window, IDisposable
{
    private static readonly InfobaseOperationPresetSerializer PresetSerializer = new();

    private readonly OperationPreviewDetails _details;
    private readonly Func<PreviewApplySelection, CancellationToken, Task<OperationPreviewDetails>>? _applyAction;
    private readonly bool _supportsMissingFiles;
    private readonly bool _supportsSyncOptions;
    private CancellationTokenSource? _applyCancellation;
    private bool _isApplying;

    public bool WasApplied { get; private set; }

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
        Func<PreviewApplySelection, CancellationToken, Task<OperationPreviewDetails>>? applyAction)
    {
        _details = details;
        _applyAction = applyAction;
        _supportsMissingFiles = details.ShowCreateMissingFiles;
        _supportsSyncOptions = details.ShowSyncOptions;
        InitializeComponent();
        DataContext = details;
        UpdateWindowState();
        UpdateSelectionSummary();
    }

    private void ExportTxtButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Сохранить предпросмотр в TXT",
            Filter = "Текстовый файл (*.txt)|*.txt|Все файлы (*.*)|*.*",
            FileName = "preview.txt"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var lines = new List<string>
        {
            _details.Title,
            string.Empty,
            _details.Summary,
            string.Empty
        };

        lines.AddRange(_details.Rows.Select(row =>
            $"{row.Target} | {row.ItemName} | {row.BeforeValue} | {row.AfterValue} | {row.Status}"));

        File.WriteAllLines(dialog.FileName, lines, new UTF8Encoding(false));
    }

    private void SavePresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selectedRows = _details.Rows.Where(row => row.IsSelected).ToList();
            if (selectedRows.Count == 0)
            {
                MessageBox.Show(this, "Выберите хотя бы одну строку для сохранения набора.", "Набор операций", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = "Сохранить набор операций",
                Filter = "Набор операций 1С (*.1cops.json)|*.1cops.json|JSON (*.json)|*.json",
                FileName = "operations.1cops.json"
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            var preset = new InfobaseOperationPreset
            {
                OperationKind = _details.PresetKind,
                CreateMissingFiles = _details.CreateMissingFiles,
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
            MessageBox.Show(this, ex.Message, "Ошибка сохранения набора", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadPresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new OpenFileDialog
            {
                Title = "Загрузить набор операций",
                Filter = "Набор операций 1С (*.1cops.json)|*.1cops.json|JSON (*.json)|*.json"
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            if (new FileInfo(dialog.FileName).Length > InfobaseOperationPresetSerializer.MaximumJsonLength)
            {
                throw new InvalidDataException("Файл набора операций слишком большой.");
            }

            var preset = PresetSerializer.Deserialize(File.ReadAllText(dialog.FileName, Encoding.UTF8));
            if (preset.OperationKind != _details.PresetKind)
            {
                throw new InvalidDataException("Набор создан для другого вида операции.");
            }

            var selectedKeys = preset.Items
                .Select(item => BuildPresetItemKey(item.Target, item.ItemName))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var matched = 0;
            foreach (var row in _details.Rows)
            {
                row.IsSelected = row.CanSelect && selectedKeys.Contains(BuildPresetItemKey(row.Target, row.ItemName));
                if (row.IsSelected)
                {
                    matched++;
                }
            }

            _details.CreateMissingFiles = preset.CreateMissingFiles;
            _details.CreateBackup = preset.CreateBackup;
            _details.SyncUpdateName = preset.UpdateName;
            _details.SyncUpdateConnection = preset.UpdateConnection;
            _details.SyncUpdateAdditionalLines = preset.UpdateAdditionalLines;
            UpdateSelectionSummary();

            MessageBox.Show(
                this,
                $"Набор загружен в текущий предпросмотр. Совпало операций: {matched} из {preset.Items.Count}.{Environment.NewLine}{Environment.NewLine}" +
                "Перед применением проверьте строки и параметры.",
                "Набор операций",
                MessageBoxButton.OK,
                matched == preset.Items.Count ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Ошибка загрузки набора", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string BuildPresetItemKey(string target, string itemName) => $"{target.Trim()}\u001f{itemName.Trim()}";

    private void ExportCsvButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Сохранить предпросмотр в CSV",
            Filter = "CSV (*.csv)|*.csv|Все файлы (*.*)|*.*",
            FileName = "preview.csv"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var lines = new List<string>
        {
            "WindowsUser,Item,Before,After,Status"
        };

        lines.AddRange(_details.Rows.Select(row =>
            string.Join(",",
                EscapeCsv(row.Target),
                EscapeCsv(row.ItemName),
                EscapeCsv(row.BeforeValue),
                EscapeCsv(row.AfterValue),
                EscapeCsv(row.Status))));

        File.WriteAllLines(dialog.FileName, lines, new UTF8Encoding(false));
    }

    private static string EscapeCsv(string value)
    {
        var safeValue = value ?? string.Empty;
        return $"\"{safeValue.Replace("\"", "\"\"")}\"";
    }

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
        foreach (var row in _details.Rows)
        {
            row.IsSelected = row.CanSelect &&
                             !row.Status.Contains("Нет файла", StringComparison.OrdinalIgnoreCase);
        }

        UpdateSelectionSummary();
    }

    private void ClearSelectionButton_Click(object sender, RoutedEventArgs e)
    {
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

        _details.ShowCreateMissingFiles = _supportsMissingFiles && selectedRows.Any(row =>
            row.Status.Contains("Нет файла", StringComparison.OrdinalIgnoreCase));
        _details.ShowSyncOptions = _supportsSyncOptions && selectedRows.Any(row =>
            row.Status.Contains("обнов", StringComparison.OrdinalIgnoreCase));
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
                CreateMissingFiles = _details.CreateMissingFiles,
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
