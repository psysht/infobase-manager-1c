using System.IO;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;

namespace InfobaseManager1C.Wpf.ViewModels;

public sealed partial class MainWindowViewModel
{
    private static readonly InfobaseTemplateImportService TemplateImports = new();
    private static readonly InfobaseValidationService TemplateValidation = new();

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

    public UserBaseTemplatePreview PreviewAddUserBaseToTemplate(IbaseSection selectedSection)
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        if (!SelectedUserProfile.HasIbasesFile || !File.Exists(SelectedUserProfile.IbasesPath))
        {
            throw new InvalidOperationException("У выбранного пользователя не найден файл ibases.v8i.");
        }

        var currentUserSections = _parserService.ParseAllSections(SelectedUserProfile.IbasesPath);
        var currentCandidate = currentUserSections.FirstOrDefault(item =>
            string.Equals(item.Name.Trim(), selectedSection.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) &&
            string.Equals(item.Body.Trim(), selectedSection.Body.Trim(), StringComparison.OrdinalIgnoreCase));
        if (currentCandidate is null)
        {
            throw new InvalidOperationException(
                "Выбранная база больше не найдена в файле пользователя. Обновите список и повторите операцию.");
        }

        var templateSections = _parserService.ParseAllSections(AppPaths.DefaultListPath).ToList();
        var expectedSnapshot = _parserService.GetLastSnapshot(AppPaths.DefaultListPath);
        var preview = TemplateImports.Preview(
            IbaseSectionDomainAdapter.ToCoreSection(currentCandidate),
            templateSections.Select(IbaseSectionDomainAdapter.ToCoreSection).ToList());

        return new UserBaseTemplatePreview(
            preview.Disposition,
            preview.ConflictKind,
            IbaseSectionDomainAdapter.FromCoreSection(preview.Candidate),
            preview.Existing is null ? null : IbaseSectionDomainAdapter.FromCoreSection(preview.Existing),
            expectedSnapshot);
    }

    public string AddUserBaseToTemplate(UserBaseTemplatePreview preview, bool createBackup = true)
    {
        if (preview.Disposition != InfobaseTemplateImportDisposition.Add)
        {
            throw new InvalidOperationException("Предпросмотр не разрешает добавление этой базы в эталон.");
        }

        var currentSections = _parserService
            .ParseAllSections(AppPaths.DefaultListPath, preview.ExpectedTemplateSnapshot)
            .ToList();
        var currentPreview = TemplateImports.Preview(
            IbaseSectionDomainAdapter.ToCoreSection(preview.Candidate),
            currentSections.Select(IbaseSectionDomainAdapter.ToCoreSection).ToList());
        if (currentPreview.Disposition != InfobaseTemplateImportDisposition.Add)
        {
            throw new InvalidOperationException(
                "Состояние эталона изменилось после предпросмотра. Обновите данные и повторите операцию.");
        }

        currentSections.Add(IbaseSectionDomainAdapter.Clone(preview.Candidate));
        _parserService.SaveSections(currentSections, AppPaths.DefaultListPath, createBackup);
        LoadAll();
        StatusText = $"База пользователя добавлена в эталон: {preview.Candidate.Name}.";
        return createBackup ? FindLatestBackup(AppPaths.DefaultListPath) : string.Empty;
    }

    public TemplateValidationResult ValidateTemplateFile()
    {
        var sections = _parserService.ParseAllSections(AppPaths.DefaultListPath).ToList();
        var issues = TemplateValidation.Validate(
            sections.Select(IbaseSectionDomainAdapter.ToCoreSection).ToList());
        var errors = issues
            .Where(issue => issue.Severity == InfobaseValidationSeverity.Error)
            .Select(issue => issue.Message)
            .ToList();
        var warnings = issues
            .Where(issue => issue.Severity == InfobaseValidationSeverity.Warning)
            .Select(issue => issue.Message)
            .ToList();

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
