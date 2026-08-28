using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Core.Maintenance;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class ProfileIbasesBackupServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"InfobaseManager1C.ProfileBackup.{Guid.NewGuid():N}");

    [Fact]
    public void GetBackups_ReturnsOnlyBackupsForProfileIbasesFile()
    {
        var (users, profile, path) = CreateProfile();
        var directory = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(Path.Combine(directory.FullName, "ibases.v8i.20260825.bak"), "backup");
        File.WriteAllText(Path.Combine(directory.FullName, "other.txt.bak"), "other");

        var result = new ProfileIbasesBackupService(users).GetBackups(profile);

        var item = Assert.Single(result);
        Assert.Equal("ibases.v8i.20260825.bak", item.FileName);
    }

    [Fact]
    public void Restore_ReplacesFileAndCreatesSafetyBackup()
    {
        var (users, profile, path) = CreateProfile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "[Current]\r\nConnect=File=\"C:\\\\Current\";\r\n");
        var expected = new IbasesFileService().Read(path).ContentHash;
        var backupName = "ibases.v8i.20260825.bak";
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, backupName),
            "[Restored]\r\nConnect=File=\"C:\\\\Restored\";\r\n");

        var result = new ProfileIbasesBackupService(users).Restore(profile, backupName, expected);

        Assert.Contains("[Restored]", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.True(File.Exists(result.SafetyBackupPath));
        Assert.Single(result.Sections);
    }

    [Fact]
    public void Restore_BackupCreatedWhenAddingBaseRestoresOriginalFile()
    {
        var (users, profile, path) = CreateProfile();
        var documents = new IbasesDocumentService();
        var original = documents.CreateSection("Original", "Connect=Srvr=\"server\";Ref=\"original\";");
        var added = documents.CreateSection("Added", "Connect=Srvr=\"server\";Ref=\"added\";");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, documents.Serialize([original], "\r\n"));

        var mutation = new ProfileIbasesMutationService(users).Apply(new ProfileIbasesMutationRequest(
            profile,
            ProfileIbasesMutationKind.Upsert,
            [added],
            CreateBackup: true));

        var restored = new ProfileIbasesBackupService(users).Restore(
            profile,
            Path.GetFileName(mutation.BackupPath),
            mutation.ContentHash);

        var section = Assert.Single(restored.Sections);
        Assert.Equal("Original", section.Name);
        Assert.True(File.Exists(restored.SafetyBackupPath));
    }

    [Fact]
    public void Restore_RejectsTraversalAndChangedTarget()
    {
        var (users, profile, path) = CreateProfile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "[Current]\r\nConnect=File=\"C:\\\\Current\";\r\n");
        var backupName = "ibases.v8i.changed.bak";
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, backupName), File.ReadAllText(path));
        var service = new ProfileIbasesBackupService(users);

        Assert.Throws<InvalidOperationException>(() => service.Restore(profile, "..\\ibases.v8i.bad.bak"));
        Assert.Throws<IbasesFileChangedException>(() =>
            service.Restore(profile, backupName, "OUTDATED"));
    }

    [Fact]
    public void Restore_MissingBackupThrowsFileNotFound()
    {
        var (users, profile, path) = CreateProfile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "[Current]\r\nConnect=File=\"C:\\\\Current\";\r\n");

        var exception = Assert.Throws<FileNotFoundException>(() =>
            new ProfileIbasesBackupService(users).Restore(profile, "ibases.v8i.missing.bak"));

        Assert.EndsWith("ibases.v8i.missing.bak", exception.FileName, StringComparison.OrdinalIgnoreCase);
    }

    private (string Users, string Profile, string IbasesPath) CreateProfile()
    {
        var users = Directory.CreateDirectory(Path.Combine(_root, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(users.FullName, Guid.NewGuid().ToString("N")));
        var path = Path.Combine(profile.FullName, "AppData", "Roaming", "1C", "1CEStart", "ibases.v8i");
        return (users.FullName, profile.FullName, path);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
