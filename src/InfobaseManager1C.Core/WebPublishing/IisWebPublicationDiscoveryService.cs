using System.Xml.Linq;

namespace InfobaseManager1C.Core.WebPublishing;

public sealed class IisWebPublicationDiscoveryService
{
    private readonly INativeCommandRunner _commandRunner;
    private readonly string _appCmdPath;

    public IisWebPublicationDiscoveryService(
        INativeCommandRunner? commandRunner = null,
        string? appCmdPath = null)
    {
        _commandRunner = commandRunner ?? new NativeCommandRunner();
        _appCmdPath = appCmdPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32",
            "inetsrv",
            "appcmd.exe");
    }

    public async Task<IisWebPublicationSnapshot> DiscoverAsync(
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Веб-публикации поддерживаются только в Windows с IIS.");
        }

        if (!File.Exists(_appCmdPath))
        {
            throw new FileNotFoundException("IIS или appcmd.exe не найден.", _appCmdPath);
        }

        var applicationsXml = await ReadXmlAsync(["list", "app", "/xml"], cancellationToken);
        var virtualDirectoriesXml = await ReadXmlAsync(["list", "vdir", "/xml"], cancellationToken);
        var sitesXml = await ReadXmlAsync(["list", "site", "/xml"], cancellationToken);
        var applicationPoolsXml = await ReadXmlAsync(["list", "apppool", "/xml"], cancellationToken);
        var preliminary = Parse(applicationsXml, virtualDirectoriesXml, sitesXml, []);
        var pools = new List<IisApplicationPoolInfo>();
        var poolNames = XDocument.Parse(applicationPoolsXml).Root?.Elements("APPPOOL")
                            .Select(pool => Attribute(pool, "APPPOOL.NAME"))
                            .Where(name => !string.IsNullOrWhiteSpace(name))
                            .ToList() ?? [];
        foreach (var poolName in poolNames
                     .Concat(preliminary.Publications.Select(publication => publication.ApplicationPool))
                     .Where(name => !string.IsNullOrWhiteSpace(name))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            pools.Add(await ReadPoolAsync(poolName, cancellationToken));
        }

        return Parse(applicationsXml, virtualDirectoriesXml, sitesXml, pools);
    }

    public IisWebPublicationSnapshot Parse(
        string applicationsXml,
        string virtualDirectoriesXml,
        string sitesXml,
        IReadOnlyList<IisApplicationPoolInfo> pools)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationsXml);
        ArgumentException.ThrowIfNullOrWhiteSpace(virtualDirectoriesXml);
        ArgumentException.ThrowIfNullOrWhiteSpace(sitesXml);
        ArgumentNullException.ThrowIfNull(pools);

        var applications = XDocument.Parse(applicationsXml).Root?.Elements("APP").ToList() ?? [];
        var vdirs = XDocument.Parse(virtualDirectoriesXml).Root?.Elements("VDIR").ToList() ?? [];
        var siteElements = XDocument.Parse(sitesXml).Root?.Elements("SITE").ToList() ?? [];
        var sites = siteElements.Select(site => new IisSiteInfo(
                Attribute(site, "SITE.NAME"),
                Attribute(site, "bindings"),
                Attribute(site, "state"),
                GetSitePhysicalPath(vdirs, Attribute(site, "SITE.NAME"))))
            .ToList();
        var warnings = new List<string>();
        var publications = new List<IisWebPublication>();

        foreach (var application in applications)
        {
            var applicationName = Attribute(application, "APP.NAME");
            var vdir = vdirs.FirstOrDefault(item =>
                string.Equals(Attribute(item, "APP.NAME"), applicationName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Attribute(item, "path"), "/", StringComparison.Ordinal));
            if (vdir is null)
            {
                continue;
            }

            var directory = Environment.ExpandEnvironmentVariables(Attribute(vdir, "physicalPath"));
            var webConfigPath = Path.Combine(directory, "web.config");
            var descriptorPath = Path.Combine(directory, "default.vrd");
            if (!Directory.Exists(directory) || !File.Exists(webConfigPath) || !File.Exists(descriptorPath))
            {
                continue;
            }

            try
            {
                var webConfig = XDocument.Load(webConfigPath, LoadOptions.PreserveWhitespace);
                var handler = webConfig.Descendants()
                    .FirstOrDefault(element =>
                        element.Name.LocalName == "add" &&
                        Attribute(element, "scriptProcessor").EndsWith(
                            "\\wsisapi.dll",
                            StringComparison.OrdinalIgnoreCase));
                if (handler is null)
                {
                    continue;
                }

                var wsisapiPath = Environment.ExpandEnvironmentVariables(Attribute(handler, "scriptProcessor"));
                var descriptor = XDocument.Load(descriptorPath, LoadOptions.PreserveWhitespace);
                var root = descriptor.Root ?? throw new InvalidDataException("default.vrd не содержит корневого элемента.");
                var connectionString = Attribute(root, "ib");
                var baseName = Attribute(root, "base").Trim('/');
                var applicationPath = Attribute(application, "path");
                var publicationName = string.IsNullOrWhiteSpace(baseName)
                    ? applicationPath.Trim('/')
                    : baseName;
                if (publicationName.Contains('/'))
                {
                    publicationName = publicationName.Split('/').Last();
                }

                var siteName = Attribute(application, "SITE.NAME");
                var site = sites.FirstOrDefault(item =>
                    string.Equals(item.Name, siteName, StringComparison.OrdinalIgnoreCase));
                publications.Add(new IisWebPublication(
                    publicationName,
                    applicationName,
                    siteName,
                    applicationPath,
                    Path.GetFullPath(directory),
                    WebPublicationSecurity.ContainsForbiddenSecret(connectionString) ? string.Empty : connectionString,
                    Path.GetFullPath(descriptorPath),
                    BuildHealthUrl(site?.Bindings ?? string.Empty, applicationPath),
                    Attribute(application, "APPPOOL.NAME"),
                    GetPlatformVersion(wsisapiPath),
                    GetArchitecture(wsisapiPath),
                    wsisapiPath,
                    true,
                    WebPublicationSecurity.ContainsForbiddenSecret(connectionString)));
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException)
            {
                warnings.Add($"Приложение '{applicationName}' пропущено: {exception.Message}");
            }
        }

        return new IisWebPublicationSnapshot(publications, pools, sites, warnings);
    }

    private async Task<string> ReadXmlAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var result = await _commandRunner.RunAsync(_appCmdPath, arguments, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"IIS не вернул конфигурацию: {result.StandardError}{result.StandardOutput}".Trim());
        }

        return result.StandardOutput;
    }

    private async Task<IisApplicationPoolInfo> ReadPoolAsync(
        string poolName,
        CancellationToken cancellationToken)
    {
        var state = await ReadTextAsync(["list", "apppool", poolName, "/text:state"], cancellationToken);
        var enable32Bit = await ReadTextAsync(
            ["list", "apppool", poolName, "/text:enable32BitAppOnWin64"],
            cancellationToken);
        return new IisApplicationPoolInfo(
            poolName,
            bool.TryParse(enable32Bit.Trim(), out var enabled) && enabled
                ? OneCPlatformArchitecture.X86
                : OneCPlatformArchitecture.X64,
            state.Trim());
    }

    private async Task<string> ReadTextAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var result = await _commandRunner.RunAsync(_appCmdPath, arguments, cancellationToken);
        return result.ExitCode == 0 ? result.StandardOutput : string.Empty;
    }

    private static string Attribute(XElement element, string name) =>
        element.Attribute(name)?.Value ?? string.Empty;

    private static string GetSitePhysicalPath(IReadOnlyList<XElement> virtualDirectories, string siteName)
    {
        var root = virtualDirectories.FirstOrDefault(item =>
            string.Equals(Attribute(item, "APP.NAME").TrimEnd('/'), siteName.TrimEnd('/'), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Attribute(item, "path"), "/", StringComparison.Ordinal));
        var physicalPath = root is null
            ? string.Empty
            : Environment.ExpandEnvironmentVariables(Attribute(root, "physicalPath"));
        return string.IsNullOrWhiteSpace(physicalPath) ? string.Empty : Path.GetFullPath(physicalPath);
    }

    private static OneCPlatformArchitecture GetArchitecture(string wsisapiPath) =>
        wsisapiPath.Contains("\\Program Files (x86)\\", StringComparison.OrdinalIgnoreCase)
            ? OneCPlatformArchitecture.X86
            : OneCPlatformArchitecture.X64;

    private static string GetPlatformVersion(string wsisapiPath)
    {
        var binDirectory = Path.GetDirectoryName(wsisapiPath);
        var versionDirectory = string.IsNullOrWhiteSpace(binDirectory)
            ? null
            : Directory.GetParent(binDirectory);
        return versionDirectory?.Name ?? string.Empty;
    }

    private static string BuildHealthUrl(string bindings, string applicationPath)
    {
        foreach (var binding in bindings.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!binding.StartsWith("http/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var bindingInformation = binding[5..];
            var parts = bindingInformation.Split(':');
            if (parts.Length < 3 || !int.TryParse(parts[1], out var port))
            {
                continue;
            }

            var host = string.IsNullOrWhiteSpace(parts[2]) || parts[2] == "*" ? "localhost" : parts[2];
            var portPart = port == 80 ? string.Empty : $":{port}";
            var path = applicationPath == "/" ? string.Empty : applicationPath.TrimEnd('/');
            return $"http://{host}{portPart}{path}/";
        }

        return string.Empty;
    }
}
