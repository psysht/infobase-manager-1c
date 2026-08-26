namespace InfobaseManager1C.Core.Security;

public sealed class ProfilePathGuard
{
    private static readonly string[] IbasesRelativeParts =
    {
        "AppData", "Roaming", "1C", "1CEStart", "ibases.v8i"
    };

    private static readonly string[] OneCLocalCacheRelativeParts =
    {
        "AppData", "Local", "1C", "1cv8"
    };

    private static readonly string[] OneCRoamingCacheRelativeParts =
    {
        "AppData", "Roaming", "1C", "1cv8"
    };

    public string ValidateProfile(string usersRoot, string profilePath)
    {
        var root = Normalize(usersRoot);
        var profile = Normalize(profilePath);
        var parent = Path.GetDirectoryName(profile);
        if (!string.Equals(root, parent, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Профиль Windows находится вне ожидаемого каталога пользователей.");
        }

        RejectReparsePoint(profile, "Каталог профиля Windows является ссылкой или точкой повторного анализа.");
        return profile;
    }

    public string GetIbasesPath(string usersRoot, string profilePath)
    {
        var profile = ValidateProfile(usersRoot, profilePath);
        var candidate = profile;
        foreach (var part in IbasesRelativeParts)
        {
            candidate = Path.Combine(candidate, part);
            RejectReparsePoint(candidate, "Путь к ibases.v8i содержит ссылку или точку повторного анализа.");
        }

        var fullPath = Normalize(candidate);
        var expectedPrefix = profile + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Путь к ibases.v8i выходит за пределы профиля Windows.");
        }

        return fullPath;
    }

    public string GetOneCCacheRoot(string usersRoot, string profilePath)
        => GetProfileChildPath(usersRoot, profilePath, OneCLocalCacheRelativeParts, "кэшу 1С");

    public string GetOneCRoamingCacheRoot(string usersRoot, string profilePath)
        => GetProfileChildPath(usersRoot, profilePath, OneCRoamingCacheRelativeParts, "пользовательскому кэшу 1С");

    private string GetProfileChildPath(
        string usersRoot,
        string profilePath,
        IReadOnlyList<string> relativeParts,
        string pathDescription)
    {
        var profile = ValidateProfile(usersRoot, profilePath);
        var candidate = profile;
        foreach (var part in relativeParts)
        {
            candidate = Path.Combine(candidate, part);
            RejectReparsePoint(candidate, $"Путь к {pathDescription} содержит ссылку или точку повторного анализа.");
        }

        var fullPath = Normalize(candidate);
        var expectedPrefix = profile + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Путь к кэшу 1С выходит за пределы профиля Windows.");
        }

        return fullPath;
    }

    private static void RejectReparsePoint(string path, string message)
    {
        if ((File.Exists(path) || Directory.Exists(path)) &&
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Не указан путь профиля Windows.", nameof(path));
        }

        return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
