using InfobaseManager1C.Core.Security;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class SecurityTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"InfobaseManager1C.Security.{Guid.NewGuid():N}");
    private readonly ProfilePathGuard _guard = new();

    public SecurityTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void ValidateProfile_AcceptsDirectChildOfUsersRoot()
    {
        var users = Directory.CreateDirectory(Path.Combine(_directory, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(users.FullName, "UserOne"));

        var result = _guard.ValidateProfile(users.FullName, profile.FullName);

        Assert.Equal(profile.FullName, result, ignoreCase: true);
    }

    [Fact]
    public void ValidateProfile_RejectsNestedOrOutsideDirectory()
    {
        var users = Directory.CreateDirectory(Path.Combine(_directory, "Users"));
        var nested = Directory.CreateDirectory(Path.Combine(users.FullName, "Group", "UserOne"));

        Assert.Throws<InvalidOperationException>(() =>
            _guard.ValidateProfile(users.FullName, nested.FullName));
    }

    [Fact]
    public void GetIbasesPath_BuildsOnlyExpectedRelativePath()
    {
        var users = Directory.CreateDirectory(Path.Combine(_directory, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(users.FullName, "UserOne"));

        var result = _guard.GetIbasesPath(users.FullName, profile.FullName);

        Assert.Equal(
            Path.Combine(profile.FullName, "AppData", "Roaming", "1C", "1CEStart", "ibases.v8i"),
            result,
            ignoreCase: true);
    }

    [Fact]
    public void GetOneCCacheRoot_BuildsOnlyExpectedRelativePath()
    {
        var users = Directory.CreateDirectory(Path.Combine(_directory, "Users"));
        var profile = Directory.CreateDirectory(Path.Combine(users.FullName, "UserOne"));

        var result = _guard.GetOneCCacheRoot(users.FullName, profile.FullName);

        Assert.Equal(
            Path.Combine(profile.FullName, "AppData", "Local", "1C", "1cv8"),
            result,
            ignoreCase: true);
    }

    [Fact]
    public void ProfileLabel_IsStableAndDoesNotContainUserName()
    {
        var first = SensitiveDataRedactor.ProfileLabel("Secret.User");
        var second = SensitiveDataRedactor.ProfileLabel("Secret.User");

        Assert.Equal(first, second);
        Assert.DoesNotContain("Secret", first, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ErrorMessage_RemovesProfileNameAndPath()
    {
        const string name = "Secret.User";
        const string path = @"C:\Users\Secret.User";
        var message = $"Access denied: {path} for {name}";

        var result = SensitiveDataRedactor.ErrorMessage(message, name, path);

        Assert.DoesNotContain(name, result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(path, result, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<путь профиля скрыт>", result, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
