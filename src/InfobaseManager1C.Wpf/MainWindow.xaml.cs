using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using InfobaseManager1C.Core.Security;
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
    private readonly IbasesParserService _parserService;
    private readonly ConfigService _configService;
    private readonly OperationAuditLogService _auditLogService;
    private readonly OneCCacheCleanupCoordinator _cacheCleanupCoordinator;
    private readonly ProfileIbasesMutationCoordinator _profileMutationCoordinator;
    private readonly ProfileBackupSessionCoordinator _profileBackupSessionCoordinator;
    private ICollectionView? _addView;
    private CollectionViewSource? _addViewSource;
    private ICollectionView? _templateView;
    private ICollectionView? _userProfileBasesView;
    private int _userProfileReadVersion;
    private readonly ObservableCollection<IbaseSection> _manualSourceSections = [];
    private AddSourceMode _addSourceMode = AddSourceMode.Template;

    public MainWindow()
    {
        var profileService = new ProfileService();
        _parserService = new IbasesParserService();
        var mutationService = new IbaseMutationService(profileService, _parserService);
        _configService = new ConfigService();
        _auditLogService = new OperationAuditLogService(AppPaths.OperationLogPath);
        _cacheCleanupCoordinator = new OneCCacheCleanupCoordinator(profileService);
        _profileMutationCoordinator = new ProfileIbasesMutationCoordinator(profileService);
        _profileBackupSessionCoordinator = new ProfileBackupSessionCoordinator();
        _previewMutationService = mutationService;
        _viewModel = new MainWindowViewModel(
            _parserService,
            new ShellService(),
            profileService);

        InitializeComponent();
        DataContext = _viewModel;
        InitializeWebPublishing();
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
        var needsColumnAutoFit = config.ColumnLayoutVersion < CurrentColumnLayoutVersion;
        if (!needsColumnAutoFit)
        {
            ApplySavedColumnWidths(AddGrid, config.SourceGridColumnWidths);
            ApplySavedColumnWidths(UserProfileBasesGrid, config.UserBasesGridColumnWidths);
            ApplySavedColumnWidths(TemplateGrid, config.TemplateGridColumnWidths);
        }
        var selectedUser = _viewModel.UserProfiles.FirstOrDefault(user =>
                               string.Equals(user.ProfilePath, config.LastSelectedUserProfilePath, StringComparison.OrdinalIgnoreCase)) ??
                           _viewModel.SelectedUserProfile ??
                           _viewModel.UserProfiles.FirstOrDefault();
        if (selectedUser is not null)
        {
            _viewModel.SelectedUserProfile = selectedUser;
            UserProfilePicker.SelectedProfile = selectedUser;
        }

        if (MainTabControl.Items.Count > 0)
        {
            MainTabControl.SelectedIndex = Math.Clamp(
                config.SelectedMainTabIndex,
                0,
                MainTabControl.Items.Count - 1);
        }

        RefreshAllViews();

        _ = CheckUpdatesInBackgroundAsync();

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

    private void OpenUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        new UpdateWindow { Owner = this }.ShowDialog();
    }

    private async Task CheckUpdatesInBackgroundAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (!IsLoaded) return;
        try
        {
            var config = _configService.Load();
            if (!config.AutoUpdateCheck ||
                config.LastUpdateCheckUtc is { } last && DateTimeOffset.UtcNow - last < TimeSpan.FromDays(1)) return;
            config.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            _configService.Save(config);
            var update = await new UpdateService().CheckAsync(CancellationToken.None);
            if (update is null || !IsLoaded) return;
            UpdatesButton.Content = "Есть обновление";
            UpdatesButton.ToolTip = $"Доступна версия {update.Version}. Откройте окно обновлений для просмотра изменений.";
        }
        catch
        {
            // Сбой сети не мешает работе со списками баз.
        }
    }

    private void OpenOperationLogButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            new ShellService().OpenInNotepad(AppPaths.OperationLogPath);
        }
        catch (FileNotFoundException)
        {
            MessageBox.Show(
                this,
                "Журнал пока пуст: изменяющие операции ещё не выполнялись.",
                "Журнал операций",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Открытие журнала", MessageBoxButton.OK, MessageBoxImage.Warning);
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

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
