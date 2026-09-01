namespace InfobaseManager1C.Core.WebPublishing;

public static class WebPublicationPathGuard
{
    public static bool IsPathWithin(string candidate, string root)
    {
        try
        {
            var relative = Path.GetRelativePath(Normalize(root), Normalize(candidate));
            return !relative.Equals("..", StringComparison.Ordinal) &&
                   !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                   !Path.IsPathRooted(relative);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    public static void EnsureSafePath(string path, string description)
    {
        var current = Normalize(path);
        while (!string.IsNullOrWhiteSpace(current))
        {
            RejectReparsePoint(current, description);
            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrWhiteSpace(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            current = parent;
        }
    }

    public static void EnsureSafePathWithin(string path, string root, string description)
    {
        var fullPath = Normalize(path);
        var fullRoot = Normalize(root);
        if (!IsPathWithin(fullPath, fullRoot))
        {
            throw new InvalidDataException($"{description} находится вне разрешённого каталога.");
        }

        EnsureSafePath(fullRoot, description);
        var relative = Path.GetRelativePath(fullRoot, fullPath);
        var current = fullRoot;
        foreach (var part in relative.Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            RejectReparsePoint(current, description);
        }
    }

    private static void RejectReparsePoint(string path, string description)
    {
        if ((File.Exists(path) || Directory.Exists(path)) &&
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException($"{description} содержит ссылку или точку повторного анализа: {path}");
        }
    }

    private static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Не указан путь.", nameof(path));
        }

        return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
