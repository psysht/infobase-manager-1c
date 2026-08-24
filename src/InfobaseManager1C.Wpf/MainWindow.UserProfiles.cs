using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private void UserProfileBasesSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _userProfileBasesView?.Refresh();
        UpdateVisibleCounts();
        UpdateUserProfileBasesSummary();
    }

    private void UsersComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _viewModel.SelectedUserProfile = UsersComboBox.SelectedItem as WindowsProfileItem;
        _userProfileBasesView = CollectionViewSource.GetDefaultView(_viewModel.UserProfileSections);
        if (_userProfileBasesView is not null)
        {
            _userProfileBasesView.Filter = FilterUserProfileBases;
        }

        UserProfileBasesGrid.UnselectAll();
        if (_addSourceMode == AddSourceMode.ActiveProfile)
        {
            SetAddSourceMode(_addSourceMode);
        }

        RefreshAllViews();
    }

    private void ReloadUsersButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.ReloadUserProfiles();
            InitializeCollectionViews();
            RefreshAllViews();
            _viewModel.SetStatus("Список пользователей Windows обновлён.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Пользователи Windows", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AddTemplateToSelectedUserButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_viewModel.SelectedUserProfile is null)
            {
                throw new InvalidOperationException("Выберите пользователя Windows.");
            }

            var picker = new TemplatePickerWindow(_viewModel)
            {
                Owner = this
            };

            if (picker.ShowDialog() != true)
            {
                return;
            }

            var confirmation = new OperationConfirmationWindow(
                "Добавление из эталона",
                $"Добавить или обновить выбранные базы у пользователя Windows '{_viewModel.SelectedUserProfile.Name}'?{Environment.NewLine}{Environment.NewLine}Выбрано баз: {picker.SelectedSections.Count}.",
                "Применить")
            {
                Owner = this
            };

            if (confirmation.ShowDialog() != true)
            {
                return;
            }

            var result = _viewModel.AddTemplateSectionsToSelectedUserProfile(
                picker.SelectedSections,
                confirmation.CreateBackup);
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();

            var backupMessage = confirmation.CreateBackup
                ? $"{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{result.BackupPath}"
                : $"{Environment.NewLine}{Environment.NewLine}Резервная копия не создавалась.";

            MessageBox.Show(
                this,
                $"Добавлено: {result.Added}{Environment.NewLine}" +
                $"Обновлено: {result.Updated}{Environment.NewLine}" +
                $"Без изменений: {result.Unchanged}" +
                backupMessage,
                "Добавление из эталона",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Добавление из эталона", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void UserProfileBasesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateVisibleCounts();
        UpdateUserProfileBasesSummary();
    }

    private void SelectAllUserBasesButton_Click(object sender, RoutedEventArgs e)
    {
        UserProfileBasesGrid.SelectAll();
    }

    private void ClearUserBasesSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        UserProfileBasesGrid.UnselectAll();
    }

    private void UserProfileBasesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (UserProfileBasesGrid.SelectedItem is IbaseSection)
        {
            OpenUserProfileEditButton_Click(sender, new RoutedEventArgs());
        }
    }

    private void OpenSelectedUserProfileFileButton_Click(object sender, RoutedEventArgs e)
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

    private void OpenUserBackupsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = _viewModel.SelectedUserProfile
                ?? throw new InvalidOperationException("Выберите пользователя Windows.");

            var window = new BackupManagerWindow(
                profile.IbasesPath,
                $"Резервные копии списка баз пользователя Windows '{profile.Name}'.")
            {
                Owner = this
            };
            window.ShowDialog();

            if (window.HasRestoredBackup)
            {
                ReloadAfterBackupRestore("Список баз пользователя восстановлен из резервной копии.");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Резервные копии пользователя", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CreateUserIbasesButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var userName = _viewModel.SelectedUserProfile?.Name ?? "выбранного пользователя";
            var confirm = MessageBox.Show(
                $"Создать пустой файл ibases.v8i для пользователя Windows '{userName}'?",
                "Создание ibases.v8i",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            var createdPath = _viewModel.CreateSelectedUserIbasesFile();
            InitializeCollectionViews();
            RefreshAllViews();
            MessageBox.Show(
                $"Файл создан:{Environment.NewLine}{createdPath}",
                "Создание ibases.v8i",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Создание ibases.v8i", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenUserProfileNewButton_Click(object sender, RoutedEventArgs e)
    {
        OpenUserProfileEditor(null);
    }

    private void OpenUserProfileEditButton_Click(object sender, RoutedEventArgs e)
    {
        if (UserProfileBasesGrid.SelectedItem is not IbaseSection section)
        {
            MessageBox.Show(
                "Выберите базу пользователя для редактирования.",
                "Базы пользователя Windows",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        OpenUserProfileEditor(section);
    }

    private void AddUserBaseToTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (UserProfileBasesGrid.SelectedItems.Count != 1 ||
                UserProfileBasesGrid.SelectedItem is not IbaseSection selectedSection)
            {
                throw new InvalidOperationException("Выберите одну базу пользователя для добавления в эталон.");
            }

            var preview = _viewModel.PreviewAddUserBaseToTemplate(selectedSection);
            if (preview.Disposition == InfobaseTemplateImportDisposition.AlreadyExists)
            {
                MessageBox.Show(
                    this,
                    $"База '{preview.Candidate.Name}' уже есть в эталоне и полностью совпадает с выбранной записью.",
                    "Добавление в эталон",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (preview.Disposition == InfobaseTemplateImportDisposition.Conflict)
            {
                var conflictDescription = preview.ConflictKind == InfobaseTemplateImportConflictKind.Name
                    ? "совпадает имя, но отличаются параметры"
                    : "совпадает Ref или подключение";
                MessageBox.Show(
                    this,
                    $"База не будет добавлена автоматически: {conflictDescription}.{Environment.NewLine}{Environment.NewLine}" +
                    $"Выбрано у пользователя: {preview.Candidate.Name}{Environment.NewLine}" +
                    $"Найдено в эталоне: {preview.Existing?.Name}{Environment.NewLine}{Environment.NewLine}" +
                    "Проверьте записи и при необходимости измените эталон вручную.",
                    "Конфликт с эталоном",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            var profileName = _viewModel.SelectedUserProfile?.Name ?? "выбранный пользователь";
            var confirmation = new OperationConfirmationWindow(
                "Предпросмотр добавления в эталон",
                $"Добавить выбранную базу пользователя в эталонный список?{Environment.NewLine}{Environment.NewLine}" +
                $"Пользователь Windows: {profileName}{Environment.NewLine}" +
                $"База: {preview.Candidate.Name}{Environment.NewLine}" +
                $"Тип: {preview.Candidate.ConnectTypeLabel}{Environment.NewLine}" +
                $"Подключение: {BuildConnectionPreview(preview.Candidate)}{Environment.NewLine}{Environment.NewLine}" +
                "Совпадений и конфликтов в эталоне не найдено.",
                "Добавить")
            {
                Owner = this
            };

            if (confirmation.ShowDialog() != true)
            {
                return;
            }

            var backupPath = _viewModel.AddUserBaseToTemplate(preview, confirmation.CreateBackup);
            _auditLogService.TryAppend(new OperationAuditEntry(
                DateTimeOffset.Now,
                "Добавление базы пользователя в эталон",
                [profileName],
                SelectedOperations: 1,
                SuccessfulOperations: 1,
                Errors: 0,
                confirmation.CreateBackup));
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            var backupMessage = confirmation.CreateBackup
                ? $"{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}"
                : $"{Environment.NewLine}{Environment.NewLine}Резервная копия не создавалась.";
            MessageBox.Show(
                this,
                $"База '{preview.Candidate.Name}' добавлена в эталон.{backupMessage}",
                "Добавление в эталон",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Добавление в эталон", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string BuildConnectionPreview(IbaseSection section) => section.ConnectType switch
    {
        IbaseConnectType.Server => $"сервер {section.Server}, Ref {section.Ref}",
        _ => section.ConnectValue
    };

    private void DeleteUserProfileBaseButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selected = UserProfileBasesGrid.SelectedItems.Cast<IbaseSection>().ToList();
            if (selected.Count == 0)
            {
                throw new InvalidOperationException("Выберите хотя бы одну базу пользователя для удаления.");
            }

            var profileName = _viewModel.SelectedUserProfile?.Name ?? "выбранного пользователя";
            var confirmation = new OperationConfirmationWindow(
                "Подтверждение удаления",
                $"Удалить выбранные базы у пользователя Windows '{profileName}'?{Environment.NewLine}{Environment.NewLine}Будет удалено баз: {selected.Count}.",
                "Удалить")
            {
                Owner = this
            };

            if (confirmation.ShowDialog() != true)
            {
                return;
            }

            var backupPath = _viewModel.DeleteBasesFromSelectedUserProfile(selected, confirmation.CreateBackup);
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            var backupMessage = confirmation.CreateBackup
                ? $"{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}"
                : $"{Environment.NewLine}{Environment.NewLine}Резервная копия не создавалась.";
            MessageBox.Show(
                $"Выбранные базы удалены.{backupMessage}",
                "Готово",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Удаление баз пользователя", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

}
