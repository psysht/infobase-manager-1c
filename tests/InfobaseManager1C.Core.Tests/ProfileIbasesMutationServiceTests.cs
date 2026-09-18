using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Core.Maintenance;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class ProfileIbasesMutationServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"InfobaseManager1C.ProfileMutation.{Guid.NewGuid():N}");

    [Fact]
    public void CreateEmpty_CreatesOnlyExpectedProfileIbasesPath()
    {
        var (users, profile, path) = CreateProfile();
        var service = new ProfileIbasesMutationService(users);

        var result = service.Apply(new ProfileIbasesMutationRequest(
            profile,
            ProfileIbasesMutationKind.CreateEmpty,
            []));

        Assert.True(result.Changed);
        Assert.Equal(path, result.FilePath, ignoreCase: true);
        Assert.True(File.Exists(path));
        Assert.Empty(new IbasesDocumentService().Parse(File.ReadAllText(path)));
    }

    [Fact]
    public void Upsert_ReplacesExactEntryAndCreatesBackup()
    {
        var (users, profile, path) = CreateProfile();
        var original = Section("Old", "Srvr=\"server\";Ref=\"base\";");
        WriteSections(path, original);
        var replacement = original with { Name = "New" };
        var service = new ProfileIbasesMutationService(users);

        var result = service.Apply(new ProfileIbasesMutationRequest(
            profile,
            ProfileIbasesMutationKind.Upsert,
            [replacement],
            [original]));

        var saved = new IbasesDocumentService().Parse(File.ReadAllText(path));
        Assert.True(result.Changed);
        Assert.Equal(1, result.Updated);
        Assert.Single(saved);
        Assert.Equal("New", saved[0].Name);
        Assert.True(File.Exists(result.BackupPath));
    }

    [Fact]
    public void Merge_AddsUpdatesAndPreservesUnchangedEntries()
    {
        var (users, profile, path) = CreateProfile();
        var existing = Section("Old", "Srvr=\"server\";Ref=\"base\";");
        WriteSections(path, existing);
        var updated = Section("Updated", "Srvr=\"server\";Ref=\"base\";");
        var added = Section("Added", "Srvr=\"server\";Ref=\"another\";");
        var service = new ProfileIbasesMutationService(users);

        var result = service.Apply(new ProfileIbasesMutationRequest(
            profile,
            ProfileIbasesMutationKind.Merge,
            [updated, added],
            UpdateOptions: new InfobaseUpdateOptions(true, false, true, true)));

        Assert.Equal(1, result.Added);
        Assert.Equal(1, result.Updated);
        Assert.Equal(2, new IbasesDocumentService().Parse(File.ReadAllText(path)).Count);
    }

    [Fact]
    public void Delete_RemovesOnlySelectedLogicalBase()
    {
        var (users, profile, path) = CreateProfile();
        var removed = Section("Remove", "Srvr=\"server\";Ref=\"one\";");
        var preserved = Section("Keep", "Srvr=\"server\";Ref=\"two\";");
        WriteSections(path, removed, preserved);
        var service = new ProfileIbasesMutationService(users);

        var result = service.Apply(new ProfileIbasesMutationRequest(
            profile,
            ProfileIbasesMutationKind.Delete,
            [removed]));

        var saved = new IbasesDocumentService().Parse(File.ReadAllText(path));
        Assert.Equal(1, result.Removed);
        Assert.Single(saved);
        Assert.Equal("Keep", saved[0].Name);
    }

    [Fact]
    public void Merge_ExistingOnly_UpdatesMatchingProfileAndDoesNotAddToOthers()
    {
        var (users, first, firstPath) = CreateProfile();
        var (_, second, secondPath) = CreateProfile();
        var (_, third, thirdPath) = CreateProfile();
        var existing = Section("Old", "Srvr=\"server\";Ref=\"base\";");
        var unrelated = Section("Other", "Srvr=\"server\";Ref=\"other\";");
        WriteSections(firstPath, existing);
        WriteSections(secondPath, unrelated);
        var originalSecond = File.ReadAllBytes(secondPath);
        var service = new ProfileIbasesMutationService(users);
        var request = new ProfileIbasesMutationRequest(first, ProfileIbasesMutationKind.Merge,
            [existing with { Name = "Updated" }],
            UpdateOptions: new InfobaseUpdateOptions(true, false, true, true),
            CreateMissingFile: true, UpdateExistingOnly: true);

        var changed = service.Apply(request);
        var unchanged = service.Apply(request with { ProfilePath = second });
        var missing = service.Apply(request with { ProfilePath = third });

        Assert.Equal(1, changed.Updated);
        Assert.Equal(0, changed.Added);
        Assert.True(File.Exists(changed.BackupPath));
        Assert.False(unchanged.Changed);
        Assert.Equal(originalSecond, File.ReadAllBytes(secondPath));
        Assert.Empty(unchanged.BackupPath);
        Assert.False(missing.Changed);
        Assert.False(File.Exists(thirdPath));
    }

    [Fact]
    public void Merge_ExistingOnly_RefusesChangedSnapshot()
    {
        var (users, profile, path) = CreateProfile();
        var original = Section("Old", "Srvr=\"server\";Ref=\"base\";");
        WriteSections(path, original);
        var expected = new IbasesFileService().Read(path);
        WriteSections(path, original with { Name = "External change" });
        var service = new ProfileIbasesMutationService(users);
        Assert.Throws<IbasesFileChangedException>(() => service.Apply(new ProfileIbasesMutationRequest(
            profile, ProfileIbasesMutationKind.Merge, [original],
            UpdateOptions: new InfobaseUpdateOptions(true, false, true, true),
            ExpectedContentHash: expected.ContentHash, UpdateExistingOnly: true)));
        Assert.Contains("External change", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_WhenExpectedHashChanged_RefusesToOverwriteFile()
    {
        var (users, profile, path) = CreateProfile();
        var original = Section("Original", "Srvr=\"server\";Ref=\"base\";");
        WriteSections(path, original);
        var expected = new IbasesFileService().Read(path);
        WriteSections(path, original with { Name = "External change" });
        var service = new ProfileIbasesMutationService(users);

        Assert.Throws<IbasesFileChangedException>(() => service.Apply(new ProfileIbasesMutationRequest(
            profile,
            ProfileIbasesMutationKind.Upsert,
            [original with { Name = "Our change" }],
            [original],
            ExpectedContentHash: expected.ContentHash)));

        Assert.Contains("External change", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_RejectsProfileOutsideUsersRoot()
    {
        var (users, _, _) = CreateProfile();
        var outside = Directory.CreateDirectory(Path.Combine(_root, "Outside"));
        var service = new ProfileIbasesMutationService(users);

        Assert.Throws<InvalidOperationException>(() => service.Apply(new ProfileIbasesMutationRequest(
            outside.FullName,
            ProfileIbasesMutationKind.CreateEmpty,
            [])));
    }

    private (string Users, string Profile, string IbasesPath) CreateProfile()
    {
        var users = Directory.CreateDirectory(Path.Combine(_root, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(users.FullName, Guid.NewGuid().ToString("N")));
        var path = Path.Combine(profile.FullName, "AppData", "Roaming", "1C", "1CEStart", "ibases.v8i");
        return (users.FullName, profile.FullName, path);
    }

    private static InfobaseSectionData Section(string name, string body) =>
        new IbasesDocumentService().CreateSection(name, $"Connect={body}");

    private static void WriteSections(string path, params InfobaseSectionData[] sections)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, new IbasesDocumentService().Serialize(sections, "\r\n"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
