using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class BackupManagerWindow : Window
{
    private readonly string _targetPath;
    private readonly BackupManagerService _backupService = new();
    private readonly ObservableCollection<BackupFileItem> _backups = [];
    private readonly Func<CancellationToken, Task<IReadOnlyList<BackupFileItem>>> _loadBackups;
    private readonly Func<CancellationToken, Task<IReadOnlyList<BackupFileItem>>>? _loadBackupsElevated;
    private readonly Func<BackupFileItem, CancellationToken, Task<string>> _restoreBackup;
    private readonly Action<IReadOnlyList<BackupFileItem>>? _backupsDeleted;
    private readonly Action<BackupFileItem, string>? _backupRestored;
    private bool _requiresElevation;

    public BackupManagerWindow(
        string targetPath,
        string contextLabel,
        Func<CancellationToken, Task<IReadOnlyList<BackupFileItem>>>? loadBackups = null,
        Func<CancellationToken, Task<IReadOnlyList<BackupFileItem>>>? loadBackupsElevated = null,
        Func<BackupFileItem, CancellationToken, Task<string>>? restoreBackup = null,
        Action<IReadOnlyList<BackupFileItem>>? backupsDeleted = null,
        Action<BackupFileItem, string>? backupRestored = null,
        bool allowDelete = true,
        bool allowOpenFolder = true)
    {
        InitializeComponent();
        _targetPath = targetPath;
        _loadBackups = loadBackups ?? (_ => Task.FromResult(_backupService.GetBackups(_targetPath)));
        _loadBackupsElevated = loadBackupsElevated;
        _restoreBackup = restoreBackup ?? ((backup, _) =>
            Task.FromResult(_backupService.RestoreBackup(_targetPath, backup.FullPath)));
        _backupsDeleted = backupsDeleted;
        _backupRestored = backupRestored;
        ContextTextBlock.Text = contextLabel;
        TargetPathTextBlock.Text = targetPath;
        BackupsGrid.ItemsSource = _backups;
        DeleteButton.Visibility = allowDelete ? Visibility.Visible : Visibility.Collapsed;
        OpenFolderButton.Visibility = allowOpenFolder ? Visibility.Visible : Visibility.Collapsed;
        Loaded += async (_, _) => await RefreshBackupsAsync();
    }

    public bool HasRestoredBackup { get; private set; }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) =>
        await RefreshBackupsAsync();

    private async void RefreshWithUacButton_Click(object sender, RoutedEventArgs e) =>
        await RefreshBackupsAsync(useElevation: true);

    private void BackupsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelectionState();

    private async void RestoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (BackupsGrid.SelectedItems.Count != 1 || BackupsGrid.SelectedItem is not BackupFileItem selected)
        {
            MessageBox.Show("Выберите одну резервную копию для восстановления.", "Резервные копии", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = MessageBox.Show(
            $"Восстановить файл из копии '{selected.FileName}'?{Environment.NewLine}{Environment.NewLine}Текущий файл перед восстановлением будет сохранен как новая резервная копия.",
            "Восстановление резервной копии",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            RestoreButton.IsEnabled = false;
            var safetyBackup = await _restoreBackup(selected, CancellationToken.None);
            _backupRestored?.Invoke(selected, safetyBackup);
            HasRestoredBackup = true;
            await RefreshBackupsAsync();
            StatusTextBlock.Text = string.IsNullOrWhiteSpace(safetyBackup)
                ? $"Файл восстановлен из копии {selected.FileName}."
                : $"Файл восстановлен. Предыдущее состояние сохранено: {Path.GetFileName(safetyBackup)}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка восстановления", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            UpdateSelectionState();
        }
    }

    private async void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = BackupsGrid.SelectedItems.Cast<BackupFileItem>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Выберите резервные копии для удаления.", "Резервные копии", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = MessageBox.Show(
            $"Безвозвратно удалить выбранные резервные копии?{Environment.NewLine}{Environment.NewLine}Будет удалено: {selected.Count}.",
            "Удаление резервных копий",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _backupService.DeleteBackups(_targetPath, selected.Select(item => item.FullPath));
            _backupsDeleted?.Invoke(selected);
            await RefreshBackupsAsync();
            StatusTextBlock.Text = $"Удалено резервных копий: {selected.Count}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка удаления", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _backupService.OpenBackupFolder(_targetPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Открытие папки", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private async Task RefreshBackupsAsync(bool useElevation = false)
    {
        try
        {
            RefreshButton.IsEnabled = false;
            RestoreButton.IsEnabled = false;
            DeleteButton.IsEnabled = false;
            _backups.Clear();
            var loader = useElevation && _loadBackupsElevated is not null
                ? _loadBackupsElevated
                : _loadBackups;
            foreach (var backup in await loader(CancellationToken.None))
            {
                _backups.Add(backup);
            }

            BackupsGrid.UnselectAll();
            StatusTextBlock.Text = _backups.Count == 0
                ? "Резервные копии не найдены."
                : $"Найдено резервных копий: {_backups.Count}.";
            SetElevationRequired(false);
            UpdateSelectionState();
        }
        catch (ElevationRequiredException)
        {
            SetElevationRequired(true);
            StatusTextBlock.Foreground = System.Windows.Media.Brushes.DarkOrange;
            StatusTextBlock.Text = "Нет доступа — требуются права администратора.";
        }
        catch (OperationCanceledException)
        {
            StatusTextBlock.Text = "Обновление отменено: запрос прав администратора не подтверждён.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Чтение резервных копий", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            RefreshButton.IsEnabled = true;
            UpdateSelectionState();
        }
    }

    private void SetElevationRequired(bool required)
    {
        _requiresElevation = required && _loadBackupsElevated is not null && !ProcessElevationService.IsElevated();
        BackupUacBanner.Visibility = _requiresElevation ? Visibility.Visible : Visibility.Collapsed;
        RefreshWithUacButton.Visibility = _requiresElevation ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.Width = 150;
        RefreshButton.Content = "Обновить";
        RefreshButton.ToolTip = "Перечитать список резервных копий с текущими правами";
        if (!_requiresElevation)
        {
            StatusTextBlock.Foreground = System.Windows.Media.Brushes.SeaGreen;
        }
    }

    private void UpdateSelectionState()
    {
        RestoreButton.IsEnabled = BackupsGrid.SelectedItems.Count == 1;
        DeleteButton.IsEnabled = BackupsGrid.SelectedItems.Count > 0;
    }
}
