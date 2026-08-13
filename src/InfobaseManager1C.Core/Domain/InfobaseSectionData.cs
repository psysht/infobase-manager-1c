namespace InfobaseManager1C.Core.Domain;

public sealed record InfobaseSectionData(
    string Name,
    string Body,
    InfobaseConnectionKind Kind,
    string ConnectionValue,
    string Server,
    string Reference);
