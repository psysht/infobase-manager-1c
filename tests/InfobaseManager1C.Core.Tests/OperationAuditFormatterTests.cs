using InfobaseManager1C.Core.Security;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class OperationAuditFormatterTests
{
    [Fact]
    public void Format_UsesStableProfileLabelsAndOmitsSensitiveNames()
    {
        var entry = new OperationAuditEntry(
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.FromHours(3)),
            "Добавление баз",
            ["Secret.User", "Second.User", "Secret.User"],
            SelectedOperations: 4,
            SuccessfulOperations: 3,
            Errors: 1,
            CreateBackup: true);

        var result = new OperationAuditFormatter().Format(entry);

        Assert.DoesNotContain("Secret.User", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Second.User", result, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(SensitiveDataRedactor.ProfileLabel("Secret.User"), result, StringComparison.Ordinal);
        Assert.Contains("Профили: 2", result, StringComparison.Ordinal);
        Assert.Contains("Успешно: 3", result, StringComparison.Ordinal);
    }
}
