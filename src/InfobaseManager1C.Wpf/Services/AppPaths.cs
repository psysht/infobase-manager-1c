using System.IO;

namespace InfobaseManager1C.Wpf.Services;

public static class AppPaths
{
    public static string AppDirectory =>
        AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public static string DefaultListPath => Path.Combine(AppDirectory, "ibases.v8i");
    public static string ConfigPath => Path.Combine(AppDirectory, "appsettings.json");
    public static string HelpPath => Path.Combine(AppDirectory, "HELP.md");
    public static string OperationLogPath => Path.Combine(AppDirectory, "operations.log");
    public static string WebPublicationBackupRoot => Path.Combine(AppDirectory, "Backups", "WebPublications");
}
