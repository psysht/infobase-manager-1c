using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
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
        var mutationService = new IbaseMutationService(profileService, parserService);
        _configService = new ConfigService();
        _previewMutationService = mutationService;
        _viewModel = new MainWindowViewModel(
            parserService,
            mutationService,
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

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
