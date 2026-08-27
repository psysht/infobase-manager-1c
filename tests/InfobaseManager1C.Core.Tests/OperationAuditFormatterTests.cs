using InfobaseManager1C.Core.Security;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class OperationAuditFormatterTests
{
    [Fact]
    public void Format_WritesProfileNamesAndOperationDetails()
    {
        var entry = new OperationAuditEntry(
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.FromHours(3)),
            "Добавление баз",
            ["Secret.User", "Second.User", "Secret.User"],
            SelectedOperations: 4,
            SuccessfulOperations: 3,
            Errors: 1,
            CreateBackup: true,
            Details:
            [
                new OperationAuditDetail(
                    "Secret.User",
                    "Бухгалтерия",
                    "Старое подключение",
                    "Новое подключение",
                    "Успешно")
            ]);

        var result = new OperationAuditFormatter().Format(entry);

        Assert.Contains("Secret.User", result, StringComparison.Ordinal);
        Assert.Contains("Second.User", result, StringComparison.Ordinal);
        Assert.Contains("Пользователи Windows: 2", result, StringComparison.Ordinal);
        Assert.Contains("Бухгалтерия", result, StringComparison.Ordinal);
        Assert.Contains("Старое подключение", result, StringComparison.Ordinal);
        Assert.Contains("Новое подключение", result, StringComparison.Ordinal);
        Assert.Contains("Успешно: 3", result, StringComparison.Ordinal);
    }
}
