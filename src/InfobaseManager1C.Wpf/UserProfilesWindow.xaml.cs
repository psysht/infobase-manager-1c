using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using InfobaseManager1C.Wpf.ViewModels;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class UserProfilesWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private ICollectionView? _sectionsView;

    public UserProfilesWindow(MainWindowViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = _viewModel;
        _viewModel.ReloadUserProfiles();
        InitializeView();
        RefreshView();
    }

    private void InitializeView()
    {
        _sectionsView = CollectionViewSource.GetDefaultView(_viewModel.UserProfileSections);
        if (_sectionsView is not null)
        {
            _sectionsView.Filter = FilterSection;
        }
    }

    private void RefreshView()
    {
        _sectionsView?.Refresh();
        UpdateCount();
        UpdateSummary();
    }

    private bool FilterSection(object item)
    {
        if (item is not IbaseSection section)
        {
            return false;
        }

        var query = SearchTextBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return Contains(section.Name, query) ||
               Contains(section.ConnectTypeLabel, query) ||
               Contains(section.Ref, query) ||
               Contains(section.ConnectValue, query);
    }

    private static bool Contains(string? value, string query)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               value.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateCount()
    {
        CountTextBlock.Text = $"Показано: {_sectionsView?.Cast<object>().Count() ?? 0}";
    }

    private void UpdateSummary()
    {
        var profile = _viewModel.SelectedUserProfile;
        if (profile is null)
        {
            SummaryTextBlock.Text = "Пользователь Windows не выбран. Выберите пользователя, чтобы просмотреть его список баз.";
            return;
        }

        if (!profile.HasIbasesFile)
        {
            SummaryTextBlock.Text = $"У пользователя Windows '{profile.Name}' не найден файл ibases.v8i. Создайте файл через 1С или выберите другого пользователя.";
            return;
        }

        var selected = BasesGrid.SelectedItems.Cast<IbaseSection>().ToList();
        if (selected.Count == 0)
        {
            SummaryTextBlock.Text = $"Пользователь Windows: {profile.Name}. Показано баз: {_sectionsView?.Cast<object>().Count() ?? 0}. Можно создать запись, добавить базы из эталона или выбрать базу для изменения.";
            return;
        }

        if (selected.Count == 1)
        {
            SummaryTextBlock.Text = $"Пользователь Windows: {profile.Name}. Выбрана база: {selected[0].Name}.";
            return;
        }

        var previewNames = string.Join(", ", selected.Take(3).Select(item => item.Name));
        var suffix = selected.Count > 3 ? $" и еще {selected.Count - 3}" : string.Empty;
        SummaryTextBlock.Text = $"Пользователь Windows: {profile.Name}. Выбрано баз: {selected.Count}. {previewNames}{suffix}. Удаление применяется ко всем выбранным строкам.";
    }

    private void ProfilesComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        InitializeView();
        RefreshView();
    }

    private void SearchTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        RefreshView();
    }

    private void BasesGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateSummary();
    }

    private void BasesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (BasesGrid.SelectedItem is IbaseSection)
        {
            OpenEditor(BasesGrid.SelectedItem as IbaseSection);
        }
    }

    private void BasesGrid_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (BasesGrid.SelectedItem is IbaseSection section)
            {
                OpenEditor(section);
            }
        }

        if (e.Key == Key.Delete)
        {
            e.Handled = true;
            DeleteSelectedButton_Click(sender, new RoutedEventArgs());
        }
    }

    private void ReloadProfilesButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.ReloadUserProfiles();
            InitializeView();
            RefreshView();
            _viewModel.SetStatus("Список пользователей Windows обновлён.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Пользователи Windows", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenIbasesButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.OpenSelectedUserProfileFile();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Файл пользователя", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void NewButton_Click(object sender, RoutedEventArgs e)
    {
        OpenEditor(null);
    }

    private void EditButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selected = BasesGrid.SelectedItem as IbaseSection;
            if (selected is null)
            {
                throw new InvalidOperationException("Выберите одну активную запись для редактирования.");
            }

            OpenEditor(selected);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Редактирование базы пользователя", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AddFromTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new TemplatePickerWindow(_viewModel)
            {
                Owner = this
            };

            if (picker.ShowDialog() != true)
            {
                return;
            }

            var result = _viewModel.AddTemplateSectionsToSelectedUserProfile(picker.SelectedSections);
            InitializeView();
            RefreshView();

            MessageBox.Show(
                this,
                $"Готово.{Environment.NewLine}{Environment.NewLine}Добавлено: {result.Added}{Environment.NewLine}Обновлено: {result.Updated}{Environment.NewLine}Без изменений: {result.Unchanged}{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{result.BackupPath}",
                "Добавление из эталона",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Добавление из эталона", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenEditor(IbaseSection? sourceSection)
    {
        try
        {
            var editorModel = new UserProfileSectionEditorModel(new IbasesParserService(), sourceSection);
            var editor = new UserProfileSectionEditorWindow(editorModel)
            {
                Owner = this
            };

            if (editor.ShowDialog() != true || editor.ResultSection is null)
            {
                return;
            }

            var backupPath = _viewModel.SaveUserProfileSection(sourceSection, editor.ResultSection);
            InitializeView();
            RefreshView();
            MessageBox.Show(
                this,
                $"Запись сохранена.{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}",
                "Базы пользователя Windows",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Базы пользователя Windows", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteSelectedButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selected = BasesGrid.SelectedItems.Cast<IbaseSection>().ToList();
            if (selected.Count == 0)
            {
                throw new InvalidOperationException("Выберите хотя бы одну базу для удаления.");
            }

            var profileName = _viewModel.SelectedUserProfile?.Name ?? "выбранного пользователя";
            var confirm = MessageBox.Show(
                $"Удалить выбранные базы у пользователя Windows '{profileName}'?{Environment.NewLine}{Environment.NewLine}Перед сохранением будет создана резервная копия файла ibases.v8i.",
                "Подтверждение удаления",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            var backupPath = _viewModel.DeleteBasesFromSelectedUserProfile(selected);
            InitializeView();
            RefreshView();
            MessageBox.Show(
                $"Выбранные базы удалены.{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}",
                "Готово",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Удаление баз пользователя", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
