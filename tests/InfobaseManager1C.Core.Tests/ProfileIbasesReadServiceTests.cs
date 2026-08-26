using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Core.Maintenance;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class ProfileIbasesReadServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"InfobaseManager1C.ProfileRead.{Guid.NewGuid():N}");

    [Fact]
    public void Read_ExistingFile_ReturnsSectionsAndContentHash()
    {
        var (users, profile, path) = CreateProfile();
        var section = new IbasesDocumentService().CreateSection(
            "Рабочая база",
            "Connect=Srvr=\"server\";Ref=\"base\";");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, new IbasesDocumentService().Serialize([section], "\r\n"));

        var result = new ProfileIbasesReadService(users).Read(profile);

        Assert.True(result.Exists);
        Assert.Equal(path, result.FilePath, ignoreCase: true);
        Assert.NotEmpty(result.ContentHash);
        Assert.Single(result.Sections);
        Assert.Equal("Рабочая база", result.Sections[0].Name);
    }

    [Fact]
    public void Read_MissingFile_ReturnsVerifiedEmptySnapshot()
    {
        var (users, profile, path) = CreateProfile();

        var result = new ProfileIbasesReadService(users).Read(profile);

        Assert.False(result.Exists);
        Assert.Equal(path, result.FilePath, ignoreCase: true);
        Assert.Empty(result.ContentHash);
        Assert.Empty(result.Sections);
    }

    [Fact]
    public void Read_RejectsProfileOutsideUsersRoot()
    {
        var (users, _, _) = CreateProfile();
        var outside = Directory.CreateDirectory(Path.Combine(_root, "Outside"));

        Assert.Throws<InvalidOperationException>(() =>
            new ProfileIbasesReadService(users).Read(outside.FullName));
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
