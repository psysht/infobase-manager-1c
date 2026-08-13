using System.Text.RegularExpressions;

namespace InfobaseManager1C.Core.Domain;

public sealed partial class IbasesDocumentService
{
    public IReadOnlyList<InfobaseSectionData> Parse(string content)
    {
        var sections = new List<InfobaseSectionData>();
        foreach (Match match in BlockRegex().Matches(content ?? string.Empty))
        {
            sections.Add(CreateSection(match.Groups["name"].Value, match.Groups["body"].Value));
        }

        return sections;
    }

    public InfobaseSectionData CreateSection(string name, string body)
    {
        var normalizedBody = NormalizeBlockBody(body);
        var connectLine = ConnectLineRegex().Match(normalizedBody);
        if (!connectLine.Success)
        {
            return new InfobaseSectionData(name, normalizedBody, InfobaseConnectionKind.Other, normalizedBody, string.Empty, string.Empty);
        }

        var connection = connectLine.Groups["connection"].Value;
        var server = GetParameter(connection, "Srvr");
        var reference = GetParameter(connection, "Ref");
        if (server is not null && reference is not null)
        {
            return new InfobaseSectionData(name, normalizedBody, InfobaseConnectionKind.Server, server, server, reference);
        }

        var file = GetParameter(connection, "File");
        if (file is not null)
        {
            return new InfobaseSectionData(name, normalizedBody, InfobaseConnectionKind.File, file, string.Empty, string.Empty);
        }

        var web = GetParameter(connection, "ws");
        if (web is not null)
        {
            return new InfobaseSectionData(name, normalizedBody, InfobaseConnectionKind.Web, web, string.Empty, string.Empty);
        }

        return new InfobaseSectionData(name, normalizedBody, InfobaseConnectionKind.Other, normalizedBody, string.Empty, string.Empty);
    }

    public string Serialize(IEnumerable<InfobaseSectionData> sections, string newLine)
    {
        if (string.IsNullOrEmpty(newLine))
        {
            throw new ArgumentException("Не указан перевод строки.", nameof(newLine));
        }

        var content = string.Join(
            newLine,
            sections.Select(section =>
                $"[{section.Name}]{newLine}{NormalizeNewLines(section.Body.TrimEnd('\r', '\n'), newLine)}"));
        return string.IsNullOrWhiteSpace(content) ? string.Empty : content + newLine;
    }

    public IReadOnlyList<InfobaseSectionData> SortByName(IEnumerable<InfobaseSectionData> sections)
    {
        return sections.OrderBy(section => section.Name, StringComparer.CurrentCulture).ToList();
    }

    public string ExtractAdditionalBody(string body)
    {
        var lines = NormalizeBlockBody(body)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal)
            .Split('\n')
            .ToList();

        var connectIndex = lines.FindIndex(line => ConnectLineRegex().IsMatch(line));
        if (connectIndex >= 0)
        {
            lines.RemoveAt(connectIndex);
        }

        return string.Join(Environment.NewLine, lines).Trim();
    }

    public string BuildBody(
        InfobaseConnectionKind kind,
        string server,
        string reference,
        string filePath,
        string webUrl,
        string additionalBody,
        string rawBody,
        bool strictValidation = true)
    {
        string body;
        switch (kind)
        {
            case InfobaseConnectionKind.Server:
                EnsureValue(server, "Для серверной базы заполните сервер.", strictValidation);
                EnsureValue(reference, "Для серверной базы заполните Ref.", strictValidation);
                body = $"Connect=Srvr=\"{EscapeValue(server.Trim())}\";Ref=\"{EscapeValue(reference.Trim())}\";";
                break;
            case InfobaseConnectionKind.File:
                EnsureValue(filePath, "Для файловой базы заполните путь.", strictValidation);
                body = $"Connect=File=\"{EscapeValue(filePath.Trim())}\";";
                break;
            case InfobaseConnectionKind.Web:
                EnsureValue(webUrl, "Для web-базы заполните адрес.", strictValidation);
                body = $"Connect=ws=\"{EscapeValue(webUrl.Trim())}\";";
                break;
            default:
                EnsureValue(rawBody, "Для другого типа заполните тело блока.", strictValidation);
                return NormalizeBlockBody(rawBody);
        }

        var normalizedAdditionalBody = NormalizeBlockBody(additionalBody);
        if (!string.IsNullOrWhiteSpace(normalizedAdditionalBody))
        {
            normalizedAdditionalBody = NormalizeNewLines(normalizedAdditionalBody, Environment.NewLine);
            body = string.Join(Environment.NewLine, body, normalizedAdditionalBody);
        }

        return NormalizeBlockBody(body);
    }

    private static string? GetParameter(string connection, string name)
    {
        var match = Regex.Match(
            connection,
            $"(?:^|;)\\s*{Regex.Escape(name)}\\s*=\\s*\"(?<value>[^\"]*)\"",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? match.Groups["value"].Value : null;
    }

    private static void EnsureValue(string value, string message, bool strictValidation)
    {
        if (strictValidation && string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(message);
        }
    }

    private static string NormalizeBlockBody(string? body) =>
        (body ?? string.Empty).Trim('\r', '\n', ' ', '\t');

    private static string NormalizeNewLines(string text, string newLine) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal)
            .Replace("\n", newLine, StringComparison.Ordinal);

    private static string EscapeValue(string value) =>
        value.Replace("\"", "\\\"", StringComparison.Ordinal);

    [GeneratedRegex(@"(?ms)^\[(?<name>[^\]\r\n]+)\][ \t]*\r?\n(?<body>.*?)(?=^\[|\z)")]
    private static partial Regex BlockRegex();

    [GeneratedRegex(@"(?m)^[ \t]*Connect[ \t]*=[ \t]*(?<connection>[^\r\n]*)(?=\r?$)", RegexOptions.IgnoreCase)]
    private static partial Regex ConnectLineRegex();
}
