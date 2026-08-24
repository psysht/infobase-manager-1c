namespace InfobaseManager1C.Core.Domain;

public static class StandardInfobaseValidationRules
{
    public static IReadOnlyList<IInfobaseValidationRule> Create() =>
    [
        new DuplicateNameValidationRule(),
        new DuplicateServerReferenceValidationRule(),
        new SectionContentValidationRule()
    ];

    private sealed class DuplicateNameValidationRule : IInfobaseValidationRule
    {
        public IEnumerable<InfobaseValidationIssue> Validate(IReadOnlyList<InfobaseSectionData> sections) =>
            sections
                .Where(section => !string.IsNullOrWhiteSpace(section.Name))
                .GroupBy(section => section.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => Error(
                    $"Дублируется имя базы '{group.Key}': {string.Join(", ", group.Select(item => item.Name))}"));
    }

    private sealed class DuplicateServerReferenceValidationRule : IInfobaseValidationRule
    {
        public IEnumerable<InfobaseValidationIssue> Validate(IReadOnlyList<InfobaseSectionData> sections) =>
            sections
                .Where(section => section.Kind == InfobaseConnectionKind.Server &&
                                  !string.IsNullOrWhiteSpace(section.Reference))
                .GroupBy(section => section.Reference.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => Error(
                    $"Дублируется Ref серверной базы '{group.Key}': {string.Join(", ", group.Select(item => item.Name))}"));
    }

    private sealed class SectionContentValidationRule : IInfobaseValidationRule
    {
        public IEnumerable<InfobaseValidationIssue> Validate(IReadOnlyList<InfobaseSectionData> sections)
        {
            foreach (var section in sections)
            {
                if (string.IsNullOrWhiteSpace(section.Name))
                {
                    yield return Error("Найдена запись без имени базы.");
                }

                foreach (var issue in ValidateConnection(section))
                {
                    yield return issue;
                }

                if (!section.Body.Contains("Connect=", StringComparison.OrdinalIgnoreCase))
                {
                    yield return Warning($"Запись '{section.Name}' не содержит строки Connect=.");
                }
            }
        }

        private static IEnumerable<InfobaseValidationIssue> ValidateConnection(InfobaseSectionData section)
        {
            switch (section.Kind)
            {
                case InfobaseConnectionKind.Server:
                    if (string.IsNullOrWhiteSpace(section.Server))
                    {
                        yield return Error($"Серверная база '{section.Name}' не содержит сервер.");
                    }

                    if (string.IsNullOrWhiteSpace(section.Reference))
                    {
                        yield return Error($"Серверная база '{section.Name}' не содержит Ref.");
                    }
                    break;

                case InfobaseConnectionKind.File:
                    if (string.IsNullOrWhiteSpace(section.ConnectionValue))
                    {
                        yield return Error($"Файловая база '{section.Name}' не содержит путь.");
                    }
                    else if (!Directory.Exists(section.ConnectionValue))
                    {
                        yield return Warning(
                            $"Файловая база '{section.Name}' ссылается на несуществующий каталог: {section.ConnectionValue}");
                    }
                    break;

                case InfobaseConnectionKind.Web:
                    if (string.IsNullOrWhiteSpace(section.ConnectionValue))
                    {
                        yield return Error($"Web-база '{section.Name}' не содержит адрес.");
                    }
                    else if (!Uri.TryCreate(section.ConnectionValue, UriKind.Absolute, out var uri) ||
                             (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    {
                        yield return Warning(
                            $"Web-база '{section.Name}' содержит подозрительный адрес: {section.ConnectionValue}");
                    }
                    break;

                case InfobaseConnectionKind.Other:
                    yield return Warning(
                        $"Запись '{section.Name}' имеет нестандартный формат подключения и требует ручной проверки.");
                    break;
            }
        }
    }

    private static InfobaseValidationIssue Error(string message) =>
        new(InfobaseValidationSeverity.Error, message);

    private static InfobaseValidationIssue Warning(string message) =>
        new(InfobaseValidationSeverity.Warning, message);
}
