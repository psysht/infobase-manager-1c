namespace InfobaseManager1C.Core.Files;

public sealed record IbasesFileSnapshot(
    string Path,
    bool Exists,
    string Content,
    IbasesTextFormat Format,
    string ContentHash)
{
    public static IbasesFileSnapshot Missing(string path) => new(
        System.IO.Path.GetFullPath(path),
        Exists: false,
        string.Empty,
        IbasesTextFormat.Default,
        string.Empty);
}
