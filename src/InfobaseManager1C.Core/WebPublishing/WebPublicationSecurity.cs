using System.Text.RegularExpressions;
using System.Net;

namespace InfobaseManager1C.Core.WebPublishing;

public static partial class WebPublicationSecurity
{
    public static bool ContainsForbiddenSecret(string? connectionString) =>
        !string.IsNullOrWhiteSpace(connectionString) && SecretKeyRegex().IsMatch(connectionString);

    public static string RedactConnectionString(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return string.Empty;
        }

        return SecretValueRegex().Replace(connectionString, match => $"{match.Groups[1].Value}=***");
    }

    public static bool RefersToSameInfobase(string? first, string? second)
    {
        var firstValues = ParseConnectionString(first);
        var secondValues = ParseConnectionString(second);
        if (firstValues.TryGetValue("File", out var firstFile) &&
            secondValues.TryGetValue("File", out var secondFile))
        {
            return string.Equals(NormalizeFilePath(firstFile), NormalizeFilePath(secondFile), StringComparison.OrdinalIgnoreCase);
        }

        return firstValues.TryGetValue("Srvr", out var firstServer) &&
               secondValues.TryGetValue("Srvr", out var secondServer) &&
               firstValues.TryGetValue("Ref", out var firstReference) &&
               secondValues.TryGetValue("Ref", out var secondReference) &&
               string.Equals(firstServer, secondServer, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(firstReference, secondReference, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsTrustedHealthUrl(string? value, IisSiteInfo site, string applicationPath)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        var expectedPath = applicationPath == "/"
            ? "/"
            : $"/{applicationPath.Trim('/')}/";
        if (!string.Equals(uri.AbsolutePath, expectedPath, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var binding in site.Bindings.Split(
                     ',',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = binding.IndexOf('/');
            if (separator <= 0 || !string.Equals(binding[..separator], uri.Scheme, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var parts = binding[(separator + 1)..].Split(':');
            if (parts.Length < 3 || !int.TryParse(parts[1], out var port) || uri.Port != port)
            {
                continue;
            }

            var bindingHost = parts[2].Trim();
            if (IsLoopbackHost(uri.Host) ||
                (!string.IsNullOrWhiteSpace(bindingHost) && bindingHost != "*" &&
                 string.Equals(bindingHost, uri.Host, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    private static Dictionary<string, string> ParseConnectionString(string? connectionString)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (connectionString ?? string.Empty)
                     .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pieces = part.Split('=', 2);
            if (pieces.Length == 2)
            {
                values[pieces[0].Trim()] = pieces[1].Trim().Trim('"');
            }
        }

        return values;
    }

    private static string NormalizeFilePath(string path) =>
        Environment.ExpandEnvironmentVariables(path.Trim())
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static bool IsLoopbackHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));

    [GeneratedRegex(@"(?i)(^|;)\s*(pwd|password|pass|пароль|usr|user|username|пользователь)\s*=")]
    private static partial Regex SecretKeyRegex();

    [GeneratedRegex(@"(?i)(pwd|password|pass|пароль|usr|user|username|пользователь)\s*=\s*[^;]*")]
    private static partial Regex SecretValueRegex();
}
