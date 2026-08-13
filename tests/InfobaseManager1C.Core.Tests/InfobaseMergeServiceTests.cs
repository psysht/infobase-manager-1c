using InfobaseManager1C.Core.Domain;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class InfobaseMergeServiceTests
{
    private readonly IbasesDocumentService _documents = new();
    private readonly InfobaseMergeService _merge = new();

    [Fact]
    public void Merge_UpdatesNameConnectionAndAdditionalLinesButKeepsRef()
    {
        var existing = Server("Old name", "old-server", "stable-ref", "OldOption=1");
        var template = Server("New name", "new-server", "template-ref", "NewOption=2");
        var options = new InfobaseUpdateOptions(true, false, true, true);

        var result = _merge.Merge(existing, template, options);

        Assert.Equal("New name", result.Name);
        Assert.Equal("new-server", result.Server);
        Assert.Equal("stable-ref", result.Reference);
        Assert.Contains("NewOption=2", result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("OldOption=1", result.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Merge_CanUpdateOnlyRef()
    {
        var existing = Server("Existing", "old-server", "old-ref", "Keep=1");
        var template = Server("Template", "new-server", "new-ref", "Replace=2");
        var options = new InfobaseUpdateOptions(false, true, false, false);

        var result = _merge.Merge(existing, template, options);

        Assert.Equal("Existing", result.Name);
        Assert.Equal("old-server", result.Server);
        Assert.Equal("new-ref", result.Reference);
        Assert.Contains("Keep=1", result.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Merge_CanChangeConnectionKind()
    {
        var existing = Server("Base", "server", "ref", "Old=1");
        var template = _documents.CreateSection("Base", "Connect=File=\"C:\\Bases\\One\";\nNew=2");
        var options = new InfobaseUpdateOptions(false, false, true, true);

        var result = _merge.Merge(existing, template, options);

        Assert.Equal(InfobaseConnectionKind.File, result.Kind);
        Assert.Equal("C:\\Bases\\One", result.ConnectionValue);
        Assert.Contains("New=2", result.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Merge_OtherSectionChangesOnlyWhenSelectedFieldsRequireIt()
    {
        var existing = _documents.CreateSection("Existing", "Custom=old");
        var template = _documents.CreateSection("Template", "Custom=new");

        var unchanged = _merge.Merge(existing, template, new InfobaseUpdateOptions(false, false, false, false));
        var changed = _merge.Merge(existing, template, new InfobaseUpdateOptions(true, false, false, true));

        Assert.Equal(existing, unchanged);
        Assert.Equal("Template", changed.Name);
        Assert.Equal("Custom=new", changed.Body);
    }

    private InfobaseSectionData Server(string name, string server, string reference, string additional) =>
        _documents.CreateSection(name, $"Connect=Srvr=\"{server}\";Ref=\"{reference}\";\n{additional}");
}
