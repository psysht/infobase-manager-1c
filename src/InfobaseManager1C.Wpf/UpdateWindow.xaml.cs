using System.IO;
using System.Windows;
using InfobaseManager1C.Wpf.Services;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class UpdateWindow : Window, IDisposable
{
    private readonly UpdateService _service = new();
    private readonly ConfigService _configService = new();
    private AvailableUpdate? _update;
    private CancellationTokenSource? _downloadCancellation;
    private bool _busy;
    private bool _installing;

    public UpdateWindow()
    {
        InitializeComponent();
        AutoCheckBox.IsChecked = _configService.Load().AutoUpdateCheck;
        StatusText.Text = $"Установленная версия: {_service.CurrentVersion.ToString(3)}";
        Loaded += async (_, _) => await CheckAsync();
        Closed += (_, _) => Dispose();
        Closing += (_, args) =>
        {
            if (!_busy || _installing) return;
            _downloadCancellation?.Cancel();
            args.Cancel = true;
        };
    }

    private async void CheckButton_Click(object sender, RoutedEventArgs e) => await CheckAsync();

    private async Task CheckAsync()
    {
        if (_busy) return;
        _busy = true;
        CheckButton.IsEnabled = false;
        InstallButton.IsEnabled = false;
        CloseButton.IsEnabled = false;
        StatusText.Text = "Проверяем GitHub Releases...";
        try
        {
            _update = await _service.CheckAsync(CancellationToken.None);
            StatusText.Text = _update is null
                ? $"У вас актуальная версия ({_service.CurrentVersion.ToString(3)})."
                : $"Доступна версия {_update.Version}. Установка начнётся только после вашего подтверждения.";
            NotesText.Text = _update?.Notes ?? string.Empty;
            InstallButton.IsEnabled = _update is not null;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Не удалось проверить обновления: {ex.Message}";
        }
        finally
        {
            _busy = false;
            CheckButton.IsEnabled = true;
            CloseButton.IsEnabled = true;
        }
    }

    private async void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _update is null) return;
        if (MessageBox.Show(this,
                "Программа загрузит проверенный архив, закроется и заменит свои файлы. Список баз, настройки, журналы и резервные копии сохранятся. Продолжить?",
                "Установка обновления", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _busy = true;
        CheckButton.IsEnabled = false;
        InstallButton.IsEnabled = false;
        CloseButton.IsEnabled = false;
        DownloadProgress.Visibility = Visibility.Visible;
        CancelButton.Visibility = Visibility.Visible;
        StatusText.Text = "Загрузка и проверка архива...";
        string? stage = null;
        try
        {
            _downloadCancellation = new CancellationTokenSource();
            var progress = new Progress<int>(value => DownloadProgress.Value = value);
            stage = await _service.DownloadAndStageAsync(_update, progress, _downloadCancellation.Token);
            _service.StartInstallAfterExit(stage);
            _installing = true;
            System.Windows.Application.Current.Shutdown();
        }
        catch (OperationCanceledException)
        {
            CleanUnusedStage(stage);
            StatusText.Text = "Загрузка обновления отменена.";
            InstallButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            CleanUnusedStage(stage);
            StatusText.Text = $"Обновление не установлено: {ex.Message}";
            InstallButton.IsEnabled = true;
        }
        finally
        {
            _downloadCancellation?.Dispose();
            _downloadCancellation = null;
            CancelButton.Visibility = Visibility.Collapsed;
            _busy = false;
            CheckButton.IsEnabled = true;
            CloseButton.IsEnabled = true;
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => _downloadCancellation?.Cancel();

    private static void CleanUnusedStage(string? stage)
    {
        if (stage is null) return;
        try { Directory.Delete(stage, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void AutoCheckBox_Click(object sender, RoutedEventArgs e)
    {
        var config = _configService.Load();
        config.AutoUpdateCheck = AutoCheckBox.IsChecked == true;
        _configService.Save(config);
    }

    public void Dispose()
    {
        _downloadCancellation?.Dispose();
        GC.SuppressFinalize(this);
    }
}
