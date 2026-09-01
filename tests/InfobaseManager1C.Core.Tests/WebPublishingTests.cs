using InfobaseManager1C.Core.WebPublishing;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class WebPublishingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"InfobaseManager1C.WebPublishing.{Guid.NewGuid():N}");

    [Theory]
    [InlineData("File=\"C:\\Users\\nikita\\Documents\\test\";", "File=C:\\Users\\nikita\\Documents\\test;")]
    [InlineData("Srvr=ss2;Ref=acc_kzvs_zao;", " Ref = \"ACC_KZVS_ZAO\" ; Srvr = \"SS2\" ;")]
    public void ConnectionComparison_IgnoresQuotesFormattingAndCase(string first, string second)
    {
        Assert.True(WebPublicationSecurity.RefersToSameInfobase(first, second));
    }

    [Fact]
    public void ConnectionComparison_DoesNotMatchDifferentInfobases()
    {
        Assert.False(WebPublicationSecurity.RefersToSameInfobase(
            "File=C:\\Users\\nikita\\Documents\\test;",
            "Srvr=ss2;Ref=acc_kzvs_zao;"));
    }

    [Fact]
    public void PlatformDiscovery_FindsBothArchitecturesAndSortsNewestFirst()
    {
        var x64Root = Directory.CreateDirectory(Path.Combine(_root, "x64"));
        var x86Root = Directory.CreateDirectory(Path.Combine(_root, "x86"));
        CreateWebinst(x64Root.FullName, "8.3.27.1606");
        CreateWebinst(x86Root.FullName, "8.3.28.1000");

        var result = new OneCPlatformDiscoveryService().Discover([
            (x64Root.FullName, OneCPlatformArchitecture.X64),
            (x86Root.FullName, OneCPlatformArchitecture.X86)
        ]);

        Assert.Equal(2, result.Count);
        Assert.Equal("8.3.28.1000", result[0].Version);
        Assert.Equal(OneCPlatformArchitecture.X86, result[0].Architecture);
        Assert.EndsWith(Path.Combine("bin", "webinst.exe"), result[0].WebinstPath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void IisDiscovery_ParseFindsOneCPublicationAndConnection()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_root, "www", "test")).FullName;
        File.WriteAllText(Path.Combine(directory, "web.config"),
            "<configuration><system.webServer><handlers><add name=\"1C\" scriptProcessor=\"C:\\Program Files\\1cv8\\8.3.27.1606\\bin\\wsisapi.dll\" /></handlers></system.webServer></configuration>");
        File.WriteAllText(Path.Combine(directory, "default.vrd"), "<point base=\"test\" ib=\"Srvr=srv;Ref=base;\" />");
        var applications = "<appcmd><APP APP.NAME=\"Default Web Site/test\" SITE.NAME=\"Default Web Site\" path=\"/test\" APPPOOL.NAME=\"OneC64\" /></appcmd>";
        var siteRoot = Directory.GetParent(directory)!.FullName;
        var virtualDirectories = $"<appcmd>" +
                                 $"<VDIR APP.NAME=\"Default Web Site/\" path=\"/\" physicalPath=\"{EscapeXml(siteRoot)}\" />" +
                                 $"<VDIR APP.NAME=\"Default Web Site/test\" path=\"/\" physicalPath=\"{EscapeXml(directory)}\" />" +
                                 "</appcmd>";
        var sites = "<appcmd><SITE SITE.NAME=\"Default Web Site\" bindings=\"http/*:80:\" state=\"Started\" /></appcmd>";

        var result = new IisWebPublicationDiscoveryService().Parse(
            applications,
            virtualDirectories,
            sites,
            [new IisApplicationPoolInfo("OneC64", OneCPlatformArchitecture.X64, "Started")]);

        var publication = Assert.Single(result.Publications);
        Assert.Equal("test", publication.Name);
        Assert.Equal("Srvr=srv;Ref=base;", publication.ConnectionString);
        Assert.Equal("OneC64", publication.ApplicationPool);
        Assert.Equal("http://localhost/test/", publication.HealthCheckUrl);
        Assert.False(publication.ContainsForbiddenSecret);
        Assert.Equal(siteRoot, Assert.Single(result.Sites).PhysicalPath);
    }

    [Fact]
    public void PlanRejectsArchitectureMismatchAndCredentials()
    {
        var webinst = CreateWebinst(Directory.CreateDirectory(Path.Combine(_root, "platform")).FullName, "8.3.27.1606");
        var target = new OneCPlatformInstallation("8.3.27.1606", OneCPlatformArchitecture.X86, webinst);
        var publication = new IisWebPublication(
            "test", string.Empty, "Default Web Site", "/test", Path.Combine(_root, "www", "test"),
            "Srvr=srv;Ref=base;Usr=admin;Pwd=secret;", string.Empty, "http://localhost/test/", "OneC64",
            string.Empty, OneCPlatformArchitecture.X86, string.Empty, false, true);

        var plan = new WebPublicationPlanService().Build(
            [publication],
            [new IisApplicationPoolInfo("OneC64", OneCPlatformArchitecture.X64, "Started")],
            target);

        Assert.False(plan.CanApply);
        Assert.Contains(plan.Items[0].Issues, issue => issue.Code == "SecretInConnection");
        Assert.Contains(plan.Items[0].Issues, issue => issue.Code == "ArchitectureMismatch");
    }

    [Fact]
    public void PlanRejectsExampleServerConnectionBeforePublishing()
    {
        var webinst = CreateWebinst(Directory.CreateDirectory(Path.Combine(_root, "platform-example")).FullName, "8.3.27.1936");
        var target = new OneCPlatformInstallation("8.3.27.1936", OneCPlatformArchitecture.X64, webinst);
        var publication = new IisWebPublication(
            "demo", string.Empty, "Default Web Site", "/demo", Path.Combine(_root, "site", "demo"),
            "Srvr=server.example.local;Ref=demo;", string.Empty, "http://localhost/demo/", "OneC64",
            string.Empty, OneCPlatformArchitecture.X64, string.Empty, false, false);
        var siteRoot = Directory.CreateDirectory(Path.Combine(_root, "site")).FullName;

        var plan = new WebPublicationPlanService().Build(
            [publication],
            [new IisApplicationPoolInfo("OneC64", OneCPlatformArchitecture.X64, "Started")],
            target,
            [new IisSiteInfo("Default Web Site", "http/*:80:", "Started", siteRoot)]);

        Assert.False(plan.CanApply);
        Assert.Contains(plan.Items[0].Issues, issue => issue.Code == "ExampleConnection");
    }

    [Theory]
    [InlineData("http://localhost/test/", true)]
    [InlineData("http://intranet.example.local/test/", true)]
    [InlineData("http://other.example.local/test/", false)]
    [InlineData("http://intranet.example.local/another/", false)]
    [InlineData("https://intranet.example.local/test/", false)]
    public void HealthUrl_IsLimitedToIisBindingAndApplication(string url, bool expected)
    {
        var site = new IisSiteInfo(
            "Default Web Site",
            "http/*:80:intranet.example.local",
            "Started",
            Path.Combine(_root, "site"));

        Assert.Equal(expected, WebPublicationSecurity.IsTrustedHealthUrl(url, site, "/test"));
    }

    [Fact]
    public async Task Execution_UsesIndividualPlatformForEachPublication()
    {
        var firstWebinst = CreateWebinst(Directory.CreateDirectory(Path.Combine(_root, "platform-a")).FullName, "8.3.27.1936");
        var secondWebinst = CreateWebinst(Directory.CreateDirectory(Path.Combine(_root, "platform-b")).FullName, "8.3.27.2214");
        var runner = new RecordingCommandRunner();
        var operations = new[]
        {
            CreatePublishOperation("first", firstWebinst, "8.3.27.1936"),
            CreatePublishOperation("second", secondWebinst, "8.3.27.2214")
        };
        var service = new WebPublicationExecutionService(runner, Path.Combine(_root, "appcmd.exe"));

        var result = await service.ExecuteAsync(new WebPublicationExecutionRequest(
            1,
            operations,
            Path.Combine(_root, "backups"),
            false));

        Assert.True(result.Success);
        Assert.Contains(runner.Commands, command => string.Equals(command.FileName, firstWebinst, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(runner.Commands, command => string.Equals(command.FileName, secondWebinst, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Execution_DeleteBacksUpDescriptorAndDeletesExactIisApplication()
    {
        var publicationDirectory = Directory.CreateDirectory(Path.Combine(_root, "site", "obsolete")).FullName;
        var descriptor = Path.Combine(publicationDirectory, "default.vrd");
        File.WriteAllText(descriptor, "<point base=\"obsolete\" ib=\"File=C:\\Base;\" />");
        var publication = new IisWebPublication(
            "obsolete", "Default Web Site/obsolete", "Default Web Site", "/obsolete", publicationDirectory,
            "File=C:\\Base;Usr=admin;Pwd=secret;", descriptor, "http://localhost/obsolete/", "OneC64", "8.3.27.2214",
            OneCPlatformArchitecture.X64, string.Empty, true, true);
        var runner = new RecordingCommandRunner();
        var service = new WebPublicationExecutionService(runner, Path.Combine(_root, "appcmd.exe"));

        var result = await service.ExecuteAsync(new WebPublicationExecutionRequest(
            1,
            [new WebPublicationOperation(
                WebPublicationOperationKind.Delete,
                null,
                publication)],
            Path.Combine(_root, "delete-backups"),
            false));

        Assert.True(result.Success);
        Assert.True(File.Exists(Path.Combine(result.BackupDirectory, "obsolete-default.vrd")));
        var manifest = File.ReadAllText(Path.Combine(result.BackupDirectory, "manifest.json"));
        Assert.DoesNotContain("Usr=admin", manifest, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", manifest, StringComparison.OrdinalIgnoreCase);
        var delete = Assert.Single(runner.Commands.Where(command => command.Arguments.Contains("delete") && command.Arguments.Contains("app")));
        Assert.Equal("Default Web Site/obsolete", delete.Arguments[^1]);
    }

    [Fact]
    public async Task Execution_RejectsMoreThanTwentyOperations()
    {
        var webinst = CreateWebinst(
            Directory.CreateDirectory(Path.Combine(_root, "platform-limit")).FullName,
            "8.3.27.2214");
        var operations = Enumerable.Range(1, 21)
            .Select(index => CreatePublishOperation($"publication-{index}", webinst, "8.3.27.2214"))
            .ToList();
        var service = new WebPublicationExecutionService(new RecordingCommandRunner(), Path.Combine(_root, "appcmd.exe"));

        await Assert.ThrowsAsync<InvalidDataException>(() => service.ExecuteAsync(new WebPublicationExecutionRequest(
            1,
            operations,
            Path.Combine(_root, "limit-backups"),
            false)));
    }

    [Fact]
    public async Task Execution_RejectsDuplicatePublicationNames()
    {
        var webinst = CreateWebinst(
            Directory.CreateDirectory(Path.Combine(_root, "platform-duplicate")).FullName,
            "8.3.27.2214");
        var operations = new[]
        {
            CreatePublishOperation("duplicate", webinst, "8.3.27.2214"),
            CreatePublishOperation("duplicate", webinst, "8.3.27.2214")
        };
        var service = new WebPublicationExecutionService(new RecordingCommandRunner(), Path.Combine(_root, "appcmd.exe"));

        await Assert.ThrowsAsync<InvalidDataException>(() => service.ExecuteAsync(new WebPublicationExecutionRequest(
            1,
            operations,
            Path.Combine(_root, "duplicate-backups"),
            false)));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string CreateWebinst(string root, string version)
    {
        var bin = Directory.CreateDirectory(Path.Combine(root, version, "bin"));
        var path = Path.Combine(bin.FullName, "webinst.exe");
        File.WriteAllText(path, string.Empty);
        return path;
    }

    private static string EscapeXml(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

    private WebPublicationOperation CreatePublishOperation(string name, string webinstPath, string version)
    {
        var directory = Path.Combine(_root, "publish", name);
        return new WebPublicationOperation(
            WebPublicationOperationKind.Publish,
            new OneCPlatformInstallation(version, OneCPlatformArchitecture.X64, webinstPath),
            new IisWebPublication(
                name, string.Empty, "Default Web Site", $"/{name}", directory, $"File={Path.Combine(_root, "base", name)};",
                string.Empty, string.Empty, "OneC64", string.Empty, OneCPlatformArchitecture.X64, string.Empty, false, false));
    }

    private sealed class RecordingCommandRunner : INativeCommandRunner
    {
        public List<(string FileName, IReadOnlyList<string> Arguments)> Commands { get; } = [];

        public Task<NativeCommandResult> RunAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken = default)
        {
            Commands.Add((fileName, arguments.ToList()));
            var directoryIndex = arguments.ToList().FindIndex(argument => argument == "-dir");
            if (arguments.Contains("-publish") && directoryIndex >= 0 && directoryIndex + 1 < arguments.Count)
            {
                Directory.CreateDirectory(arguments[directoryIndex + 1]);
                File.WriteAllText(Path.Combine(arguments[directoryIndex + 1], "default.vrd"), "<point />");
            }

            return Task.FromResult(new NativeCommandResult(0, string.Empty, string.Empty));
        }
    }
}
