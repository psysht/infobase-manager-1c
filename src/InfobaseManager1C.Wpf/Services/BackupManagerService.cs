using System.Diagnostics;
using System.IO;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Core.Files;

namespace InfobaseManager1C.Wpf.Services;

public sealed class BackupManagerService
{
    private readonly IbasesFileService _fileService = new();

    public IReadOnlyList<BackupFileItem> GetBackups(string targetPath)
    {
        var directory = GetTargetDirectory(targetPath);
        if (!Directory.Exists(directory))
        {
            return Array.Empty<BackupFileItem>();
        }

        var fileName = Path.GetFileName(targetPath);
        return Directory.EnumerateFiles(directory, $"{fileName}.*.bak")
            .Select(path => new FileInfo(path))
            .OrderByDescending(file => file.LastWriteTime)
            .Select(file => new BackupFileItem
            {
                FullPath = file.FullName,
                FileName = file.Name,
                ModifiedAt = file.LastWriteTime,
                SizeBytes = file.Length
            })
            .ToList();
    }

    public string RestoreBackup(string targetPath, string backupPath)
    {
        ValidateBackupPath(targetPath, backupPath);
        if (!File.Exists(backupPath))
        {
            throw new FileNotFoundException("Резервная копия не найдена.", backupPath);
        }

        return _fileService.RestoreAtomic(targetPath, backupPath, createSafetyBackup: true);
    }

    public void DeleteBackups(string targetPath, IEnumerable<string> backupPaths)
    {
        foreach (var backupPath in backupPaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ValidateBackupPath(targetPath, backupPath);
            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }
        }
    }

    public void OpenBackupFolder(string targetPath)
    {
        var directory = GetTargetDirectory(targetPath);
        Directory.CreateDirectory(directory);
        var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (string.IsNullOrWhiteSpace(windowsDirectory))
        {
            throw new InvalidOperationException("Не удалось определить системный каталог Windows.");
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(windowsDirectory, "explorer.exe"),
            UseShellExecute = false,
            ArgumentList = { directory }
        });
    }

    private static void ValidateBackupPath(string targetPath, string backupPath)
    {
        var targetDirectory = Path.GetFullPath(GetTargetDirectory(targetPath));
        var candidateDirectory = Path.GetFullPath(Path.GetDirectoryName(backupPath) ?? string.Empty);
        var expectedPrefix = $"{Path.GetFileName(targetPath)}.";
        var candidateName = Path.GetFileName(backupPath);

        if (!string.Equals(targetDirectory, candidateDirectory, StringComparison.OrdinalIgnoreCase) ||
            !candidateName.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase) ||
            !candidateName.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Выбранный файл не является резервной копией этого списка баз.");
        }
    }

    private static string GetTargetDirectory(string targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            throw new InvalidOperationException("Не указан файл списка баз.");
        }

        return Path.GetDirectoryName(Path.GetFullPath(targetPath))
            ?? throw new InvalidOperationException("Не удалось определить папку файла списка баз.");
    }
}
