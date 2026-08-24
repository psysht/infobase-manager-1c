using InfobaseManager1C.Core.Domain;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class InfobaseTemplateImportServiceTests
{
    private readonly InfobaseTemplateImportService _service = new();

    [Fact]
    public void Preview_WhenCandidateIsNew_AllowsAdd()
    {
        var candidate = Section("Новая", InfobaseConnectionKind.Server, "new-server", "new-ref");

        var preview = _service.Preview(candidate, [
            Section("Существующая", InfobaseConnectionKind.Server, "server", "existing-ref")]);

        Assert.Equal(InfobaseTemplateImportDisposition.Add, preview.Disposition);
        Assert.Equal(InfobaseTemplateImportConflictKind.None, preview.ConflictKind);
        Assert.Null(preview.Existing);
    }

    [Fact]
    public void Preview_WhenNameAndBodyMatch_ReportsAlreadyExists()
    {
        var candidate = Section(" Продажи ", InfobaseConnectionKind.Server, "server", "sales");
        var existing = candidate with { Name = "продажи" };

        var preview = _service.Preview(candidate, [existing]);

        Assert.Equal(InfobaseTemplateImportDisposition.AlreadyExists, preview.Disposition);
        Assert.Same(existing, preview.Existing);
    }

    [Fact]
    public void Preview_WhenNameMatchesButBodyDiffers_ReportsNameConflict()
    {
        var candidate = Section("Продажи", InfobaseConnectionKind.Server, "new-server", "new-ref");
        var existing = Section("продажи", InfobaseConnectionKind.Server, "old-server", "old-ref");

        var preview = _service.Preview(candidate, [existing]);

        Assert.Equal(InfobaseTemplateImportDisposition.Conflict, preview.Disposition);
        Assert.Equal(InfobaseTemplateImportConflictKind.Name, preview.ConflictKind);
        Assert.Same(existing, preview.Existing);
    }

    [Fact]
    public void Preview_WhenServerRefMatches_ReportsLogicalConflict()
    {
        var candidate = Section("Продажи пользователя", InfobaseConnectionKind.Server, "new-server", "sales");
        var existing = Section("Продажи эталон", InfobaseConnectionKind.Server, "old-server", "SALES");

        var preview = _service.Preview(candidate, [existing]);

        Assert.Equal(InfobaseTemplateImportDisposition.Conflict, preview.Disposition);
        Assert.Equal(InfobaseTemplateImportConflictKind.LogicalIdentity, preview.ConflictKind);
        Assert.Same(existing, preview.Existing);
    }

    [Fact]
    public void Preview_WhenNormalizedFilePathMatches_ReportsLogicalConflict()
    {
        var candidate = Section("Локальная пользователя", InfobaseConnectionKind.File, @"C:\Bases\Local\");
        var existing = Section("Локальная эталон", InfobaseConnectionKind.File, "c:/bases/local");

        var preview = _service.Preview(candidate, [existing]);

        Assert.Equal(InfobaseTemplateImportDisposition.Conflict, preview.Disposition);
        Assert.Equal(InfobaseTemplateImportConflictKind.LogicalIdentity, preview.ConflictKind);
    }

    [Theory]
    [InlineData("", "Connect=Custom=1;")]
    [InlineData("База", "")]
    public void Preview_WhenRequiredCandidateDataIsEmpty_RejectsCandidate(string name, string body)
    {
        var candidate = new InfobaseSectionData(
            name,
            body,
            InfobaseConnectionKind.Other,
            string.Empty,
            string.Empty,
            string.Empty);

        Assert.Throws<ArgumentException>(() => _service.Preview(candidate, []));
    }

    private static InfobaseSectionData Section(
        string name,
        InfobaseConnectionKind kind,
        string connectionOrServer,
        string reference = "")
    {
        var server = kind == InfobaseConnectionKind.Server ? connectionOrServer : string.Empty;
        var connection = kind == InfobaseConnectionKind.Server ? server : connectionOrServer;
        var body = kind switch
        {
            InfobaseConnectionKind.Server => $"Connect=Srvr=\"{server}\";Ref=\"{reference}\";",
            InfobaseConnectionKind.File => $"Connect=File=\"{connection}\";",
            InfobaseConnectionKind.Web => $"Connect=ws=\"{connection}\";",
            _ => "Connect=Custom=1;"
        };

        return new InfobaseSectionData(name, body, kind, connection, server, reference);
    }
}
