namespace InfobaseManager1C.Core.Domain;

public sealed record InfobaseIdentity(
    InfobaseConnectionKind Kind,
    string ConnectionValue,
    string Server,
    string Reference,
    string RawBody);
