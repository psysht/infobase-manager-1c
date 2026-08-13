using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed class IbasesParserService
{
    private readonly IbasesFileService _fileService;
    private readonly IbasesDocumentService _documentService;
    private readonly ConcurrentDictionary<string, IbasesFileSnapshot> _snapshots = new(StringComparer.OrdinalIgnoreCase);

    public IbasesParserService()
        : this(new IbasesFileService(), new IbasesDocumentService())
    {
    }

    public IbasesParserService(IbasesFileService fileService, IbasesDocumentService documentService)
    {
        _fileService = fileService;
        _documentService = documentService;
    }

    public ObservableCollection<IbaseSection> ParseAllSections(string path) =>
        ParseAllSections(path, expected: null);

    public ObservableCollection<IbaseSection> ParseAllSections(string path, IbasesFileSnapshot? expected)
    {
        var snapshot = _fileService.Read(path);
        if (expected is not null &&
            (!expected.Exists || !string.Equals(expected.ContentHash, snapshot.ContentHash, StringComparison.Ordinal)))
        {
            throw new IbasesFileChangedException(snapshot.Path);
        }

        RememberSnapshot(snapshot);
        return new ObservableCollection<IbaseSection>(_documentService.Parse(snapshot.Content).Select(ToWpfSection));
    }

    public ObservableCollection<IbaseSection> ParseServerSections(string path) =>
        new(ParseAllSections(path).Where(section => section.ConnectType == IbaseConnectType.Server));

    public IbasesFileSnapshot CaptureSnapshot(string path)
    {
        var snapshot = _fileService.Read(path, allowMissing: true);
        RememberSnapshot(snapshot);
        return snapshot;
    }

    public IbasesFileSnapshot GetLastSnapshot(string path)
    {
        var fullPath = Path.GetFullPath(path);
        return _snapshots.TryGetValue(fullPath, out var snapshot) ? snapshot : CaptureSnapshot(fullPath);
    }

    public void SaveSections(IEnumerable<IbaseSection> sections, string path, bool createBackup = true)
    {
        var fullPath = Path.GetFullPath(path);
        var snapshot = GetExpectedSnapshot(fullPath);
        var content = _documentService.Serialize(sections.Select(ToCoreSection), snapshot.Format.NewLine);
        _fileService.WriteAtomic(fullPath, content, snapshot, createBackup);
        RememberSnapshot(_fileService.Read(fullPath));
    }

    public string ReadText(string path, bool requireUnchangedSinceLastRead = false)
    {
        var fullPath = Path.GetFullPath(path);
        _snapshots.TryGetValue(fullPath, out var expected);
        var snapshot = _fileService.Read(path);
        if (requireUnchangedSinceLastRead && expected is not null &&
            (expected.Exists != snapshot.Exists ||
             !string.Equals(expected.ContentHash, snapshot.ContentHash, StringComparison.Ordinal)))
        {
            throw new IbasesFileChangedException(snapshot.Path);
        }

        RememberSnapshot(snapshot);
        return snapshot.Content;
    }

    public void SaveText(string text, string path, bool createBackup = true)
    {
        var fullPath = Path.GetFullPath(path);
        var snapshot = GetExpectedSnapshot(fullPath);
        var normalizedText = _fileService.NormalizeNewLines(text, snapshot.Format);
        _fileService.WriteAtomic(fullPath, normalizedText, snapshot, createBackup);
        RememberSnapshot(_fileService.Read(fullPath));
    }

    public IbaseSection CreateSection(string name, string body) =>
        ToWpfSection(_documentService.CreateSection(name, body));

    public string ExtractAdditionalBody(string body) => _documentService.ExtractAdditionalBody(body);

    public string BuildBody(
        IbaseConnectType connectType,
        string server,
        string reference,
        string filePath,
        string webUrl,
        string additionalBody,
        string rawBody) =>
        _documentService.BuildBody(
            ToCoreKind(connectType), server, reference, filePath, webUrl, additionalBody, rawBody);

    public string BuildBodyPreview(
        IbaseConnectType connectType,
        string server,
        string reference,
        string filePath,
        string webUrl,
        string additionalBody,
        string rawBody) =>
        _documentService.BuildBody(
            ToCoreKind(connectType), server, reference, filePath, webUrl, additionalBody, rawBody, strictValidation: false);

    private IbasesFileSnapshot GetExpectedSnapshot(string fullPath) =>
        _snapshots.TryGetValue(fullPath, out var snapshot)
            ? snapshot
            : _fileService.Read(fullPath, allowMissing: true);

    private void RememberSnapshot(IbasesFileSnapshot snapshot) => _snapshots[snapshot.Path] = snapshot;

    private static IbaseSection ToWpfSection(InfobaseSectionData section) => new()
    {
        Name = section.Name,
        Body = section.Body,
        ConnectType = section.Kind switch
        {
            InfobaseConnectionKind.Server => IbaseConnectType.Server,
            InfobaseConnectionKind.File => IbaseConnectType.File,
            InfobaseConnectionKind.Web => IbaseConnectType.Web,
            _ => IbaseConnectType.Other
        },
        ConnectValue = section.ConnectionValue,
        Server = section.Server,
        Ref = section.Reference
    };

    private static InfobaseSectionData ToCoreSection(IbaseSection section) => new(
        section.Name,
        section.Body,
        ToCoreKind(section.ConnectType),
        section.ConnectValue,
        section.Server,
        section.Ref);

    private static InfobaseConnectionKind ToCoreKind(IbaseConnectType connectType) => connectType switch
    {
        IbaseConnectType.Server => InfobaseConnectionKind.Server,
        IbaseConnectType.File => InfobaseConnectionKind.File,
        IbaseConnectType.Web => InfobaseConnectionKind.Web,
        _ => InfobaseConnectionKind.Other
    };
}
