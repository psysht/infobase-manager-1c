using System.IO;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;

namespace InfobaseManager1C.Wpf.ViewModels;

public sealed partial class MainWindowViewModel
{
    public void SelectTemplateSection(IbaseSection? section)
    {
        _selectedTemplateSection = section;
        _isCreatingTemplateItem = false;
        RaisePropertyChanged(nameof(HasTemplateSelection));

        if (section is null)
        {
            ClearTemplateEditor();
            return;
        }

        TemplateName = section.Name;
        TemplateConnectType = section.ConnectType;
        TemplateServer = section.Server;
        TemplateRef = section.Ref;
        TemplateFilePath = section.ConnectType == IbaseConnectType.File ? section.ConnectValue : string.Empty;
        TemplateWebUrl = section.ConnectType == IbaseConnectType.Web ? section.ConnectValue : string.Empty;
        TemplateAdditionalBody = _parserService.ExtractAdditionalBody(section.Body);
        TemplateRawBody = section.Body;
        RefreshTemplatePreview();
    }

    public void StartNewTemplateSection()
    {
        _isCreatingTemplateItem = true;
        _selectedTemplateSection = null;
        RaisePropertyChanged(nameof(HasTemplateSelection));
        ClearTemplateEditor();
        TemplateConnectType = IbaseConnectType.Server;
        StatusText = "Создание новой записи эталонного списка.";
    }

    public void DuplicateSelectedTemplateSection()
    {
        if (_selectedTemplateSection is null)
        {
            throw new InvalidOperationException("Выберите запись, которую нужно дублировать.");
        }

        var baseName = string.IsNullOrWhiteSpace(TemplateName) ? "Новая база" : TemplateName.Trim();
        _isCreatingTemplateItem = true;
        _selectedTemplateSection = null;
        RaisePropertyChanged(nameof(HasTemplateSelection));
        TemplateName = $"{baseName} (копия)";
        StatusText = "Создана копия выбранной записи. При необходимости измените имя и сохраните.";
    }

    public void ResetTemplateEditor()
    {
        StartNewTemplateSection();
        StatusText = "Форма очищена для новой записи.";
    }

    public string SaveTemplateSection()
    {
        if (string.IsNullOrWhiteSpace(TemplateName))
        {
            throw new InvalidOperationException("Введите имя базы.");
        }

        var body = BuildTemplateBodyForSave();
        var section = _parserService.CreateSection(TemplateName.Trim(), body);
        ValidateTemplateDuplicates(section);

        if (_isCreatingTemplateItem || _selectedTemplateSection is null)
        {
            TemplateSections.Add(section);
        }
        else
        {
            var index = TemplateSections.IndexOf(_selectedTemplateSection);
            if (index >= 0)
            {
                TemplateSections[index] = section;
            }
        }

        _parserService.SaveSections(TemplateSections, AppPaths.DefaultListPath);
        LoadAll();
        SelectTemplateSection(TemplateSections.FirstOrDefault(item => item.Name == section.Name));
        StatusText = $"Сохранена запись: {section.Name}";
        return FindLatestBackup(AppPaths.DefaultListPath);
    }

    public string DeleteTemplateSection(IbaseSection? section)
    {
        if (section is null)
        {
            throw new InvalidOperationException("Выберите запись для удаления.");
        }

        TemplateSections.Remove(section);
        _parserService.SaveSections(TemplateSections, AppPaths.DefaultListPath);
        LoadAll();
        _selectedTemplateSection = null;
        RaisePropertyChanged(nameof(HasTemplateSelection));
        ClearTemplateEditor();
        StatusText = "Запись удалена.";
        return FindLatestBackup(AppPaths.DefaultListPath);
    }

    public string SortTemplateSections()
    {
        var sorted = TemplateSections.OrderBy(item => item.Name, StringComparer.CurrentCulture).ToList();
        ReplaceCollection(TemplateSections, sorted);
        _parserService.SaveSections(TemplateSections, AppPaths.DefaultListPath);
        LoadAll();
        StatusText = "Эталонный список отсортирован.";
        return FindLatestBackup(AppPaths.DefaultListPath);
    }

