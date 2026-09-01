using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Services;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class App : System.Windows.Application
{
    private const string SmokeTestArgument = "--smoke-test";
    private const string SmokeTestMarkerFileName = "smoke-test.ok";

    public App()
    {
        if (!Environment.GetCommandLineArgs().Contains(
                OneCCacheCleanupCoordinator.ElevatedArgument,
                StringComparer.OrdinalIgnoreCase) &&
            !Environment.GetCommandLineArgs().Contains(
                ProfileIbasesMutationCoordinator.ElevatedArgument,
                StringComparer.OrdinalIgnoreCase) &&
            !Environment.GetCommandLineArgs().Contains(
                ProfileBackupSessionCoordinator.ElevatedArgument,
                StringComparer.OrdinalIgnoreCase) &&
            !Environment.GetCommandLineArgs().Contains(
                WebPublicationCoordinator.ElevatedArgument,
                StringComparer.OrdinalIgnoreCase))
        {
            PrepareCrashLogSession();
        }

        DispatcherUnhandledException += (_, args) =>
        {
            WriteCrashLog("DispatcherUnhandledException", args.Exception);
            MessageBox.Show(
                $"Приложение завершилось с ошибкой.{Environment.NewLine}{Environment.NewLine}{args.Exception.Message}{Environment.NewLine}{Environment.NewLine}Подробности записаны в файл crash.log в каталоге с программой.",
                "Ошибка запуска",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
            Shutdown(-1);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                WriteCrashLog("AppDomainUnhandledException", exception);
            }
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (OneCCacheCleanupCoordinator.TryRunElevatedCommand(e.Args, out var cacheCleanupExitCode))
        {
            Shutdown(cacheCleanupExitCode);
            return;
        }

        if (ProfileIbasesMutationCoordinator.TryRunElevatedCommand(e.Args, out var mutationExitCode))
        {
            Shutdown(mutationExitCode);
            return;
        }

        if (ProfileBackupSessionCoordinator.TryRunElevatedCommand(e.Args, out var backupSessionExitCode))
        {
            Shutdown(backupSessionExitCode);
            return;
        }

        if (WebPublicationCoordinator.TryRunElevatedCommand(e.Args, out var webPublicationExitCode))
        {
            Shutdown(webPublicationExitCode);
            return;
        }

        var smokeTest = e.Args.Contains(SmokeTestArgument, StringComparer.OrdinalIgnoreCase);
        var mainWindow = new MainWindow();
        MainWindow = mainWindow;

        if (smokeTest)
        {
            mainWindow.ContentRendered += (_, _) => CompleteSmokeTest(mainWindow);
        }

        mainWindow.Show();
    }

    private void DataGridColumnHeader_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGridColumnHeader header ||
            FindVisualParent<FrameworkElement>(e.OriginalSource as DependencyObject, "ColumnFilterButton") is null)
        {
            return;
        }

        e.Handled = true;
        DataGridColumnFilterService.ShowFilter(header);
    }

    private static T? FindVisualParent<T>(DependencyObject? child, object tag) where T : FrameworkElement
    {
        while (child is not null)
        {
            if (child is T match && Equals(match.Tag, tag))
            {
                return match;
            }

            child = VisualTreeHelper.GetParent(child);
        }

        return null;
    }

    private void CompleteSmokeTest(Window mainWindow)
    {
        var markerPath = Path.Combine(AppContext.BaseDirectory, SmokeTestMarkerFileName);
        File.WriteAllText(markerPath, "Main window rendered successfully.", new UTF8Encoding(false));
        mainWindow.Close();
        Shutdown(0);
    }

    private static void PrepareCrashLogSession()
    {
        try
        {
            var logPath = Path.Combine(AppContext.BaseDirectory, "crash.log");
            var previousLogPath = Path.Combine(AppContext.BaseDirectory, "crash.previous.log");
            var sessionHeader = $"Новый запуск: {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{new string('=', 80)}{Environment.NewLine}";

            if (File.Exists(logPath) && new FileInfo(logPath).Length > 0)
            {
                File.Copy(logPath, previousLogPath, overwrite: true);
                File.WriteAllText(logPath, sessionHeader, Encoding.UTF8);
                return;
            }

            if (!File.Exists(logPath))
            {
                File.WriteAllText(logPath, sessionHeader, Encoding.UTF8);
            }
        }
        catch
        {
            // Если не удалось подготовить лог, продолжаем обычный запуск.
        }
    }

    private static void WriteCrashLog(string source, Exception exception)
    {
        try
        {
            var logPath = Path.Combine(AppContext.BaseDirectory, "crash.log");
            var profilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var sanitizedException = SensitiveDataRedactor.ErrorMessage(
                exception.ToString(),
                Environment.UserName,
                profilePath);
            var content = new StringBuilder()
                .AppendLine($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}")
                .AppendLine($"Source: {source}")
                .AppendLine(sanitizedException)
                .AppendLine(new string('-', 80))
                .ToString();

            File.AppendAllText(logPath, content, Encoding.UTF8);
        }
        catch
        {
            // Если даже лог не удалось записать, не блокируем стандартную обработку.
        }
    }
}
