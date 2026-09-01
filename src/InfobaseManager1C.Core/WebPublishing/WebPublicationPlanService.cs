using System.Text.RegularExpressions;

namespace InfobaseManager1C.Core.WebPublishing;

public sealed partial class WebPublicationPlanService
{
    public WebPublicationPlan Build(
        IReadOnlyList<IisWebPublication> publications,
        IReadOnlyList<IisApplicationPoolInfo> pools,
        OneCPlatformInstallation? targetPlatform,
        IReadOnlyList<IisSiteInfo>? sites = null)
    {
        ArgumentNullException.ThrowIfNull(publications);
        ArgumentNullException.ThrowIfNull(pools);

        var globalIssues = new List<WebPublicationIssue>();
        if (targetPlatform is null)
        {
            globalIssues.Add(Error("PlatformNotSelected", "Не выбрана целевая платформа 1С."));
        }
        else if (!File.Exists(targetPlatform.WebinstPath))
        {
            globalIssues.Add(Error("WebinstMissing", $"webinst.exe не найден: {targetPlatform.WebinstPath}"));
        }

        if (publications.Count == 0)
        {
            globalIssues.Add(Error("NoPublications", "Не выбраны публикации для операции."));
        }

        foreach (var duplicate in publications
                     .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            globalIssues.Add(Error("DuplicatePublication", $"Имя публикации повторяется: {duplicate.Key}."));
        }

        var items = publications.Select(publication => new WebPublicationPlanItem(
                publication,
                targetPlatform,
                ValidatePublication(publication, pools, sites, targetPlatform)))
            .ToList();
        return new WebPublicationPlan(targetPlatform, items, globalIssues);
    }

