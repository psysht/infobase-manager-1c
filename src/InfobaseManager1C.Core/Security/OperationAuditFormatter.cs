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

        var profileLabels = entry.ProfileNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(SensitiveDataRedactor.ProfileLabel)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        return string.Join(
                   Environment.NewLine,
                   $"[{entry.Timestamp:yyyy-MM-dd HH:mm:ss zzz}] {entry.Operation.Trim()}",
                   $"Профили: {profileLabels.Count} ({string.Join(", ", profileLabels)})",
                   $"Выбрано операций: {Math.Max(0, entry.SelectedOperations)}",
                   $"Успешно: {Math.Max(0, entry.SuccessfulOperations)}",
                   $"Ошибок: {Math.Max(0, entry.Errors)}",
                   $"Резервные копии: {(entry.CreateBackup ? "включены" : "отключены")}",
                   new string('-', 72)) +
               Environment.NewLine;
    }
}
