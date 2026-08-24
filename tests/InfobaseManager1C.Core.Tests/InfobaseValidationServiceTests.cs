using InfobaseManager1C.Core.Domain;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class InfobaseValidationServiceTests
{
    [Fact]
    public void Validate_DefaultRulesReportDuplicatesAndInvalidConnections()
    {
        var sections = new[]
        {
            Section("Продажи", InfobaseConnectionKind.Server, "Connect=Srvr=\"server\";Ref=\"sales\";", "server", "sales"),
            Section("продажи", InfobaseConnectionKind.Server, "Connect=Srvr=\"\";Ref=\"SALES\";", string.Empty, "SALES"),
            Section("Портал", InfobaseConnectionKind.Web, "Connect=ws=\"ftp://example.test\";", connection: "ftp://example.test"),
            Section("Другая", InfobaseConnectionKind.Other, "Custom=1")
        };

        var issues = new InfobaseValidationService().Validate(sections);

        Assert.Contains(issues, issue => issue.Message.Contains("Дублируется имя", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Message.Contains("Дублируется Ref", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Message.Contains("не содержит сервер", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Message.Contains("подозрительный адрес", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Message.Contains("нестандартный формат", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Message.Contains("не содержит строки Connect=", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_CustomRuleCanBeAddedWithoutChangingService()
    {
        var service = new InfobaseValidationService([new AlwaysWarnRule()]);

        var issues = service.Validate([
            Section("База", InfobaseConnectionKind.Other, "Connect=Custom=1;")]);

        var issue = Assert.Single(issues);
        Assert.Equal(InfobaseValidationSeverity.Warning, issue.Severity);
        Assert.Equal("Пользовательское правило.", issue.Message);
    }

    private static InfobaseSectionData Section(
        string name,
        InfobaseConnectionKind kind,
        string body,
        string server = "",
        string reference = "",
        string connection = "") =>
        new(name, body, kind, connection, server, reference);

    private sealed class AlwaysWarnRule : IInfobaseValidationRule
    {
        public IEnumerable<InfobaseValidationIssue> Validate(IReadOnlyList<InfobaseSectionData> sections)
        {
            yield return new InfobaseValidationIssue(
                InfobaseValidationSeverity.Warning,
                "Пользовательское правило.");
        }
    }
}