    private static List<WebPublicationIssue> ValidatePublication(
        IisWebPublication publication,
        IReadOnlyList<IisApplicationPoolInfo> pools,
        IReadOnlyList<IisSiteInfo>? sites,
        OneCPlatformInstallation? targetPlatform)
    {
        var issues = new List<WebPublicationIssue>();
        if (!PublicationNameRegex().IsMatch(publication.Name))
        {
            issues.Add(Error("InvalidName", $"Недопустимое имя публикации: '{publication.Name}'."));
        }

        if (publication.ContainsForbiddenSecret ||
            WebPublicationSecurity.ContainsForbiddenSecret(publication.ConnectionString))
        {
            issues.Add(Error("SecretInConnection", "Строка подключения содержит пользователя или пароль."));
        }
        else if (!IsValidConnectionString(publication.ConnectionString))
        {
            issues.Add(Error("InvalidConnection", "Не задана корректная серверная или файловая строка подключения."));
        }
        else if (IsExampleConnectionString(publication.ConnectionString))
        {
            issues.Add(Error(
                "ExampleConnection",
                "Указано демонстрационное подключение из примера. Замените адрес сервера или путь к базе на рабочий."));
        }
        else if (TryGetConnectionValue(publication.ConnectionString, "File", out var filePath) &&
                 !Directory.Exists(filePath))
        {
            issues.Add(Error("InfobaseDirectoryMissing", $"Каталог файловой информационной базы не найден: {filePath}"));
        }

        if (publication.IsExisting)
        {
            if (!Directory.Exists(publication.Directory))
            {
                issues.Add(Error("DirectoryMissing", $"Каталог не найден: {publication.Directory}"));
            }

            if (!File.Exists(publication.DescriptorPath))
            {
                issues.Add(Error("DescriptorMissing", $"default.vrd не найден: {publication.DescriptorPath}"));
            }
        }
        else
        {
            if (!string.Equals(publication.SiteName, "Default Web Site", StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(Error("UnsupportedNewSite", "Новые публикации в этой версии создаются только в Default Web Site."));
            }

            try
            {
                _ = Path.GetFullPath(publication.Directory);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                issues.Add(Error("InvalidDirectory", "Указан некорректный каталог новой публикации."));
            }
        }

        if (!string.IsNullOrWhiteSpace(publication.HealthCheckUrl) &&
            (!Uri.TryCreate(publication.HealthCheckUrl, UriKind.Absolute, out var healthUri) ||
             healthUri.Scheme is not ("http" or "https")))
        {
            issues.Add(Error("InvalidHealthUrl", "URL проверки должен использовать http или https."));
        }

        var pool = pools.FirstOrDefault(item =>
            string.Equals(item.Name, publication.ApplicationPool, StringComparison.OrdinalIgnoreCase));
        if (pool is null)
        {
            issues.Add(Error("PoolMissing", $"Пул IIS не найден: {publication.ApplicationPool}."));
        }
        else
        {
            if (!string.Equals(pool.State, "Started", StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(Error("PoolStopped", $"Пул '{pool.Name}' не запущен."));
            }

            if (targetPlatform is not null && pool.Architecture != targetPlatform.Architecture)
            {
                issues.Add(Error(
                    "ArchitectureMismatch",
                    $"Пул '{pool.Name}' имеет разрядность {ArchitectureLabel(pool.Architecture)}, а целевая платформа — {ArchitectureLabel(targetPlatform.Architecture)}."));
            }
        }

        if (sites is not null)
        {
            var site = sites.FirstOrDefault(item =>
                string.Equals(item.Name, publication.SiteName, StringComparison.OrdinalIgnoreCase));
            if (site is null)
            {
                issues.Add(Error("SiteMissing", $"Сайт IIS не найден: {publication.SiteName}."));
            }
            else if (!string.Equals(site.State, "Started", StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(Error("SiteStopped", $"Сайт IIS '{site.Name}' не запущен."));
            }

            if (!publication.IsExisting && site is not null &&
                (string.IsNullOrWhiteSpace(site.PhysicalPath) ||
                 !WebPublicationPathGuard.IsPathWithin(publication.Directory, site.PhysicalPath)))
            {
                issues.Add(Error("DirectoryOutsideSite", $"Каталог новой публикации должен находиться внутри корня сайта: {site.PhysicalPath}."));
            }
            else if (!publication.IsExisting && site is not null)
            {
                try
                {
                    WebPublicationPathGuard.EnsureSafePathWithin(
                        publication.Directory,
                        site.PhysicalPath,
                        "Путь новой веб-публикации");
                }
                catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
                {
                    issues.Add(Error("UnsafeDirectory", exception.Message));
                }
            }
        }
        if (publication.IsExisting && targetPlatform is not null &&
            string.Equals(publication.CurrentPlatformVersion, targetPlatform.Version, StringComparison.OrdinalIgnoreCase) &&
            publication.CurrentArchitecture == targetPlatform.Architecture)
        {
            issues.Add(new WebPublicationIssue(
                WebPublicationIssueSeverity.Information,
                "AlreadyTargetVersion",
                "Публикация уже использует выбранную версию платформы; повторная публикация допустима."));
        }

        return issues;
    }

    private static bool IsValidConnectionString(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var parts in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                     .Select(part => part.Split('=', 2))
                     .Where(parts => parts.Length == 2))
        {
            keys[parts[0].Trim()] = parts[1].Trim().Trim('"');
        }
        return (keys.ContainsKey("Srvr") && keys.ContainsKey("Ref") &&
                !string.IsNullOrWhiteSpace(keys["Srvr"]) && !string.IsNullOrWhiteSpace(keys["Ref"])) ||
               (keys.TryGetValue("File", out var file) && !string.IsNullOrWhiteSpace(file));
    }

    private static bool IsExampleConnectionString(string value) =>
        value.Contains("server.example.local", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("example.local", StringComparison.OrdinalIgnoreCase);

    private static bool TryGetConnectionValue(string value, string key, out string result)
    {
        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pieces = part.Split('=', 2);
            if (pieces.Length == 2 && string.Equals(pieces[0].Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                result = pieces[1].Trim().Trim('"');
                return !string.IsNullOrWhiteSpace(result);
            }
        }

        result = string.Empty;
        return false;
    }

    private static string ArchitectureLabel(OneCPlatformArchitecture architecture) =>
        architecture == OneCPlatformArchitecture.X86 ? "x86" : "x64";

    private static WebPublicationIssue Error(string code, string message) =>
        new(WebPublicationIssueSeverity.Error, code, message);

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex PublicationNameRegex();
}
