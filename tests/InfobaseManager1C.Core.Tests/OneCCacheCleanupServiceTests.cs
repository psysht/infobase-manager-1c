using InfobaseManager1C.Core.Maintenance;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class OneCCacheCleanupServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"InfobaseManager1C.CacheCleanup.{Guid.NewGuid():N}");

    [Fact]
    public void PreviewAndClear_ClearsLocalUuidDirectoriesAndPreservesOtherRootItems()
    {
        var usersRoot = Directory.CreateDirectory(Path.Combine(_root, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(usersRoot.FullName, "UserOne"));
        var cacheRoot = Directory.CreateDirectory(
            Path.Combine(profile.FullName, "AppData", "Local", "1C", "1cv8"));
        var infobase = Directory.CreateDirectory(Path.Combine(cacheRoot.FullName, Guid.NewGuid().ToString("D")));
        var vrsCache = Directory.CreateDirectory(Path.Combine(infobase.FullName, "vrs-cache"));
        var cfgCache = Directory.CreateDirectory(Path.Combine(infobase.FullName, "cfg-cache"));
        var preserved = Directory.CreateDirectory(Path.Combine(infobase.FullName, "Config"));
        var distribution = Directory.CreateDirectory(Path.Combine(cacheRoot.FullName, "distr"));
        File.WriteAllBytes(Path.Combine(vrsCache.FullName, "one.bin"), new byte[7]);
        Directory.CreateDirectory(Path.Combine(cfgCache.FullName, "nested"));
        File.WriteAllBytes(Path.Combine(cfgCache.FullName, "nested", "two.bin"), new byte[11]);
        File.WriteAllText(Path.Combine(preserved.FullName, "keep.txt"), "keep");
        File.WriteAllText(Path.Combine(distribution.FullName, "keep.zip"), "keep");
        var service = new OneCCacheCleanupService(usersRoot.FullName);

        var preview = service.Preview(profile.FullName);
        var result = service.Clear(profile.FullName);

        Assert.Equal(1, preview.InfobaseDirectories);
        Assert.Equal(1, preview.CacheDirectories);
        Assert.Equal(3, preview.Files);
        Assert.Equal(22, preview.Bytes);
        Assert.Equal(3, result.DeletedFiles);
        Assert.Equal(22, result.FreedBytes);
        Assert.Empty(infobase.EnumerateFileSystemInfos());
        Assert.True(File.Exists(Path.Combine(distribution.FullName, "keep.zip")));
    }

    [Fact]
    public void PreviewAndClear_ClearsRoamingUuidDirectoriesButPreservesSettingsAndTemplates()
    {
        var usersRoot = Directory.CreateDirectory(Path.Combine(_root, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(usersRoot.FullName, "UserOne"));
        var roamingRoot = Directory.CreateDirectory(
            Path.Combine(profile.FullName, "AppData", "Roaming", "1C", "1cv8"));
        var infobaseCache = Directory.CreateDirectory(
            Path.Combine(roamingRoot.FullName, Guid.NewGuid().ToString("D")));
        var nested = Directory.CreateDirectory(Path.Combine(infobaseCache.FullName, Guid.NewGuid().ToString("D")));
        var templates = Directory.CreateDirectory(Path.Combine(roamingRoot.FullName, "tmplts"));
        var externalComponents = Directory.CreateDirectory(Path.Combine(roamingRoot.FullName, "ExtCompT"));
        File.WriteAllBytes(Path.Combine(nested.FullName, "cache.bin"), new byte[13]);
        File.WriteAllText(Path.Combine(infobaseCache.FullName, "1cv8c.pfl"), "cache-settings");
        File.WriteAllText(Path.Combine(roamingRoot.FullName, "1cv8.pfl"), "global-settings");
        File.WriteAllText(Path.Combine(templates.FullName, "keep.txt"), "keep");
        File.WriteAllText(Path.Combine(externalComponents.FullName, "keep.txt"), "keep");
        var service = new OneCCacheCleanupService(usersRoot.FullName);

        var preview = service.Preview(profile.FullName);
        var result = service.Clear(profile.FullName);

        Assert.Equal(1, preview.InfobaseDirectories);
        Assert.Equal(1, preview.CacheDirectories);
        Assert.Equal(2, preview.Files);
        Assert.Equal(27, preview.Bytes);
        Assert.Equal(2, result.DeletedFiles);
        Assert.Empty(infobaseCache.EnumerateFileSystemInfos());
        Assert.True(File.Exists(Path.Combine(roamingRoot.FullName, "1cv8.pfl")));
        Assert.True(File.Exists(Path.Combine(templates.FullName, "keep.txt")));
        Assert.True(File.Exists(Path.Combine(externalComponents.FullName, "keep.txt")));
    }

    [Fact]
    public void Preview_WhenCacheDoesNotExist_ReturnsEmptyResult()
    {
        var usersRoot = Directory.CreateDirectory(Path.Combine(_root, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(usersRoot.FullName, "UserOne"));

        var preview = new OneCCacheCleanupService(usersRoot.FullName).Preview(profile.FullName);

        Assert.False(preview.HasCache);
        Assert.Equal(0, preview.Files);
    }

    [Fact]
    public void Clear_IgnoresCacheNamedFoldersOutsideInfobaseUuidDirectories()
    {
        var usersRoot = Directory.CreateDirectory(Path.Combine(_root, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(usersRoot.FullName, "UserOne"));
        var unrelatedCache = Directory.CreateDirectory(Path.Combine(
            profile.FullName,
            "AppData",
            "Local",
            "1C",
            "1cv8",
            "not-an-infobase",
            "vrs-cache"));
        var preservedFile = Path.Combine(unrelatedCache.FullName, "keep.bin");
        File.WriteAllText(preservedFile, "keep");

        var result = new OneCCacheCleanupService(usersRoot.FullName).Clear(profile.FullName);

        Assert.Equal(0, result.CacheDirectories);
        Assert.Equal(0, result.DeletedFiles);
        Assert.True(File.Exists(preservedFile));
    }

    [Fact]
    public void Clear_WhenOnlyOneScopeIsSelected_DoesNotTouchTheOtherScope()
    {
        var usersRoot = Directory.CreateDirectory(Path.Combine(_root, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(usersRoot.FullName, "UserOne"));
        var roaming = Directory.CreateDirectory(Path.Combine(
            profile.FullName, "AppData", "Roaming", "1C", "1cv8", Guid.NewGuid().ToString("D")));
        var local = Directory.CreateDirectory(Path.Combine(
            profile.FullName, "AppData", "Local", "1C", "1cv8", Guid.NewGuid().ToString("D")));
        var roamingFile = Path.Combine(roaming.FullName, "roaming.bin");
        var localFile = Path.Combine(local.FullName, "local.bin");
        File.WriteAllText(roamingFile, "roaming");
        File.WriteAllText(localFile, "local");
        var service = new OneCCacheCleanupService(usersRoot.FullName);

        var result = service.Clear(profile.FullName, OneCCacheScope.Local);

        Assert.Equal(1, result.DeletedFiles);
        Assert.True(File.Exists(roamingFile));
        Assert.False(File.Exists(localFile));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
