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
    private void TemplateGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _viewModel.SelectTemplateSection(TemplateGrid.SelectedItem as IbaseSection);
        UpdateTemplateActionSummary();
    }

    private void TemplateGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TemplateGrid.SelectedItem is IbaseSection)
        {
            OpenTemplateEditorDialog();
        }
    }

    private void TemplateGrid_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            EditTemplateButton_Click(sender, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete)
        {
            DeleteTemplateButton_Click(sender, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (e.Key == Key.D && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            DuplicateTemplateButton_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void TemplateGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var dependencyObject = e.OriginalSource as DependencyObject;
        while (dependencyObject is not null && dependencyObject is not DataGridRow)
        {
            dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
        }

        if (dependencyObject is DataGridRow row && !row.IsSelected)
        {
            row.IsSelected = true;
            row.Focus();
        }
    }

    private void NewTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        TemplateGrid.SelectedItem = null;
        _viewModel.StartNewTemplateSection();
        OpenTemplateEditorDialog();
    }

    private void EditTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateGrid.SelectedItem is not IbaseSection)
        {
            MessageBox.Show("Выберите запись для редактирования.", "Редактирование записи", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        OpenTemplateEditorDialog();
    }

    private void DuplicateTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.DuplicateSelectedTemplateSection();
            OpenTemplateEditorDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Создание копии", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void DeleteTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var section = TemplateGrid.SelectedItem as IbaseSection;
            if (section is null)
            {
                throw new InvalidOperationException("Выберите запись для удаления.");
            }

            var confirm = MessageBox.Show(
                $"Удалить запись '{section.Name}' из эталонного файла?",
                "Подтверждение",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            var backupPath = _viewModel.DeleteTemplateSection(section);
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            _viewModel.SetStatus("Запись эталонного файла удалена.");
            MessageBox.Show(
                $"Запись удалена и файл сохранен.{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}",
                "Готово",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка удаления записи", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenTemplateBackupsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var window = new BackupManagerWindow(
                AppPaths.DefaultListPath,
                "Резервные копии эталонного списка баз.")
            {
                Owner = this
            };
            window.ShowDialog();

            if (window.HasRestoredBackup)
            {
                ReloadAfterBackupRestore("Эталонный список восстановлен из резервной копии.");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Резервные копии эталона", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ReloadAfterBackupRestore(string status)
    {
        _viewModel.LoadAll();
        InitializeCollectionViews();
        SetAddSourceMode(_addSourceMode);
        RefreshAllViews();
        _viewModel.SetStatus(status);
    }

    private void SortTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var backupPath = _viewModel.SortTemplateSections();
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            _viewModel.SetStatus("Эталонный файл отсортирован и сохранен.");
            MessageBox.Show(
                $"Эталонный файл ibases.v8i отсортирован по имени базы и сохранен.{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}",
                "Готово",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CheckTemplateFileButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var result = _viewModel.ValidateTemplateFile();
            var reportWindow = new TextReportWindow(
                "Проверка эталонного файла",
                BuildTemplateValidationMessage(result))
            {
                Owner = this
            };

            reportWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка проверки файла", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

}
