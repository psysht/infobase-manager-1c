namespace InfobaseManager1C.Core.WebPublishing;

public sealed class OneCPlatformDiscoveryService
{
    public IReadOnlyList<OneCPlatformInstallation> Discover() =>
        Discover(GetStandardRoots());

    public IReadOnlyList<OneCPlatformInstallation> Discover(
        IEnumerable<(string Root, OneCPlatformArchitecture Architecture)> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var result = new List<OneCPlatformInstallation>();
        foreach (var (root, architecture) in roots.Distinct())
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                continue;
            }

            foreach (var versionDirectory in Directory.EnumerateDirectories(root))
            {
                var webinstPath = Path.Combine(versionDirectory, "bin", "webinst.exe");
                if (!File.Exists(webinstPath))
                {
                    continue;
                }

                result.Add(new OneCPlatformInstallation(
                    Path.GetFileName(versionDirectory),
                    architecture,
                    Path.GetFullPath(webinstPath)));
            }
        }

        return result
            .OrderByDescending(item => ParseVersion(item.Version))
            .ThenBy(item => item.Architecture)
            .ThenBy(item => item.WebinstPath, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<(string Root, OneCPlatformArchitecture Architecture)> GetStandardRoots()
    {
        var roots = new List<(string, OneCPlatformArchitecture)>();
        var programFiles64 = Environment.GetEnvironmentVariable("ProgramW6432") ??
                             Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFiles32 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
        if (!string.IsNullOrWhiteSpace(programFiles64))
        {
            roots.Add((Path.Combine(programFiles64, "1cv8"), OneCPlatformArchitecture.X64));
        }

        if (!string.IsNullOrWhiteSpace(programFiles32))
        {
            roots.Add((Path.Combine(programFiles32, "1cv8"), OneCPlatformArchitecture.X86));
        }

        return roots;
    }

    private static Version ParseVersion(string value) =>
        Version.TryParse(value, out var version) ? version : new Version(0, 0);
}
