using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using InfobaseManager1C.Wpf.ViewModels;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow : Window
{
    private const int CurrentColumnLayoutVersion = 1;

    private enum AddSourceMode
    {
        Template,
        ActiveProfile,
        Manual
    }

    private readonly MainWindowViewModel _viewModel;
    private readonly IbaseMutationService _previewMutationService;
    private readonly ConfigService _configService;
    private ICollectionView? _addView;
    private ICollectionView? _templateView;
    private ICollectionView? _profilesView;
    private ICollectionView? _userProfileBasesView;
    private readonly ObservableCollection<IbaseSection> _manualSourceSections = [];
    private AddSourceMode _addSourceMode = AddSourceMode.Template;

    public MainWindow()
    {
        var profileService = new ProfileService();
        var parserService = new IbasesParserService();
        _configService = new ConfigService();
        _previewMutationService = new IbaseMutationService(profileService, parserService);
        _viewModel = new MainWindowViewModel(
            parserService,
            new IbaseMutationService(profileService, parserService),
            _configService,
            new ShellService(),
            profileService);

        InitializeComponent();
        DataContext = _viewModel;
        ApplyWindowSettings();
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;

        try
        {
            _viewModel.LoadAll();
            InitializeCollectionViews();
            SetAddSourceMode(AddSourceMode.Template);
            RefreshAllViews();
            _viewModel.SetStatus("Список баз обновлен.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка загрузки списка баз", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MainWindow_Loaded(object? sender, RoutedEventArgs e)
    {
        var config = _configService.Load();
        ApplySavedColumnWidths(ProfilesGrid, config.ProfilesGridColumnWidths);
        var needsColumnAutoFit = config.ColumnLayoutVersion < CurrentColumnLayoutVersion;
        if (!needsColumnAutoFit)
        {
            ApplySavedColumnWidths(AddGrid, config.SourceGridColumnWidths);
            ApplySavedColumnWidths(UserProfileBasesGrid, config.UserBasesGridColumnWidths);
            ApplySavedColumnWidths(TemplateGrid, config.TemplateGridColumnWidths);
        }
        RestoreManualSourceSections(config);

        var savedUser = _viewModel.UserProfiles.FirstOrDefault(user =>
            string.Equals(user.ProfilePath, config.LastSelectedUserProfilePath, StringComparison.OrdinalIgnoreCase));
        if (savedUser is not null)
        {
            _viewModel.SelectedUserProfile = savedUser;
            UsersComboBox.SelectedItem = savedUser;
        }

        if (MainTabControl.Items.Count > 0)
        {
            MainTabControl.SelectedIndex = Math.Clamp(
                config.SelectedMainTabIndex,
                0,
                MainTabControl.Items.Count - 1);
        }

        RefreshAllViews();

        if (needsColumnAutoFit)
        {
            AutoFitDataColumns(AddGrid);
            AutoFitDataColumns(UserProfileBasesGrid);
            AutoFitDataColumns(TemplateGrid);
            config.ColumnLayoutVersion = CurrentColumnLayoutVersion;
            config.SourceGridColumnWidths = ReadColumnWidths(AddGrid);
            config.UserBasesGridColumnWidths = ReadColumnWidths(UserProfileBasesGrid);
            config.TemplateGridColumnWidths = ReadColumnWidths(TemplateGrid);
            _configService.Save(config);
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        SaveWindowSettings();
    }

    private void ReloadButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.LoadAll();
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            _viewModel.SetStatus("Список баз обновлен.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void HelpButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var helpWindow = new HelpWindow
            {
                Owner = this
            };
            helpWindow.ShowDialog();
            _viewModel.SetStatus("Справка просмотрена.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Открытие справки", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenUserProfilesWindowButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var window = new UserProfilesWindow(_viewModel)
            {
                Owner = this
            };

            window.ShowDialog();
            _viewModel.LoadAll();
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Базы пользователей Windows", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenTemplateListInNotepad_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.OpenTemplateListInNotepad();
            _viewModel.SetStatus("Эталонный файл открыт.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Открытие файла", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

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
                "Выберите запись ручного источника для редактирования.",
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
                    "Выберите запись ручного источника для создания копии.",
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
                $"Очистить весь ручной источник?{Environment.NewLine}{Environment.NewLine}Записей: {_manualSourceSections.Count}",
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

    private void ProfilesSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _profilesView?.Refresh();
        UpdateVisibleCounts();
        UpdateProfilesSummary();
    }

    private void ProfilesOnlyWithFileCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        _profilesView?.Refresh();
        UpdateVisibleCounts();
        UpdateProfilesSummary();
    }

    private void ProfilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selectedProfiles = ProfilesGrid.SelectedItems.Cast<WindowsProfileItem>().ToList();
        _viewModel.SelectedUserProfile = ProfilesGrid.SelectedItem as WindowsProfileItem ?? selectedProfiles.FirstOrDefault();

        if (_addSourceMode == AddSourceMode.ActiveProfile)
        {
            SetAddSourceMode(AddSourceMode.ActiveProfile);
        }

        _userProfileBasesView?.Refresh();
        UpdateProfilesSummary();
        UpdateUserProfileBasesSummary();
        UpdateOperationSummary();
    }

    private void UserProfileBasesSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _userProfileBasesView?.Refresh();
        UpdateVisibleCounts();
        UpdateUserProfileBasesSummary();
        UpdateOperationSummary();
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
        UpdateUserProfileBasesSummary();
        UpdateOperationSummary();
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

    private void CopyUserProfileBaseToManualSourceButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selected = UserProfileBasesGrid.SelectedItems.Cast<IbaseSection>().ToList();
            if (selected.Count == 0)
            {
                throw new InvalidOperationException("Выберите хотя бы одну базу выбранного профиля для переноса в ручной источник.");
            }

            var added = 0;
            var skipped = 0;

            foreach (var section in selected)
            {
                var clone = CloneSection(section);
                if (ContainsManualDuplicate(clone))
                {
                    skipped++;
                    continue;
                }

                _manualSourceSections.Add(clone);
                added++;
            }

            ManualSourceRadioButton.IsChecked = true;
            SetAddSourceMode(AddSourceMode.Manual);

            _viewModel.SetStatus($"В ручной источник добавлено баз: {added}. Пропущено дублей: {skipped}.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ручной источник", MessageBoxButton.OK, MessageBoxImage.Error);
        }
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

    private void TemplateSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _templateView?.Refresh();
        UpdateVisibleCounts();
        UpdateTemplateActionSummary();
    }

    private void TemplateFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!AreTemplateFilterControlsReady())
        {
            return;
        }

        if (TemplateFilterServerCheckBox.IsChecked != true &&
            TemplateFilterFileCheckBox.IsChecked != true &&
            TemplateFilterWebCheckBox.IsChecked != true &&
            TemplateFilterOtherCheckBox.IsChecked != true)
        {
            if (sender is System.Windows.Controls.CheckBox changedCheckBox)
            {
                changedCheckBox.IsChecked = true;
            }
        }

        _templateView?.Refresh();
        UpdateVisibleCounts();
        UpdateTemplateActionSummary();
    }

    private void AddFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!AreAddFilterControlsReady())
        {
            return;
        }

        EnsureAtLeastOneTypeFilterSelected(
            sender,
            AddFilterServerCheckBox,
            AddFilterFileCheckBox,
            AddFilterWebCheckBox,
            AddFilterOtherCheckBox);
        _addView?.Refresh();
        UpdateVisibleCounts();
        UpdateAddSelectionSummary();
    }

    private void UserFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!AreUserFilterControlsReady())
        {
            return;
        }

        EnsureAtLeastOneTypeFilterSelected(
            sender,
            UserFilterServerCheckBox,
            UserFilterFileCheckBox,
            UserFilterWebCheckBox,
            UserFilterOtherCheckBox);
        _userProfileBasesView?.Refresh();
        UpdateVisibleCounts();
        UpdateUserProfileBasesSummary();
    }

    private static void EnsureAtLeastOneTypeFilterSelected(
        object sender,
        params System.Windows.Controls.CheckBox[] checkBoxes)
    {
        if (checkBoxes.All(checkBox => checkBox.IsChecked != true) &&
            sender is System.Windows.Controls.CheckBox changedCheckBox)
        {
            changedCheckBox.IsChecked = true;
        }
    }

    private void InitializeCollectionViews()
    {
        _templateView = CollectionViewSource.GetDefaultView(_viewModel.TemplateSections);
        _profilesView = CollectionViewSource.GetDefaultView(_viewModel.UserProfiles);
        _userProfileBasesView = CollectionViewSource.GetDefaultView(_viewModel.UserProfileSections);

        if (_templateView is not null)
        {
            _templateView.Filter = FilterTemplateBase;
        }

        if (_profilesView is not null)
        {
            _profilesView.Filter = FilterProfiles;
        }

        if (_userProfileBasesView is not null)
        {
            _userProfileBasesView.Filter = FilterUserProfileBases;
        }
    }

    private void RefreshAllViews()
    {
        _addView?.Refresh();
        _templateView?.Refresh();
        _profilesView?.Refresh();
        _userProfileBasesView?.Refresh();
        UpdateVisibleCounts();
        UpdateAddSelectionSummary();
        UpdateTemplateActionSummary();
        UpdateProfilesSummary();
        UpdateUserProfileBasesSummary();
        UpdateOperationSummary();
    }

    private bool OpenTemplateEditorDialog()
    {
        var window = new TemplateEditorWindow(_viewModel)
        {
            Owner = this
        };

        var result = window.ShowDialog();
        if (result == true)
        {
            _viewModel.LoadAll();
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            return true;
        }

        return false;
    }

    private void SetAddSourceMode(AddSourceMode sourceMode)
    {
        _addSourceMode = sourceMode;

        if (AddGrid is null)
        {
            return;
        }

        IEnumerable<IbaseSection> sourceCollection = sourceMode switch
        {
            AddSourceMode.ActiveProfile => _viewModel.UserProfileSections,
            AddSourceMode.Manual => _manualSourceSections,
            _ => _viewModel.AddableBases
        };

        AddGrid.ItemsSource = sourceCollection;
        _addView = CollectionViewSource.GetDefaultView(sourceCollection);
        if (_addView is not null)
        {
            _addView.Filter = FilterAddBase;
        }

        if (SourceModeTextBlock is not null)
        {
            SourceModeTextBlock.Text = sourceMode switch
            {
                AddSourceMode.ActiveProfile => "Источник: базы выбранного пользователя Windows",
                AddSourceMode.Manual => "Источник: ручной список",
                _ => "Источник: эталонный список"
            };
        }

        if (AddSourceDescriptionTextBlock is not null)
        {
            AddSourceDescriptionTextBlock.Text = sourceMode switch
            {
                AddSourceMode.ActiveProfile => "Базы выбранного пользователя Windows. Отмечайте строки флажками; также доступны Ctrl и Shift.",
                AddSourceMode.Manual => "Ручной список. Отмечайте строки флажками; Insert создает запись, Delete удаляет выбранные.",
                _ => "Базы из эталона. Отмечайте строки флажками; также доступны Ctrl и Shift."
            };
        }

        var manualVisibility = sourceMode == AddSourceMode.Manual ? Visibility.Visible : Visibility.Collapsed;
        if (ManualNewSourceButton is not null)
        {
            ManualNewSourceButton.Visibility = manualVisibility;
        }

        if (ManualEditSourceButton is not null)
        {
            ManualEditSourceButton.Visibility = manualVisibility;
        }

        if (ManualDeleteSourceButton is not null)
        {
            ManualDeleteSourceButton.Visibility = manualVisibility;
        }

        if (ManualClearSourceButton is not null)
        {
            ManualClearSourceButton.Visibility = manualVisibility;
        }

        if (ManualDuplicateSourceButton is not null)
        {
            ManualDuplicateSourceButton.Visibility = manualVisibility;
        }

        AddGrid.UnselectAll();
        _addView?.Refresh();
        UpdateVisibleCounts();
        UpdateAddSelectionSummary();
        UpdateOperationSummary();
    }

    private void UpdateVisibleCounts()
    {
        if (AddCountTextBlock is not null)
        {
            AddCountTextBlock.Text = $"Показано: {_addView?.Cast<object>().Count() ?? 0}";
        }

        if (TemplateCountTextBlock is not null)
        {
            TemplateCountTextBlock.Text = $"Показано: {_templateView?.Cast<object>().Count() ?? 0}";
        }

        if (ProfilesCountTextBlock is not null)
        {
            ProfilesCountTextBlock.Text = $"Показано: {_profilesView?.Cast<object>().Count() ?? 0}";
        }

        if (UserProfileBasesCountTextBlock is not null)
        {
            UserProfileBasesCountTextBlock.Text = $"Показано: {_userProfileBasesView?.Cast<object>().Count() ?? 0}";
        }
    }

    private bool FilterAddBase(object item)
    {
        return item is IbaseSection section &&
               (!AreAddFilterControlsReady() || IsTypeAllowed(
                   section,
                   AddFilterServerCheckBox,
                   AddFilterFileCheckBox,
                   AddFilterWebCheckBox,
                   AddFilterOtherCheckBox)) &&
               MatchesSearch(
                   AddSearchTextBox.Text,
                   section.Name,
                   section.Ref,
                   section.ConnectValue,
                   section.ConnectTypeLabel,
                   section.CurrentProfileStatusLabel);
    }

    private bool FilterTemplateBase(object item)
    {
        if (item is not IbaseSection section)
        {
            return false;
        }

        if (!AreTemplateFilterControlsReady())
        {
            return true;
        }

        var typeAllowed =
            (section.ConnectType == IbaseConnectType.Server && TemplateFilterServerCheckBox.IsChecked == true) ||
            (section.ConnectType == IbaseConnectType.File && TemplateFilterFileCheckBox.IsChecked == true) ||
            (section.ConnectType == IbaseConnectType.Web && TemplateFilterWebCheckBox.IsChecked == true) ||
            (section.ConnectType == IbaseConnectType.Other && TemplateFilterOtherCheckBox.IsChecked == true);

        return typeAllowed &&
               MatchesSearch(TemplateSearchTextBox.Text, section.Name, section.ConnectValue, section.ConnectTypeLabel, section.Ref);
    }

    private bool FilterProfiles(object item)
    {
        if (item is not WindowsProfileItem profile)
        {
            return false;
        }

        if (ProfilesOnlyWithFileCheckBox.IsChecked == true && !profile.HasIbasesFile)
        {
            return false;
        }

        return MatchesSearch(ProfilesSearchTextBox.Text, profile.Name, profile.IbasesPath, profile.FileStatusLabel);
    }

    private bool FilterUserProfileBases(object item)
    {
        return item is IbaseSection section &&
               (!AreUserFilterControlsReady() || IsTypeAllowed(
                   section,
                   UserFilterServerCheckBox,
                   UserFilterFileCheckBox,
                   UserFilterWebCheckBox,
                   UserFilterOtherCheckBox)) &&
               MatchesSearch(UserProfileBasesSearchTextBox.Text, section.Name, section.ConnectTypeLabel, section.Ref, section.ConnectValue);
    }

    private static bool IsTypeAllowed(
        IbaseSection section,
        System.Windows.Controls.CheckBox server,
        System.Windows.Controls.CheckBox file,
        System.Windows.Controls.CheckBox web,
        System.Windows.Controls.CheckBox other)
    {
        return (section.ConnectType == IbaseConnectType.Server && server.IsChecked == true) ||
               (section.ConnectType == IbaseConnectType.File && file.IsChecked == true) ||
               (section.ConnectType == IbaseConnectType.Web && web.IsChecked == true) ||
               (section.ConnectType == IbaseConnectType.Other && other.IsChecked == true);
    }

    private static bool MatchesSearch(string? searchText, params string?[] values)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return true;
        }

        var query = searchText.Trim();
        return values.Any(value => !string.IsNullOrWhiteSpace(value) &&
                                   value.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private bool AreTemplateFilterControlsReady()
    {
        return TemplateFilterServerCheckBox is not null &&
               TemplateFilterFileCheckBox is not null &&
               TemplateFilterWebCheckBox is not null &&
               TemplateFilterOtherCheckBox is not null &&
               TemplateSearchTextBox is not null;
    }

    private bool AreAddFilterControlsReady()
    {
        return AddFilterServerCheckBox is not null &&
               AddFilterFileCheckBox is not null &&
               AddFilterWebCheckBox is not null &&
               AddFilterOtherCheckBox is not null;
    }

    private bool AreUserFilterControlsReady()
    {
        return UserFilterServerCheckBox is not null &&
               UserFilterFileCheckBox is not null &&
               UserFilterWebCheckBox is not null &&
               UserFilterOtherCheckBox is not null;
    }

    private void UpdateAddSelectionSummary()
    {
        if (AddSelectionTextBlock is null || AddGrid is null)
        {
            return;
        }

        var selected = AddGrid.SelectedItems.Cast<IbaseSection>().ToList();
        if (DeleteBasesFromProfilesButton is not null)
        {
            DeleteBasesFromProfilesButton.IsEnabled = selected.Count > 0;
        }

        if (ManualDeleteSourceButton is not null)
        {
            ManualDeleteSourceButton.IsEnabled = selected.Count > 0;
        }

        if (ManualEditSourceButton is not null)
        {
            ManualEditSourceButton.IsEnabled = selected.Count == 1;
        }

        if (ManualDuplicateSourceButton is not null)
        {
            ManualDuplicateSourceButton.IsEnabled = selected.Count == 1;
        }

        var sourceLabel = _addSourceMode switch
        {
            AddSourceMode.ActiveProfile => "баз выбранного профиля Windows",
            AddSourceMode.Manual => "ручного списка",
            _ => "эталонного списка"
        };

        if (selected.Count == 0)
        {
            AddSelectionTextBlock.Text =
                $"Базы не выбраны. Выделите одну или несколько баз из {sourceLabel}, затем перейдите к выбору пользователей Windows.";
            return;
        }

        var previewNames = string.Join(", ", selected.Take(3).Select(item => item.Name));
        var suffix = selected.Count > 3 ? $" и еще {selected.Count - 3}" : string.Empty;
        AddSelectionTextBlock.Text =
            $"Выбрано баз: {selected.Count}. {previewNames}{suffix}. Следующий шаг — выбрать пользователей Windows и проверить изменения.";
    }

    private void UpdateProfilesSummary()
    {
        if (ProfilesSummaryTextBlock is null || ProfilesGrid is null)
        {
            return;
        }

        var selectedProfiles = ProfilesGrid.SelectedItems.Cast<WindowsProfileItem>().ToList();
        if (selectedProfiles.Count == 0)
        {
            ProfilesSummaryTextBlock.Text =
                "Состояние: профили не выбраны. Действие: выберите один или несколько профилей Windows.";
            return;
        }

        if (selectedProfiles.Count == 1)
        {
            var profile = selectedProfiles[0];
            ProfilesSummaryTextBlock.Text =
                $"Состояние: выбран профиль Windows '{profile.Name}'. Действие: ниже можно просматривать и менять его текущие базы.";
            return;
        }

        var names = string.Join(", ", selectedProfiles.Take(3).Select(item => item.Name));
        var suffix = selectedProfiles.Count > 3 ? $" и еще {selectedProfiles.Count - 3}" : string.Empty;
        ProfilesSummaryTextBlock.Text =
            $"Состояние: выбрано профилей Windows: {selectedProfiles.Count}. Список: {names}{suffix}. Действие: массовые операции применяются к этому набору профилей.";
    }

    private void UpdateUserProfileBasesSummary()
    {
        if (UserProfileBasesSummaryTextBlock is null || UserProfileBasesGrid is null)
        {
            return;
        }

        var hasSelectedFile = _viewModel.SelectedUserProfile?.HasIbasesFile == true;
        if (CreateUserIbasesButton is not null)
        {
            CreateUserIbasesButton.Visibility = _viewModel.SelectedUserProfile is not null && !hasSelectedFile
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        if (OpenUserIbasesButton is not null)
        {
            OpenUserIbasesButton.IsEnabled = hasSelectedFile;
        }

        if (UserBackupsButton is not null)
        {
            UserBackupsButton.IsEnabled = _viewModel.SelectedUserProfile is not null;
        }

        if (NewUserBaseButton is not null)
        {
            NewUserBaseButton.IsEnabled = hasSelectedFile;
        }

        if (AddTemplateToUserButton is not null)
        {
            AddTemplateToUserButton.IsEnabled = hasSelectedFile;
        }

        if (EditUserBaseButton is not null)
        {
            EditUserBaseButton.IsEnabled = hasSelectedFile && UserProfileBasesGrid.SelectedItems.Count == 1;
        }

        if (DeleteUserBaseButton is not null)
        {
            DeleteUserBaseButton.IsEnabled = hasSelectedFile && UserProfileBasesGrid.SelectedItems.Count > 0;
        }

        if (_viewModel.SelectedUserProfile is null)
        {
            UserProfileBasesSummaryTextBlock.Text =
                "Пользователь Windows не выбран. Выберите пользователя в поле сверху.";
            return;
        }

        if (!_viewModel.SelectedUserProfile.HasIbasesFile)
        {
            UserProfileBasesSummaryTextBlock.Text =
                $"У пользователя Windows '{_viewModel.SelectedUserProfile.Name}' нет файла ibases.v8i. Файл можно создать при массовом добавлении баз.";
            return;
        }

        var selected = UserProfileBasesGrid.SelectedItems.Cast<IbaseSection>().ToList();
        if (selected.Count == 0)
        {
            UserProfileBasesSummaryTextBlock.Text =
                $"Пользователь Windows: {_viewModel.SelectedUserProfile.Name}. Выберите базу для редактирования или удаления.";
            return;
        }

        if (selected.Count == 1)
        {
            UserProfileBasesSummaryTextBlock.Text =
                $"Пользователь Windows: {_viewModel.SelectedUserProfile.Name}. Выбрана база: {selected[0].Name}.";
            return;
        }

        var names = string.Join(", ", selected.Take(3).Select(item => item.Name));
        var suffix = selected.Count > 3 ? $" и еще {selected.Count - 3}" : string.Empty;
        UserProfileBasesSummaryTextBlock.Text =
            $"Пользователь Windows: {_viewModel.SelectedUserProfile.Name}. Выбрано баз: {selected.Count}. {names}{suffix}.";
    }

    private void UpdateOperationSummary()
    {
        if (GlobalInfoTextBlock is null || AddGrid is null || ProfilesGrid is null || UserProfileBasesGrid is null)
        {
            return;
        }

        var sourceName = _addSourceMode switch
        {
            AddSourceMode.ActiveProfile => "выбранный профиль Windows",
            AddSourceMode.Manual => "ручной список",
            _ => "эталонный список"
        };

        GlobalInfoTextBlock.Text =
            $"Источник: {sourceName}. Выбрано баз: {AddGrid.SelectedItems.Count}. Профилей Windows выбрано: {ProfilesGrid.SelectedItems.Count}. Баз выбранного профиля отмечено: {UserProfileBasesGrid.SelectedItems.Count}.";
    }

    private void UpdateTemplateActionSummary()
    {
        if (TemplateActionSummaryTextBlock is null || TemplateGrid is null)
        {
            return;
        }

        var selectedItems = TemplateGrid.SelectedItems.Cast<IbaseSection>().ToList();
        if (DeleteTemplateButton is not null)
        {
            DeleteTemplateButton.IsEnabled = selectedItems.Count > 0;
        }

        if (selectedItems.Count == 0)
        {
            TemplateActionSummaryTextBlock.Text =
                "Состояние: запись не выбрана. Действие: выберите запись для редактирования, создания копии или удаления.";
            return;
        }

        if (selectedItems.Count == 1)
        {
            var section = selectedItems[0];
            TemplateActionSummaryTextBlock.Text =
                $"Состояние: выбрана запись '{section.Name}'. Действие: можно редактировать, создать копию или удалить запись.";
            return;
        }

        var previewNames = string.Join(", ", selectedItems.Take(3).Select(item => item.Name));
        var suffix = selectedItems.Count > 3 ? $" и еще {selectedItems.Count - 3}" : string.Empty;
        TemplateActionSummaryTextBlock.Text =
            $"Состояние: выбрано записей: {selectedItems.Count}. Список: {previewNames}{suffix}.";
    }

    private static string BuildTemplateValidationMessage(TemplateValidationResult result)
    {
        var lines = new List<string>
        {
            "Проверка эталонного файла завершена.",
            string.Empty,
            $"Всего записей : {result.TotalSections}",
            $"Ошибок       : {result.ErrorsCount}",
            $"Предупреждений: {result.WarningsCount}"
        };

        if (result.ErrorsCount == 0 && result.WarningsCount == 0)
        {
            lines.Add(string.Empty);
            lines.Add("Проблем не найдено.");
            return string.Join(Environment.NewLine, lines);
        }

        if (result.ErrorsCount > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Ошибки:");
            lines.AddRange(result.Errors.Take(12).Select(item => $"- {item}"));
            if (result.ErrorsCount > 12)
            {
                lines.Add($"- ... и еще {result.ErrorsCount - 12}");
            }
        }

        if (result.WarningsCount > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Предупреждения:");
            lines.AddRange(result.Warnings.Take(12).Select(item => $"- {item}"));
            if (result.WarningsCount > 12)
            {
                lines.Add($"- ... и еще {result.WarningsCount - 12}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }

    private void OpenUserProfileEditor(IbaseSection? sourceSection)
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

            var operationName = sourceSection is null ? "Добавление базы" : "Сохранение изменений";
            var confirmation = new OperationConfirmationWindow(
                operationName,
                sourceSection is null
                    ? $"Добавить базу '{editor.ResultSection.Name}' выбранному пользователю Windows?"
                    : $"Сохранить изменения базы '{editor.ResultSection.Name}'?",
                sourceSection is null ? "Добавить" : "Сохранить")
            {
                Owner = this
            };

            if (confirmation.ShowDialog() != true)
            {
                return;
            }

            var backupPath = _viewModel.SaveUserProfileSection(sourceSection, editor.ResultSection, confirmation.CreateBackup);
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            var backupMessage = confirmation.CreateBackup
                ? $"{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}"
                : $"{Environment.NewLine}{Environment.NewLine}Резервная копия не создавалась.";
            MessageBox.Show(
                $"Запись сохранена.{backupMessage}",
                "Базы пользователя Windows",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Базы пользователя Windows", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenManualSourceEditor(IbaseSection? sourceSection, bool saveAsNew = false)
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

            var ignoredSection = saveAsNew ? null : sourceSection;
            if (ContainsManualDuplicate(editor.ResultSection, ignoredSection))
            {
                MessageBox.Show(
                    "Такая запись уже есть в ручном источнике. Для серверных баз сравнение идет по Ref, для файловых по пути, для web-баз по URL.",
                    "Ручной источник",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (sourceSection is null || saveAsNew)
            {
                _manualSourceSections.Add(editor.ResultSection);
            }
            else
            {
                var index = _manualSourceSections.IndexOf(sourceSection);
                if (index >= 0)
                {
                    _manualSourceSections[index] = editor.ResultSection;
                }
            }

            SetAddSourceMode(AddSourceMode.Manual);
            AddGrid.SelectedItem = editor.ResultSection;
            AddGrid.ScrollIntoView(editor.ResultSection);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ручной источник", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteManualSourceSelection()
    {
        try
        {
            if (_addSourceMode != AddSourceMode.Manual)
            {
                return;
            }

            var selected = AddGrid.SelectedItems.Cast<IbaseSection>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show(
                    "Выберите хотя бы одну запись ручного источника для удаления.",
                    "Ручной источник",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                $"Удалить выбранные записи из ручного источника?{Environment.NewLine}{Environment.NewLine}Записей: {selected.Count}",
                "Ручной источник",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            foreach (var section in selected.ToList())
            {
                _manualSourceSections.Remove(section);
            }

            SetAddSourceMode(AddSourceMode.Manual);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ручной источник", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static IbaseSection CloneSection(IbaseSection source)
    {
        return new IbaseSection
        {
            Name = source.Name,
            Body = source.Body,
            ConnectType = source.ConnectType,
            CurrentProfileStatus = source.CurrentProfileStatus,
            CurrentProfileConnection = source.CurrentProfileConnection,
            CurrentProfileBaseName = source.CurrentProfileBaseName,
            ConnectValue = source.ConnectValue,
            Server = source.Server,
            Ref = source.Ref
        };
    }

    private bool ContainsManualDuplicate(IbaseSection candidate, IbaseSection? ignoredSection = null)
    {
        var candidateKey = BuildSectionIdentityKey(candidate);
        return _manualSourceSections.Any(item => !ReferenceEquals(item, ignoredSection) &&
                                                 BuildSectionIdentityKey(item) == candidateKey);
    }

    private static string BuildSectionIdentityKey(IbaseSection section)
    {
        return section.ConnectType switch
        {
            IbaseConnectType.Server => $"server|{section.Ref.Trim().ToLowerInvariant()}",
            IbaseConnectType.File => $"file|{section.ConnectValue.Trim().ToLowerInvariant()}",
            IbaseConnectType.Web => $"web|{section.ConnectValue.Trim().ToLowerInvariant()}",
            _ => $"other|{section.Name.Trim().ToLowerInvariant()}|{section.ConnectValue.Trim().ToLowerInvariant()}|{section.Body.Trim().ToLowerInvariant()}"
        };
    }

    private string BuildManualCopyName(string sourceName)
    {
        var baseName = string.IsNullOrWhiteSpace(sourceName) ? "Новая база" : sourceName.Trim();
        var candidate = $"{baseName} - копия";
        var index = 2;

        while (_manualSourceSections.Any(item => string.Equals(item.Name, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{baseName} - копия {index}";
            index++;
        }

        return candidate;
    }

    private void RestoreManualSourceSections(AppConfig config)
    {
        _manualSourceSections.Clear();

        foreach (var section in config.ManualSourceSections.Select(CloneSection))
        {
            _manualSourceSections.Add(section);
        }
    }

    private void ApplyWindowSettings()
    {
        var config = _configService.Load();

        if (config.WindowWidth > 0)
        {
            Width = config.WindowWidth;
        }

        if (config.WindowHeight > 0)
        {
            Height = config.WindowHeight;
        }

        if (config.WindowLeft is double windowLeft && double.IsFinite(windowLeft))
        {
            Left = windowLeft;
        }

        if (config.WindowTop is double windowTop && double.IsFinite(windowTop))
        {
            Top = windowTop;
        }

        if (config.IsWindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void SaveWindowSettings()
    {
        var config = _configService.Load();
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;

        config.WindowWidth = bounds.Width;
        config.WindowHeight = bounds.Height;
        config.WindowLeft = bounds.Left;
        config.WindowTop = bounds.Top;
        config.IsWindowMaximized = WindowState == WindowState.Maximized;
        config.SelectedMainTabIndex = MainTabControl.SelectedIndex;
        config.LastSelectedUserProfilePath = _viewModel.SelectedUserProfile?.ProfilePath ?? string.Empty;
        config.ColumnLayoutVersion = CurrentColumnLayoutVersion;
        config.SourceGridColumnWidths = ReadColumnWidths(AddGrid);
        config.ProfilesGridColumnWidths = ReadColumnWidths(ProfilesGrid);
        config.UserBasesGridColumnWidths = ReadColumnWidths(UserProfileBasesGrid);
        config.TemplateGridColumnWidths = ReadColumnWidths(TemplateGrid);
        config.ManualSourceSections = _manualSourceSections.Select(CloneSection).ToList();
        _configService.Save(config);
    }

    private static List<double> ReadColumnWidths(DataGrid grid)
    {
        return grid.Columns
            .Select(column =>
            {
                var width = column.ActualWidth > 0 ? column.ActualWidth : column.Width.DisplayValue;
                return double.IsFinite(width) && width > 0 ? width : 0;
            })
            .ToList();
    }

    private static void ApplySavedColumnWidths(DataGrid grid, IReadOnlyList<double> widths)
    {
        if (widths.Count == 0)
        {
            return;
        }

        for (var index = 0; index < grid.Columns.Count && index < widths.Count; index++)
        {
            var column = grid.Columns[index];
            if (!column.CanUserResize)
            {
                column.Width = new DataGridLength(column.MinWidth);
                continue;
            }

            if (double.IsFinite(widths[index]) && widths[index] > 0)
            {
                var safeWidth = Math.Clamp(widths[index], column.MinWidth, column.MaxWidth);
                column.Width = new DataGridLength(safeWidth);
            }
        }
    }

    private static void AutoFitDataColumns(DataGrid grid)
    {
        foreach (var column in grid.Columns)
        {
            if (!column.CanUserResize)
            {
                column.Width = new DataGridLength(column.MinWidth);
                continue;
            }

            if (column is not DataGridTextColumn textColumn || textColumn.Binding is not System.Windows.Data.Binding binding)
            {
                continue;
            }

            var header = column.Header?.ToString() ?? string.Empty;
            var desiredWidth = MeasureGridText(header, grid, FontWeights.SemiBold) + 30;
            var propertyName = binding.Path?.Path;
            if (!string.IsNullOrWhiteSpace(propertyName))
            {
                foreach (var item in grid.Items.Cast<object>().Take(500))
                {
                    var property = item.GetType().GetProperty(propertyName);
                    var value = property?.GetValue(item)?.ToString() ?? string.Empty;
                    desiredWidth = Math.Max(desiredWidth, MeasureGridText(value, grid, FontWeights.Normal) + 24);
                }
            }

            var maximumWidth = GetAutoFitMaximum(header);
            column.Width = new DataGridLength(Math.Clamp(desiredWidth, Math.Max(column.MinWidth, 70), maximumWidth));
        }
    }

    private static double MeasureGridText(string text, DataGrid grid, FontWeight fontWeight)
    {
        var textBlock = new TextBlock
        {
            Text = text,
            FontFamily = grid.FontFamily,
            FontSize = grid.FontSize,
            FontStyle = grid.FontStyle,
            FontWeight = fontWeight,
            FontStretch = grid.FontStretch
        };
        textBlock.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        return textBlock.DesiredSize.Width;
    }

    private static double GetAutoFitMaximum(string header)
    {
        return header switch
        {
            "Имя базы" => 380,
            "Подключение" => 420,
            "Ref" => 260,
            "У вас" => 220,
            "Тип" => 130,
            _ => 320
        };
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
