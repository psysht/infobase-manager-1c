using System.Text;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class IbasesWorkflowTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"InfobaseManager1C.Workflow.{Guid.NewGuid():N}");
    private readonly IbasesDocumentService _documents = new();
    private readonly IbasesFileService _files = new();

    public IbasesWorkflowTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void AddUpdateDeleteAndRestore_CompletesWholeWorkflowWithoutLosingOriginal()
    {
        var path = Path.Combine(_directory, "ibases.v8i");
        const string original =
            "[Продажи]\r\n" +
            "Connect=Srvr=\"old-cluster\";Ref=\"sales\";\r\n" +
            "App=Auto\r\n" +
            "[Архив]\r\n" +
            "Connect=File=\"C:\\Bases\\Archive\";\r\n";
        File.WriteAllText(path, original, new UTF8Encoding(false));

        var initialSnapshot = _files.Read(path);
        var sections = _documents.Parse(initialSnapshot.Content).ToList();

        var salesTemplate = _documents.CreateSection(
            "Продажи 2026",
            "Connect=Srvr=\"new-cluster\";Ref=\"sales\";\r\nApp=ThickClient");
        var salesIndex = sections.FindIndex(section => section.Reference == "sales");
        sections[salesIndex] = new InfobaseMergeService(_documents).Merge(
            sections[salesIndex],
            salesTemplate,
            new InfobaseUpdateOptions(
                UpdateName: true,
                UpdateReference: false,
                UpdateConnection: true,
                UpdateAdditionalLines: true));

        var manualBase = _documents.CreateSection(
            "Портал без эталона",
            "Connect=ws=\"https://portal.example.test/one-c\";");
        sections.Add(manualBase);

        var firstBackup = _files.WriteAtomic(
            path,
            _documents.Serialize(sections, initialSnapshot.Format.NewLine),
            initialSnapshot,
            createBackup: true);

        var afterAddAndUpdate = _documents.Parse(_files.Read(path).Content);
        Assert.Contains(afterAddAndUpdate, section =>
            section.Name == "Продажи 2026" &&
            section.Server == "new-cluster" &&
            section.Reference == "sales" &&
            section.Body.Contains("App=ThickClient", StringComparison.Ordinal));
        Assert.Contains(afterAddAndUpdate, section => section.Name == "Портал без эталона");

        var removalIndexes = new InfobaseCollectionMutationService().FindRemovalIndexes(
            afterAddAndUpdate.Select(ToIdentity).ToList(),
            [ToIdentity(manualBase)]);
        var afterDelete = afterAddAndUpdate.ToList();
        foreach (var index in removalIndexes.OrderDescending())
        {
            afterDelete.RemoveAt(index);
        }

        var beforeDeleteSnapshot = _files.Read(path);
        _files.WriteAtomic(
            path,
            _documents.Serialize(afterDelete, beforeDeleteSnapshot.Format.NewLine),
            beforeDeleteSnapshot,
            createBackup: true);

        Assert.DoesNotContain(_documents.Parse(_files.Read(path).Content), section =>
            section.Name == "Портал без эталона");

        _files.RestoreAtomic(path, firstBackup);

        Assert.Equal(original, _files.Read(path).Content);
        Assert.NotEmpty(Directory.EnumerateFiles(_directory, "*.bak"));
    }

    private static InfobaseIdentity ToIdentity(InfobaseSectionData section) =>
        new(section.Kind, section.ConnectionValue, section.Server, section.Reference, section.Body);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
