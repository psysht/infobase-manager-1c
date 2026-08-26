using InfobaseManager1C.Core.Security;

namespace InfobaseManager1C.Core.Maintenance;

[Flags]
public enum OneCCacheScope
{
    None = 0,
    Roaming = 1,
    Local = 2,
    All = Roaming | Local
}

public sealed record OneCCachePreview(
    int InfobaseDirectories,
    int CacheDirectories,
    int Files,
    long Bytes)
{
    public bool HasCache => CacheDirectories > 0 && Files > 0;
}

public sealed record OneCCacheCleanupResult(
    int CacheDirectories,
    int DeletedFiles,
    long FreedBytes);

public sealed class OneCCacheCleanupService
{
    private readonly ProfilePathGuard _pathGuard = new();
    private readonly string _usersRoot;

    public OneCCacheCleanupService(string usersRoot)
    {
        _usersRoot = Path.GetFullPath(usersRoot);
    }

    public OneCCachePreview Preview(
        string profilePath,
        OneCCacheScope scope = OneCCacheScope.All,
        CancellationToken cancellationToken = default)
    {
        var targets = DiscoverTargets(profilePath, scope, cancellationToken, out var infobaseDirectories);
        var files = 0;
        long bytes = 0;

        foreach (var target in targets)
        {
            MeasureDirectory(target, cancellationToken, ref files, ref bytes);
        }

        return new OneCCachePreview(infobaseDirectories, targets.Count, files, bytes);
    }

    public OneCCacheCleanupResult Clear(
        string profilePath,
        OneCCacheScope scope = OneCCacheScope.All,
        CancellationToken cancellationToken = default)
    {
        var targets = DiscoverTargets(profilePath, scope, cancellationToken, out _);
        var deletedFiles = 0;
        long freedBytes = 0;

        foreach (var target in targets)
        {
            ClearDirectoryContents(target, cancellationToken, ref deletedFiles, ref freedBytes);
        }

        return new OneCCacheCleanupResult(targets.Count, deletedFiles, freedBytes);
    }

    private List<DirectoryInfo> DiscoverTargets(
        string profilePath,
        OneCCacheScope scope,
        CancellationToken cancellationToken,
        out int infobaseDirectories)
    {
        if (scope == OneCCacheScope.None || (scope & ~OneCCacheScope.All) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scope), "Не выбран допустимый вид кэша 1С.");
        }

        infobaseDirectories = 0;
        var targets = new List<DirectoryInfo>();
        if (scope.HasFlag(OneCCacheScope.Roaming))
        {
            DiscoverRoamingTargets(
                _pathGuard.GetOneCRoamingCacheRoot(_usersRoot, profilePath),
                targets,
                cancellationToken,
                ref infobaseDirectories);
        }

        if (scope.HasFlag(OneCCacheScope.Local))
        {
            DiscoverLocalTargets(
                _pathGuard.GetOneCCacheRoot(_usersRoot, profilePath),
                targets,
                cancellationToken,
                ref infobaseDirectories);
        }

        return targets;
    }

    private static void DiscoverRoamingTargets(
        string cacheRoot,
        List<DirectoryInfo> targets,
        CancellationToken cancellationToken,
        ref int infobaseDirectories)
    {
        foreach (var directory in EnumerateSafeRootDirectories(cacheRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            RejectReparsePoint(directory);
            if (!Guid.TryParseExact(directory.Name, "D", out _))
            {
                continue;
            }

            infobaseDirectories++;
            targets.Add(directory);
        }
    }

    private static void DiscoverLocalTargets(
        string cacheRoot,
        List<DirectoryInfo> targets,
        CancellationToken cancellationToken,
        ref int infobaseDirectories)
    {
        foreach (var directory in EnumerateSafeRootDirectories(cacheRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            RejectReparsePoint(directory);
            if (!Guid.TryParseExact(directory.Name, "D", out _))
            {
                continue;
            }

            infobaseDirectories++;
            targets.Add(directory);
        }
    }

    private static IEnumerable<DirectoryInfo> EnumerateSafeRootDirectories(string cacheRoot)
    {
        FileAttributes rootAttributes;
        try
        {
            rootAttributes = File.GetAttributes(cacheRoot);
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
        catch (FileNotFoundException)
        {
            return [];
        }

        if ((rootAttributes & FileAttributes.Directory) == 0)
        {
            throw new InvalidOperationException("Ожидаемый путь к кэшу 1С не является каталогом.");
        }

        if ((rootAttributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException(
                "Очистка остановлена: корневой каталог кэша является ссылкой или точкой повторного анализа.");
        }

        var root = new DirectoryInfo(cacheRoot);
        return root.EnumerateDirectories();
    }

    private static void MeasureDirectory(
        DirectoryInfo directory,
        CancellationToken cancellationToken,
        ref int files,
        ref long bytes)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();
            RejectReparsePoint(entry);
            if (entry is DirectoryInfo childDirectory)
            {
                MeasureDirectory(childDirectory, cancellationToken, ref files, ref bytes);
                continue;
            }

            if (entry is FileInfo file)
            {
                files++;
                bytes += file.Length;
            }
        }
    }

    private static void ClearDirectoryContents(
        DirectoryInfo directory,
        CancellationToken cancellationToken,
        ref int deletedFiles,
        ref long freedBytes)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();
            RejectReparsePoint(entry);
            if (entry is DirectoryInfo childDirectory)
            {
                ClearDirectoryContents(childDirectory, cancellationToken, ref deletedFiles, ref freedBytes);
                childDirectory.Delete();
                continue;
            }

            if (entry is FileInfo file)
            {
                var length = file.Length;
                file.Delete();
                deletedFiles++;
                freedBytes += length;
            }
        }
    }

    private static void RejectReparsePoint(FileSystemInfo entry)
    {
        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException(
                "Очистка остановлена: каталог кэша содержит ссылку или точку повторного анализа.");
        }
    }
}
