using InfobaseManager1C.Core.Domain;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class IbasesDomainTests
{
    private readonly IbasesTextMutationService _mutations = new();

    [Fact]
    public void ChangeServer_ChangesAllMatchingRefsAndPreservesOtherParameters()
    {
        const string content =
            "[Первая]\r\n" +
            "Connect=Srvr=\"old-1\";Ref=\"sales\";ID=\"one\";\r\n" +
            "Unknown=Keep\r\n" +
            "[Вторая]\r\n" +
            "Connect=Ref=\"SALES\";Locale=ru_RU;Srvr=\"old-2\";\r\n" +
            "[Чужая]\r\n" +
            "Connect=Srvr=\"untouched\";Ref=\"other\";\r\n";

        var result = _mutations.ChangeServer(content, "sales", "new-server");

        Assert.Equal(2, result.FoundCount);
        Assert.Equal(2, result.ChangedCount);
        Assert.Contains("Srvr=\"new-server\";Ref=\"sales\";ID=\"one\";", result.Content, StringComparison.Ordinal);
        Assert.Contains("Ref=\"SALES\";Locale=ru_RU;Srvr=\"new-server\";", result.Content, StringComparison.Ordinal);
        Assert.Contains("Unknown=Keep", result.Content, StringComparison.Ordinal);
        Assert.Contains("Srvr=\"untouched\";Ref=\"other\";", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void ChangeServer_WhenAlreadyCorrect_DoesNotRewriteContent()
    {
        const string content = "[База]\n  Connect = Srvr=\"server\"; Ref = \"ref\"; Custom=1;\n";

        var result = _mutations.ChangeServer(content, "ref", "SERVER");

        Assert.True(result.WasFound);
        Assert.False(result.HasChanges);
        Assert.Equal(content, result.Content);
    }

    [Fact]
    public void ChangeServer_DoesNotTreatRefAsRegex()
    {
        const string content =
            "[A]\nConnect=Srvr=\"old\";Ref=\"base.1\";\n" +
            "[B]\nConnect=Srvr=\"stay\";Ref=\"baseX1\";\n";

        var result = _mutations.ChangeServer(content, "base.1", "new");

        Assert.Contains("Srvr=\"new\";Ref=\"base.1\";", result.Content, StringComparison.Ordinal);
        Assert.Contains("Srvr=\"stay\";Ref=\"baseX1\";", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void ChangeServer_RejectsEmptyArgumentsAndIgnoresIncompleteConnections()
    {
        Assert.Throws<ArgumentException>(() => _mutations.ChangeServer("", "", "server"));
        Assert.Throws<ArgumentException>(() => _mutations.ChangeServer("", "reference", ""));

        const string content =
            "[NoRef]\nConnect=Srvr=\"old\";\n" +
            "[NoServer]\nConnect=Ref=\"target\";\n" +
            "[Complete]\nConnect=Srvr=\"old\";Ref=\"target\";\n";

        var result = _mutations.ChangeServer(content, "target", "new");

        Assert.Equal(1, result.FoundCount);
        Assert.Equal(1, result.ChangedCount);
        Assert.Contains("Connect=Srvr=\"old\";", result.Content, StringComparison.Ordinal);
        Assert.Contains("Connect=Ref=\"target\";", result.Content, StringComparison.Ordinal);
        Assert.Contains("Connect=Srvr=\"new\";Ref=\"target\";", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void GetServers_ReturnsOnlyCompleteCaseInsensitiveReferenceMatches()
    {
        const string content =
            "[First]\nconnect=srvr=\"server-1\";ref=\"TARGET\";\n" +
            "[NoRef]\nConnect=Srvr=\"ignored-1\";\n" +
            "[NoServer]\nConnect=Ref=\"target\";\n" +
            "[Other]\nConnect=Srvr=\"ignored-2\";Ref=\"other\";\n" +
            "[Second]\nConnect=Ref=\"target\";Srvr=\"server-2\";\n";

        var servers = _mutations.GetServers(content, " target ");

        Assert.Equal(new[] { "server-1", "server-2" }, servers);
    }

    [Fact]
    public void ServerDeletionIdentity_UsesRefEvenWhenServerChanged()
    {
        var selected = Identity(InfobaseConnectionKind.Server, server: "old", reference: "Sales");
        var current = Identity(InfobaseConnectionKind.Server, server: "new", reference: "sales");

        Assert.True(InfobaseIdentityComparer.IsSameLogicalBase(selected, current));
        Assert.False(InfobaseIdentityComparer.AreEquivalent(selected, current));
    }

    [Fact]
    public void FileDeletionIdentity_NormalizesSlashAndTrailingSeparator()
    {
        var selected = Identity(InfobaseConnectionKind.File, connection: @"C:\Bases\Sales\");
        var current = Identity(InfobaseConnectionKind.File, connection: "c:/bases/sales");

        Assert.True(InfobaseIdentityComparer.IsSameLogicalBase(selected, current));
        Assert.True(InfobaseIdentityComparer.AreEquivalent(selected, current));
    }

    [Fact]
    public void WebDeletionIdentity_NormalizesHostDefaultPortAndTrailingSlash()
    {
        var selected = Identity(InfobaseConnectionKind.Web, connection: "HTTPS://Example.COM:443/one/");
        var current = Identity(InfobaseConnectionKind.Web, connection: "https://example.com/one");

        Assert.True(InfobaseIdentityComparer.IsSameLogicalBase(selected, current));
        Assert.True(InfobaseIdentityComparer.AreEquivalent(selected, current));
    }

    [Fact]
    public void OtherSections_AreNeverLogicalMatchesForDeletion()
    {
        var selected = Identity(InfobaseConnectionKind.Other, body: "Custom=1");
        var different = Identity(InfobaseConnectionKind.Other, body: "Custom=2");

        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(selected, different));
        Assert.False(InfobaseIdentityComparer.AreEquivalent(selected, different));
    }

    [Fact]
    public void LogicalIdentity_RequiresSameKindAndNonEmptyIdentifiers()
    {
        var emptyServer = Identity(InfobaseConnectionKind.Server);
        var emptyFile = Identity(InfobaseConnectionKind.File);
        var emptyWeb = Identity(InfobaseConnectionKind.Web);

        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(emptyServer, emptyServer));
        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(emptyFile, emptyFile));
        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(emptyWeb, emptyWeb));
        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(
            Identity(InfobaseConnectionKind.Server, reference: "same"),
            Identity(InfobaseConnectionKind.File, connection: "same")));
        Assert.False(InfobaseIdentityComparer.AreEquivalent(
            Identity(InfobaseConnectionKind.Server, server: "same", reference: "same"),
            Identity(InfobaseConnectionKind.File, connection: "same")));
        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(
            Identity(InfobaseConnectionKind.Server, reference: "present"),
            Identity(InfobaseConnectionKind.Server)));
        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(
            Identity(InfobaseConnectionKind.File, connection: "C:\\Base"),
            Identity(InfobaseConnectionKind.File)));
        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(
            Identity(InfobaseConnectionKind.Web, connection: "https://example.test/base"),
            Identity(InfobaseConnectionKind.Web)));
        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(
            Identity(InfobaseConnectionKind.Server),
            Identity(InfobaseConnectionKind.Server, reference: "present")));
        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(
            Identity(InfobaseConnectionKind.File),
            Identity(InfobaseConnectionKind.File, connection: "C:\\Base")));
        Assert.False(InfobaseIdentityComparer.IsSameLogicalBase(
            Identity(InfobaseConnectionKind.Web),
            Identity(InfobaseConnectionKind.Web, connection: "https://example.test/base")));
    }

    [Fact]
    public void FileIdentity_DoesNotCollapseDriveRootIntoDriveRelativePath()
    {
        var root = Identity(InfobaseConnectionKind.File, connection: @"C:\");
        var driveRelative = Identity(InfobaseConnectionKind.File, connection: "C:");

        Assert.False(InfobaseIdentityComparer.AreEquivalent(root, driveRelative));
    }

    [Theory]
    [InlineData("http://example.test:80/base", "http://example.test/base", true)]
    [InlineData("https://example.test:443/base", "https://example.test/base", true)]
    [InlineData("http://example.test:81/base", "http://example.test/base", false)]
    [InlineData("https://example.test:444/base", "https://example.test/base", false)]
    [InlineData("HTTPS://EXAMPLE.TEST:443/base#section", "https://example.test/base", true)]
    [InlineData("not-a-url/", "not-a-url", true)]
    public void WebIdentity_NormalizesOnlyDefaultPortsAndTrailingSlash(
        string left,
        string right,
        bool expected)
    {
        var first = Identity(InfobaseConnectionKind.Web, connection: left);
        var second = Identity(InfobaseConnectionKind.Web, connection: right);

        Assert.Equal(expected, InfobaseIdentityComparer.AreEquivalent(first, second));
    }

    [Fact]
    public void FindRemovalIndexes_RemovesEveryMatchingDuplicateAndKeepsOtherRefs()
    {
        var service = new InfobaseCollectionMutationService();
        var current = new[]
        {
            Identity(InfobaseConnectionKind.Server, server: "old", reference: "sales"),
            Identity(InfobaseConnectionKind.Server, server: "new", reference: "sales"),
            Identity(InfobaseConnectionKind.Server, server: "old", reference: "accounting")
        };
        var selected = new[]
        {
            Identity(InfobaseConnectionKind.Server, server: "template", reference: "SALES")
        };

        var indexes = service.FindRemovalIndexes(current, selected);

        Assert.Equal(new[] { 0, 1 }, indexes);
    }

    [Fact]
    public void FindRemovalIndexes_MatchesAnySelectedBaseAndHandlesEmptyLists()
    {
        var service = new InfobaseCollectionMutationService();
        var sales = Identity(InfobaseConnectionKind.Server, server: "server", reference: "sales");
        var accounting = Identity(InfobaseConnectionKind.Server, server: "server", reference: "accounting");

        Assert.Equal(
            new[] { 0, 1 },
            service.FindRemovalIndexes(new[] { sales, accounting }, new[] { sales, accounting }));
        Assert.Empty(service.FindRemovalIndexes(new[] { sales }, Array.Empty<InfobaseIdentity>()));
        Assert.Empty(service.FindRemovalIndexes(Array.Empty<InfobaseIdentity>(), new[] { sales }));
    }

    private static InfobaseIdentity Identity(
        InfobaseConnectionKind kind,
        string connection = "",
        string server = "",
        string reference = "",
        string body = "") => new(kind, connection, server, reference, body);
}
