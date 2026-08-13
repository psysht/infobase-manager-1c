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

    public BackupManagerWindow(string targetPath, string contextLabel)
    {
        InitializeComponent();
        _targetPath = targetPath;
        ContextTextBlock.Text = contextLabel;
        TargetPathTextBlock.Text = targetPath;
        BackupsGrid.ItemsSource = _backups;
        RefreshBackups();
    }

    public bool HasRestoredBackup { get; private set; }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => RefreshBackups();

    private void BackupsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelectionState();

    private void RestoreButton_Click(object sender, RoutedEventArgs e)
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
            var safetyBackup = _backupService.RestoreBackup(_targetPath, selected.FullPath);
            HasRestoredBackup = true;
            RefreshBackups();
            StatusTextBlock.Text = string.IsNullOrWhiteSpace(safetyBackup)
                ? $"Файл восстановлен из копии {selected.FileName}."
                : $"Файл восстановлен. Предыдущее состояние сохранено: {Path.GetFileName(safetyBackup)}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка восстановления", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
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
            RefreshBackups();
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

    private void RefreshBackups()
    {
        try
        {
            _backups.Clear();
            foreach (var backup in _backupService.GetBackups(_targetPath))
            {
                _backups.Add(backup);
            }

            BackupsGrid.UnselectAll();
            StatusTextBlock.Text = _backups.Count == 0
                ? "Резервные копии не найдены."
                : $"Найдено резервных копий: {_backups.Count}.";
            UpdateSelectionState();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Чтение резервных копий", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void UpdateSelectionState()
    {
        RestoreButton.IsEnabled = BackupsGrid.SelectedItems.Count == 1;
        DeleteButton.IsEnabled = BackupsGrid.SelectedItems.Count > 0;
    }
}
