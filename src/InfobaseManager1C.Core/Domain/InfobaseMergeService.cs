namespace InfobaseManager1C.Core.Domain;

public sealed class InfobaseMergeService
{
    private readonly IbasesDocumentService _documents;

    public InfobaseMergeService(IbasesDocumentService? documents = null)
    {
        _documents = documents ?? new IbasesDocumentService();
    }

    public InfobaseSectionData Merge(
        InfobaseSectionData existing,
        InfobaseSectionData template,
        InfobaseUpdateOptions options)
    {
        var name = options.UpdateName ? template.Name : existing.Name;
        if (existing.Kind == InfobaseConnectionKind.Other || template.Kind == InfobaseConnectionKind.Other)
        {
            var useTemplate = options.UpdateConnection || options.UpdateReference || options.UpdateAdditionalLines;
            var source = useTemplate ? template : existing;
            return source with { Name = name };
        }

        var kind = options.UpdateConnection ? template.Kind : existing.Kind;
        var server = options.UpdateConnection ? template.Server : existing.Server;
        var reference = options.UpdateReference
            ? template.Reference
            : kind == InfobaseConnectionKind.Server ? existing.Reference : string.Empty;
        var filePath = kind == InfobaseConnectionKind.File
            ? options.UpdateConnection ? template.ConnectionValue : existing.ConnectionValue
            : string.Empty;
        var webUrl = kind == InfobaseConnectionKind.Web
            ? options.UpdateConnection ? template.ConnectionValue : existing.ConnectionValue
            : string.Empty;
        var additionalBody = options.UpdateAdditionalLines
            ? _documents.ExtractAdditionalBody(template.Body)
            : _documents.ExtractAdditionalBody(existing.Body);
        var body = _documents.BuildBody(kind, server, reference, filePath, webUrl, additionalBody, existing.Body);
        return _documents.CreateSection(name, body);
    }
}
