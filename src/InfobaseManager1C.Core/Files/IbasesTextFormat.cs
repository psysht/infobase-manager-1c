namespace InfobaseManager1C.Core.Files;

public enum IbasesTextEncoding
{
    Utf8,
    Windows1251,
    Utf16LittleEndian,
    Utf16BigEndian
}

public sealed record IbasesTextFormat(
    IbasesTextEncoding Encoding,
    bool HasByteOrderMark,
    string NewLine)
{
    public static IbasesTextFormat Default { get; } = new(
        IbasesTextEncoding.Utf8,
        HasByteOrderMark: false,
        Environment.NewLine);
}
