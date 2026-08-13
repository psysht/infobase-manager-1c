using System.Text.RegularExpressions;

namespace InfobaseManager1C.Core.Domain;

public sealed partial class IbasesTextMutationService
{
    public ServerChangeResult ChangeServer(string content, string targetReference, string newServer)
    {
        if (string.IsNullOrWhiteSpace(targetReference))
        {
            throw new ArgumentException("Не указан Ref изменяемой базы.", nameof(targetReference));
        }

        if (string.IsNullOrWhiteSpace(newServer))
        {
            throw new ArgumentException("Не указан новый сервер.", nameof(newServer));
        }

        var found = 0;
        var changed = 0;
        var result = ConnectLineRegex().Replace(content, lineMatch =>
        {
            var connection = lineMatch.Groups["connection"].Value;
            var referenceMatch = ReferenceRegex().Match(connection);
            if (!referenceMatch.Success ||
                !string.Equals(referenceMatch.Groups["value"].Value, targetReference.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return lineMatch.Value;
            }

            var serverMatch = ServerRegex().Match(connection);
            if (!serverMatch.Success)
            {
                return lineMatch.Value;
            }

            found++;
            if (string.Equals(serverMatch.Groups["value"].Value, newServer.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return lineMatch.Value;
            }

            changed++;
            var escapedServer = newServer.Trim().Replace("\"", "\\\"", StringComparison.Ordinal);
            var updatedConnection = ServerRegex().Replace(
                connection,
                match => $"{match.Groups["prefix"].Value}{escapedServer}{match.Groups["suffix"].Value}",
                count: 1);
            return $"{lineMatch.Groups["prefix"].Value}{updatedConnection}";
        });

        return new ServerChangeResult(result, found, changed);
    }

    public IReadOnlyList<string> GetServers(string content, string targetReference)
    {
        var servers = new List<string>();
        foreach (Match lineMatch in ConnectLineRegex().Matches(content))
        {
            var connection = lineMatch.Groups["connection"].Value;
            var referenceMatch = ReferenceRegex().Match(connection);
            var serverMatch = ServerRegex().Match(connection);
            if (referenceMatch.Success && serverMatch.Success &&
                string.Equals(referenceMatch.Groups["value"].Value, targetReference.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                servers.Add(serverMatch.Groups["value"].Value);
            }
        }

        return servers;
    }

    [GeneratedRegex(@"(?m)^(?<prefix>[ \t]*Connect[ \t]*=[ \t]*)(?<connection>[^\r\n]*)(?=\r?$)", RegexOptions.IgnoreCase)]
    private static partial Regex ConnectLineRegex();

    [GeneratedRegex("(?<prefix>(?:^|;)\\s*Ref\\s*=\\s*\")(?<value>[^\"]*)(?<suffix>\")", RegexOptions.IgnoreCase)]
    private static partial Regex ReferenceRegex();

    [GeneratedRegex("(?<prefix>(?:^|;)\\s*Srvr\\s*=\\s*\")(?<value>[^\"]*)(?<suffix>\")", RegexOptions.IgnoreCase)]
    private static partial Regex ServerRegex();
}
