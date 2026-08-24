namespace InfobaseManager1C.Core.Domain;

public enum InfobaseValidationSeverity
{
    Warning,
    Error
}

public sealed record InfobaseValidationIssue(
    InfobaseValidationSeverity Severity,
    string Message);

public interface IInfobaseValidationRule
{
    IEnumerable<InfobaseValidationIssue> Validate(IReadOnlyList<InfobaseSectionData> sections);
}

public sealed class InfobaseValidationService
{
    private readonly IReadOnlyList<IInfobaseValidationRule> _rules;

    public InfobaseValidationService(IEnumerable<IInfobaseValidationRule>? rules = null)
    {
        _rules = (rules ?? StandardInfobaseValidationRules.Create()).ToList();
    }

    public IReadOnlyList<InfobaseValidationIssue> Validate(IReadOnlyList<InfobaseSectionData> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);
        return _rules.SelectMany(rule => rule.Validate(sections)).ToList();
    }
}