    public TemplateValidationResult ValidateTemplateFile()
    {
        var sections = _parserService.ParseAllSections(AppPaths.DefaultListPath).ToList();
        var errors = new List<string>();
        var warnings = new List<string>();

        foreach (var duplicateNameGroup in sections
                     .Where(section => !string.IsNullOrWhiteSpace(section.Name))
                     .GroupBy(section => section.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            errors.Add(
                $"Дублируется имя базы '{duplicateNameGroup.Key}': {string.Join(", ", duplicateNameGroup.Select(item => item.Name))}");
        }

        foreach (var duplicateRefGroup in sections
                     .Where(section => section.ConnectType == IbaseConnectType.Server && !string.IsNullOrWhiteSpace(section.Ref))
                     .GroupBy(section => section.Ref.Trim(), StringComparer.OrdinalIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            errors.Add(
                $"Дублируется Ref серверной базы '{duplicateRefGroup.Key}': {string.Join(", ", duplicateRefGroup.Select(item => item.Name))}");
        }

        foreach (var section in sections)
        {
            if (string.IsNullOrWhiteSpace(section.Name))
            {
                errors.Add("Найдена запись без имени базы.");
            }

            switch (section.ConnectType)
            {
                case IbaseConnectType.Server:
                    if (string.IsNullOrWhiteSpace(section.Server))
                    {
                        errors.Add($"Серверная база '{section.Name}' не содержит сервер.");
                    }

                    if (string.IsNullOrWhiteSpace(section.Ref))
                    {
                        errors.Add($"Серверная база '{section.Name}' не содержит Ref.");
                    }
                    break;

                case IbaseConnectType.File:
                    if (string.IsNullOrWhiteSpace(section.ConnectValue))
                    {
                        errors.Add($"Файловая база '{section.Name}' не содержит путь.");
                    }
                    else if (!Directory.Exists(section.ConnectValue))
                    {
                        warnings.Add($"Файловая база '{section.Name}' ссылается на несуществующий каталог: {section.ConnectValue}");
                    }
                    break;

                case IbaseConnectType.Web:
                    if (string.IsNullOrWhiteSpace(section.ConnectValue))
                    {
                        errors.Add($"Web-база '{section.Name}' не содержит адрес.");
                    }
                    else if (!Uri.TryCreate(section.ConnectValue, UriKind.Absolute, out var uri) ||
                             (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    {
                        warnings.Add($"Web-база '{section.Name}' содержит подозрительный адрес: {section.ConnectValue}");
                    }
                    break;

                case IbaseConnectType.Other:
                    warnings.Add($"Запись '{section.Name}' имеет нестандартный формат подключения и требует ручной проверки.");
                    break;
            }

            if (!section.Body.Contains("Connect=", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"Запись '{section.Name}' не содержит строки Connect=.");
            }
        }

        StatusText = errors.Count == 0 && warnings.Count == 0
            ? "Проверка эталонного файла завершена: проблем не найдено."
            : $"Проверка эталонного файла завершена: ошибок {errors.Count}, предупреждений {warnings.Count}.";

        return new TemplateValidationResult
        {
            TotalSections = sections.Count,
            Errors = errors,
            Warnings = warnings
        };
    }

    public void OpenTemplateListInNotepad() => _shellService.OpenInNotepad(AppPaths.DefaultListPath);

    private void ClearTemplateEditor()
    {
        TemplateName = string.Empty;
        TemplateServer = string.Empty;
        TemplateRef = string.Empty;
        TemplateFilePath = string.Empty;
        TemplateWebUrl = string.Empty;
        TemplateAdditionalBody = string.Empty;
        TemplateRawBody = string.Empty;
        TemplateConnectType = IbaseConnectType.Server;
        RaisePropertyChanged(nameof(TemplateTypeHint));
        RefreshTemplatePreview();
    }

    private string BuildTemplateBodyForSave()
    {
        return _parserService.BuildBody(
            TemplateConnectType,
            TemplateServer,
            TemplateRef,
            TemplateFilePath,
            TemplateWebUrl,
            TemplateAdditionalBody,
            TemplateRawBody);
    }

    private void RefreshTemplatePreview()
    {
        TemplatePreviewBody = _parserService.BuildBodyPreview(
            TemplateConnectType,
            TemplateServer,
            TemplateRef,
            TemplateFilePath,
            TemplateWebUrl,
            TemplateAdditionalBody,
            TemplateRawBody);
    }

    private void ValidateTemplateDuplicates(IbaseSection candidate)
    {
        var duplicateByName = TemplateSections.FirstOrDefault(item =>
            !ReferenceEquals(item, _selectedTemplateSection) &&
            string.Equals(item.Name.Trim(), candidate.Name.Trim(), StringComparison.CurrentCultureIgnoreCase));

        if (duplicateByName is not null)
        {
            throw new InvalidOperationException(
                $"Запись с именем '{candidate.Name}' уже существует в эталонном списке.");
        }

        if (candidate.ConnectType != IbaseConnectType.Server || string.IsNullOrWhiteSpace(candidate.Ref))
        {
            return;
        }

        var duplicateByRef = TemplateSections.FirstOrDefault(item =>
            !ReferenceEquals(item, _selectedTemplateSection) &&
            item.ConnectType == IbaseConnectType.Server &&
            !string.IsNullOrWhiteSpace(item.Ref) &&
            string.Equals(item.Ref.Trim(), candidate.Ref.Trim(), StringComparison.OrdinalIgnoreCase));

        if (duplicateByRef is not null)
        {
            throw new InvalidOperationException(
                $"Серверная база с Ref '{candidate.Ref}' уже есть в эталонном списке: '{duplicateByRef.Name}'.");
        }
    }
}
