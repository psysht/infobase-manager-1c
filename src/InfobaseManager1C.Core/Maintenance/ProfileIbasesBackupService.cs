using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Core.Security;

namespace InfobaseManager1C.Core.Maintenance;

public sealed record ProfileIbasesBackupItemData(
    string FileName,
    DateTime ModifiedAt,
    long SizeBytes);

public sealed record ProfileIbasesBackupRestoreResult(
    string FilePath,
    string SafetyBackupPath,
    string ContentHash,
    IReadOnlyList<InfobaseSectionData> Sections);

public sealed class ProfileIbasesBackupService
{
    private readonly ProfilePathGuard _pathGuard = new();
    private readonly IbasesFileService _fileService = new();
    private readonly IbasesDocumentService _documentService = new();
    private readonly string _usersRoot;

    public ProfileIbasesBackupService(string usersRoot)
    {
        _usersRoot = Path.GetFullPath(usersRoot);
    }

    public IReadOnlyList<ProfileIbasesBackupItemData> GetBackups(string profilePath)
    {
        var targetPath = GetTargetPath(profilePath);
        var directory = Path.GetDirectoryName(targetPath)!;
        if (!ProbeDirectory(directory))
        {
            return [];
        }

        var prefix = $"{Path.GetFileName(targetPath)}.";
        return Directory.EnumerateFiles(directory, $"{prefix}*.bak", SearchOption.TopDirectoryOnly)
            .Select(path => new FileInfo(path))
            .Where(file => IsAllowedBackupName(file.Name, prefix) &&
                           (file.Attributes & FileAttributes.ReparsePoint) == 0)
            .OrderByDescending(file => file.LastWriteTime)
            .Select(file => new ProfileIbasesBackupItemData(file.Name, file.LastWriteTime, file.Length))
            .ToList();
    }

    public ProfileIbasesBackupRestoreResult Restore(
        string profilePath,
        string backupFileName,
        string? expectedContentHash = null)
    {
        var targetPath = GetTargetPath(profilePath);
        var directory = Path.GetDirectoryName(targetPath)!;
        var prefix = $"{Path.GetFileName(targetPath)}.";
        if (!string.Equals(Path.GetFileName(backupFileName), backupFileName, StringComparison.Ordinal) ||
            !IsAllowedBackupName(backupFileName, prefix))
        {
            throw new InvalidOperationException("Недопустимое имя резервной копии.");
        }

        var backupPath = Path.Combine(directory, backupFileName);
        FileAttributes backupAttributes;
        try
        {
            backupAttributes = File.GetAttributes(backupPath);
        }
        catch (DirectoryNotFoundException ex)
        {
            throw new FileNotFoundException("Резервная копия не найдена.", backupPath, ex);
        }

        if ((backupAttributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException("Резервная копия не должна быть ссылкой.");
        }

        var current = _fileService.Read(targetPath, allowMissing: true);
        VerifyExpectedSnapshot(current, expectedContentHash);
        var safetyBackup = _fileService.RestoreAtomic(targetPath, backupPath, createSafetyBackup: true);
        var restored = _fileService.Read(targetPath);
        return new ProfileIbasesBackupRestoreResult(
            targetPath,
            safetyBackup,
            restored.ContentHash,
            _documentService.Parse(restored.Content));
    }

    private string GetTargetPath(string profilePath) =>
        _pathGuard.GetIbasesPath(_usersRoot, _pathGuard.ValidateProfile(_usersRoot, profilePath));

    private static bool IsAllowedBackupName(string name, string prefix) =>
        name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
        name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) &&
        name.Length > prefix.Length + ".bak".Length;

    private static bool ProbeDirectory(string directory)
    {
        try
        {
            var attributes = File.GetAttributes(directory);
            if ((attributes & FileAttributes.Directory) == 0)
            {
                throw new InvalidOperationException("Вместо каталога резервных копий найден файл.");
            }
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static void VerifyExpectedSnapshot(IbasesFileSnapshot actual, string? expectedHash)
    {
        if (expectedHash is null)
        {
            return;
        }

        var expectedExists = expectedHash.Length > 0;
        if (actual.Exists != expectedExists ||
            actual.Exists && !string.Equals(actual.ContentHash, expectedHash, StringComparison.Ordinal))
        {
            throw new IbasesFileChangedException(actual.Path);
        }
    }
}
