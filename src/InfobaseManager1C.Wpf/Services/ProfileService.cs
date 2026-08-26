using System.IO;
using InfobaseManager1C.Core.Security;

namespace InfobaseManager1C.Wpf.Services;

public sealed class ProfileService
{
    private readonly ProfilePathGuard _pathGuard = new();
    private static readonly string[] ExcludedProfiles =
    {
        "Public",
        "Default",
        "Default User",
        "All Users",
        "defaultuser0"
    };

    public DirectoryInfo GetCurrentProfile()
    {
        var currentPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(currentPath))
        {
            throw new InvalidOperationException("Не удалось определить профиль текущего пользователя.");
        }

        var usersRoot = Path.GetFullPath(Path.Combine(currentPath, ".."));
        return new DirectoryInfo(_pathGuard.ValidateProfile(usersRoot, currentPath));
    }

    public IReadOnlyList<DirectoryInfo> GetAllProfiles()
    {
        var root = new DirectoryInfo(GetUsersRootPath());

        return root.EnumerateDirectories()
            .Where(directory => !ExcludedProfiles.Contains(directory.Name, StringComparer.OrdinalIgnoreCase))
            .Where(directory => IsSafeProfile(root.FullName, directory.FullName))
            .ToList();
    }

    public string GetIbasesPath(DirectoryInfo profile) =>
        _pathGuard.GetIbasesPath(GetUsersRootPath(), profile.FullName);

    public string GetIbasesPath(string profilePath) =>
        _pathGuard.GetIbasesPath(GetUsersRootPath(), profilePath);

    public string GetUsersRootPath()
    {
        var currentProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.GetFullPath(Path.Combine(currentProfile, ".."));
    }

    private bool IsSafeProfile(string usersRoot, string profilePath)
    {
        try
        {
            _pathGuard.ValidateProfile(usersRoot, profilePath);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
