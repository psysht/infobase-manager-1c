namespace InfobaseManager1C.Core.Domain;

public static class InfobaseIdentityComparer
{
    public static bool IsSameLogicalBase(InfobaseIdentity left, InfobaseIdentity right)
    {
        if (left.Kind != right.Kind)
        {
            return false;
        }

        return left.Kind switch
        {
            InfobaseConnectionKind.Server => HasValues(left.Reference, right.Reference) &&
                                             EqualsIgnoreCase(left.Reference.Trim(), right.Reference.Trim()),
            InfobaseConnectionKind.File => HasValues(left.ConnectionValue, right.ConnectionValue) &&
                                           EqualsIgnoreCase(NormalizeFilePath(left.ConnectionValue), NormalizeFilePath(right.ConnectionValue)),
            InfobaseConnectionKind.Web => HasValues(left.ConnectionValue, right.ConnectionValue) &&
                                          EqualsIgnoreCase(NormalizeWebAddress(left.ConnectionValue), NormalizeWebAddress(right.ConnectionValue)),
            _ => false
        };
    }

    public static bool AreEquivalent(InfobaseIdentity left, InfobaseIdentity right)
    {
        if (left.Kind != right.Kind)
        {
            return false;
        }

        return left.Kind switch
        {
            InfobaseConnectionKind.Server => EqualsIgnoreCase(left.Reference.Trim(), right.Reference.Trim()) &&
                                             EqualsIgnoreCase(left.Server.Trim(), right.Server.Trim()),
            InfobaseConnectionKind.File => EqualsIgnoreCase(NormalizeFilePath(left.ConnectionValue), NormalizeFilePath(right.ConnectionValue)),
            InfobaseConnectionKind.Web => EqualsIgnoreCase(NormalizeWebAddress(left.ConnectionValue), NormalizeWebAddress(right.ConnectionValue)),
            _ => EqualsIgnoreCase(left.RawBody.Trim(), right.RawBody.Trim())
        };
    }

    private static string NormalizeFilePath(string value)
    {
        var normalized = value.Trim().Replace('/', '\\');
        while (normalized.Length > 3 && normalized.EndsWith('\\'))
        {
            normalized = normalized[..^1];
        }

        return normalized;
    }

    private static string NormalizeWebAddress(string value)
    {
        var normalized = value.Trim();
        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return normalized.TrimEnd('/');
        }

        var builder = new UriBuilder(uri)
        {
            Scheme = uri.Scheme.ToLowerInvariant(),
            Host = uri.Host.ToLowerInvariant(),
            Fragment = string.Empty
        };

        if ((builder.Scheme == Uri.UriSchemeHttp && builder.Port == 80) ||
            (builder.Scheme == Uri.UriSchemeHttps && builder.Port == 443))
        {
            builder.Port = -1;
        }

        builder.Path = builder.Path.TrimEnd('/');
        return builder.Uri.AbsoluteUri.TrimEnd('/');
    }

    private static bool HasValues(string left, string right) =>
        !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right);

    private static bool EqualsIgnoreCase(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
