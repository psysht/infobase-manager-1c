namespace InfobaseManager1C.Core.Security;

public sealed class OperationAuditFormatter
{
    public string Format(OperationAuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (string.IsNullOrWhiteSpace(entry.Operation))
        {
            throw new ArgumentException("Operation name cannot be empty.", nameof(entry));
        }

        var profileNames = entry.ProfileNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(Clean)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var lines = new List<string>
        {
            $"[{entry.Timestamp:yyyy-MM-dd HH:mm:ss zzz}] {Clean(entry.Operation)}",
            $"Пользователи Windows: {profileNames.Count} ({string.Join(", ", profileNames)})",
            $"Выбрано операций: {Math.Max(0, entry.SelectedOperations)}",
            $"Успешно: {Math.Max(0, entry.SuccessfulOperations)}",
            $"Ошибок: {Math.Max(0, entry.Errors)}",
            $"Резервные копии: {(entry.CreateBackup ? "включены" : "отключены")}"
        };

        var details = entry.Details?.Where(detail => detail is not null).ToList() ?? [];
        if (details.Count > 0)
        {
            lines.Add("Подробности:");
            foreach (var detail in details)
            {
                lines.Add($"  Пользователь: {Clean(detail.ProfileName)}");
                lines.Add($"  Объект: {Clean(detail.ItemName)}");
                lines.Add($"  Было: {Clean(detail.BeforeValue)}");
                lines.Add($"  Стало: {Clean(detail.AfterValue)}");
                lines.Add($"  Результат: {Clean(detail.Status)}");
                lines.Add("  " + new string('-', 48));
            }
        }

        lines.Add(new string('=', 72));
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static string Clean(string? value)
    {
        const int maximumLength = 1000;
        var clean = (value ?? string.Empty)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\t', ' ')
            .Trim();
        return clean.Length <= maximumLength ? clean : clean[..maximumLength] + "…";
    }
}
