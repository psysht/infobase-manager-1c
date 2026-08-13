using System.Security.Cryptography;
using System.Text;

namespace InfobaseManager1C.Core.Security;

public static class SensitiveDataRedactor
{
    public static string ProfileLabel(string profileName)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(profileName ?? string.Empty));
        return $"Профиль-{Convert.ToHexString(bytes, 0, 6)}";
    }

    public static string ErrorMessage(string message, string profileName, string profilePath)
    {
        var result = message ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(profilePath))
        {
            result = result.Replace(profilePath, "<путь профиля скрыт>", StringComparison.OrdinalIgnoreCase);
        }

        if (!string.IsNullOrWhiteSpace(profileName))
        {
            result = result.Replace(profileName, ProfileLabel(profileName), StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }
}
