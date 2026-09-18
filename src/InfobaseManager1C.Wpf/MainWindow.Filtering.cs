using System.Windows;
using System.Windows.Data;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;

using InfobaseManager1C.Wpf.Services;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private static void EnsureAtLeastOneTypeFilterSelected(
        object sender,
        params System.Windows.Controls.CheckBox[] checkBoxes)
    {
        if (checkBoxes.All(checkBox => checkBox.IsChecked != true) &&
            sender is System.Windows.Controls.CheckBox changedCheckBox)
        {
            changedCheckBox.IsChecked = true;
        }
    }

    private void InitializeCollectionViews()
    {
        _templateView = CollectionViewSource.GetDefaultView(_viewModel.TemplateSections);
        _userProfileBasesView = CollectionViewSource.GetDefaultView(_viewModel.UserProfileSections);

        if (_templateView is not null)
        {
            _templateView.Filter = FilterTemplateBase;
        }

        if (_userProfileBasesView is not null)
        {
            _userProfileBasesView.Filter = FilterUserProfileBases;
        }

    }

    private void RefreshAllViews()
    {
        _addView?.Refresh();
        _templateView?.Refresh();
        _userProfileBasesView?.Refresh();
        UpdateVisibleCounts();
        UpdateAddSelectionSummary();
        UpdateTemplateActionSummary();
        UpdateUserProfileBasesSummary();
    }

    private bool OpenTemplateEditorDialog()
    {
        var previousSection = TemplateGrid?.SelectedItem as IbaseSection;
        var wasEditingExisting = _viewModel.HasTemplateSelection;
        var window = new TemplateEditorWindow(_viewModel)
        {
            Owner = this
        };

        var result = window.ShowDialog();
        if (result == true)
        {
            var savedSection = _viewModel.TemplateSections.FirstOrDefault(section =>
                string.Equals(section.Name, _viewModel.TemplateName, StringComparison.CurrentCulture));
            if (savedSection is not null)
            {
                var operation = previousSection is null
                    ? "Добавление записи в эталон"
                    : wasEditingExisting
                        ? "Изменение записи эталона"
                        : "Создание копии записи эталона";
                AppendProfileAudit(
                    operation,
                    "Эталонный список",
                    [new OperationAuditDetail(
                        "Эталонный список",
                        savedSection.Name,
                        previousSection is null
                            ? "Запись отсутствовала"
                            : FormatSectionForAudit(previousSection),
                        FormatSectionForAudit(savedSection),
                        "Успешно")],
                    createBackup: true);
            }

            _viewModel.LoadAll();
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            return true;
        }

        return false;
    }

    private void SetAddSourceMode(AddSourceMode sourceMode)
    {
        _addSourceMode = sourceMode;

        if (AddGrid is null)
        {
            return;
        }

        AddCurrentProfileStatusColumn.Visibility = sourceMode == AddSourceMode.ActiveProfile
            ? Visibility.Collapsed : Visibility.Visible;

        IEnumerable<IbaseSection> sourceCollection = sourceMode switch
        {
            AddSourceMode.ActiveProfile => ReadMyProfileBases(),
            AddSourceMode.Manual => _manualSourceSections,
            _ => _viewModel.AddableBases
        };

        _addViewSource = new CollectionViewSource { Source = sourceCollection };
        _addView = _addViewSource.View;
        AddGrid.ItemsSource = _addView;
        if (_addView is not null)
        {
            _addView.Filter = FilterAddBase;
        }

        if (SourceModeTextBlock is not null)
        {
            SourceModeTextBlock.Text = sourceMode switch
            {
                AddSourceMode.ActiveProfile => "Источник: мой профиль",
                AddSourceMode.Manual => "Источник: вручную",
                _ => "Источник: эталонный список"
            };
        }

        if (MassProfileSourceCaption is not null)
        {
            MassProfileSourceCaption.Visibility = sourceMode == AddSourceMode.ActiveProfile
                ? Visibility.Visible
                : Visibility.Hidden;
            MassProfileSourceCaption.Text = $"· {_myProfileName}";
        }

        if (AddSourceDescriptionTextBlock is not null)
        {
            AddSourceDescriptionTextBlock.Text = sourceMode switch
            {
                AddSourceMode.ActiveProfile => BuildSelectedProfileSourceDescription(),
                AddSourceMode.Manual => "Добавленные вручную базы доступны до закрытия программы и нигде не сохраняются. Insert добавляет базу, Delete удаляет выбранные.",
                _ => "Базы из эталона. Отмечайте строки флажками; также доступны Ctrl и Shift."
            };
        }

        var manualVisibility = sourceMode == AddSourceMode.Manual ? Visibility.Visible : Visibility.Collapsed;
        if (ManualSourceActionsBorder is not null)
        {
            ManualSourceActionsBorder.Visibility = manualVisibility;
        }

        if (ManualNewSourceButton is not null)
        {
            ManualNewSourceButton.Visibility = manualVisibility;
        }

        if (ManualEditSourceButton is not null)
        {
            ManualEditSourceButton.Visibility = manualVisibility;
        }

        if (ManualDeleteSourceButton is not null)
        {
            ManualDeleteSourceButton.Visibility = manualVisibility;
        }

        if (ManualClearSourceButton is not null)
        {
            ManualClearSourceButton.Visibility = manualVisibility;
        }

        if (ManualDuplicateSourceButton is not null)
        {
            ManualDuplicateSourceButton.Visibility = manualVisibility;
        }

        AddGrid.UnselectAll();
        _addView?.Refresh();
        UpdateVisibleCounts();
        UpdateAddSelectionSummary();
    }

    private string BuildSelectedProfileSourceDescription()
    {
        return _myProfileDescription;
    }

    private string _myProfileName = "не определён";
    private string _myProfileDescription = "Профиль Windows не определён.";

    private IbaseSection[] ReadMyProfileBases()
    {
        try
        {
            var service = new ProfileService();
            var profile = service.GetSessionProfile();
            _myProfileName = profile.Name;
            var read = new InfobaseManager1C.Core.Maintenance.ProfileIbasesReadService(service.GetUsersRootPath()).Read(profile.FullName);
            _myProfileDescription = read.Exists ? $"Базы пользователя сеанса Windows «{profile.Name}»." : $"У пользователя «{profile.Name}» нет ibases.v8i.";
            return read.Sections.Select(IbaseSectionDomainAdapter.FromCoreSection).ToArray();
        }
        catch (Exception ex)
        {
            _myProfileName = "недоступен";
            _myProfileDescription = $"Не удалось прочитать мой профиль: {ex.Message}";
            return Array.Empty<IbaseSection>();
        }
    }

    private void UpdateVisibleCounts()
    {
        if (AddCountTextBlock is not null)
        {
            AddCountTextBlock.Text =
                $"Показано: {_addView?.Cast<object>().Count() ?? 0} · Выбрано: {AddGrid?.SelectedItems.Count ?? 0}";
        }

        if (TemplateCountTextBlock is not null)
        {
            TemplateCountTextBlock.Text =
                $"Показано: {_templateView?.Cast<object>().Count() ?? 0} · Выбрано: {TemplateGrid?.SelectedItems.Count ?? 0}";
        }

        if (UserProfileBasesCountTextBlock is not null)
        {
            UserProfileBasesCountTextBlock.Text =
                $"Показано: {_userProfileBasesView?.Cast<object>().Count() ?? 0} · Выбрано: {UserProfileBasesGrid?.SelectedItems.Count ?? 0}";
        }
    }

    private bool FilterAddBase(object item)
    {
        return item is IbaseSection section &&
               (!AreAddFilterControlsReady() || IsTypeAllowed(
                   section,
                   AddFilterServerCheckBox,
                   AddFilterFileCheckBox,
                   AddFilterWebCheckBox,
                   AddFilterOtherCheckBox)) &&
               MatchesSearch(
                   AddSearchTextBox.Text,
                   section.Name,
                   section.Ref,
                   section.ConnectValue,
                   section.ConnectTypeLabel,
                   section.CurrentProfileStatusLabel);
    }

    private bool FilterTemplateBase(object item)
    {
        if (item is not IbaseSection section)
        {
            return false;
        }

        if (!AreTemplateFilterControlsReady())
        {
            return true;
        }

        var typeAllowed =
            (section.ConnectType == IbaseConnectType.Server && TemplateFilterServerCheckBox.IsChecked == true) ||
            (section.ConnectType == IbaseConnectType.File && TemplateFilterFileCheckBox.IsChecked == true) ||
            (section.ConnectType == IbaseConnectType.Web && TemplateFilterWebCheckBox.IsChecked == true) ||
            (section.ConnectType == IbaseConnectType.Other && TemplateFilterOtherCheckBox.IsChecked == true);

        return typeAllowed &&
               MatchesSearch(TemplateSearchTextBox.Text, section.Name, section.ConnectValue, section.ConnectTypeLabel, section.Ref);
    }

    private bool FilterUserProfileBases(object item)
    {
        return item is IbaseSection section &&
               (!AreUserFilterControlsReady() || IsTypeAllowed(
                   section,
                   UserFilterServerCheckBox,
                   UserFilterFileCheckBox,
                   UserFilterWebCheckBox,
                   UserFilterOtherCheckBox)) &&
               MatchesSearch(UserProfileBasesSearchTextBox.Text, section.Name, section.ConnectTypeLabel, section.Ref, section.ConnectValue);
    }

    private static bool IsTypeAllowed(
        IbaseSection section,
        System.Windows.Controls.CheckBox server,
        System.Windows.Controls.CheckBox file,
        System.Windows.Controls.CheckBox web,
        System.Windows.Controls.CheckBox other)
    {
        return (section.ConnectType == IbaseConnectType.Server && server.IsChecked == true) ||
               (section.ConnectType == IbaseConnectType.File && file.IsChecked == true) ||
               (section.ConnectType == IbaseConnectType.Web && web.IsChecked == true) ||
               (section.ConnectType == IbaseConnectType.Other && other.IsChecked == true);
    }

    private static bool MatchesSearch(string? searchText, params string?[] values)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return true;
        }

        var query = searchText.Trim();
        return values.Any(value => !string.IsNullOrWhiteSpace(value) &&
                                   value.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private bool AreTemplateFilterControlsReady()
    {
        return TemplateFilterServerCheckBox is not null &&
               TemplateFilterFileCheckBox is not null &&
               TemplateFilterWebCheckBox is not null &&
               TemplateFilterOtherCheckBox is not null &&
               TemplateSearchTextBox is not null;
    }

    private bool AreAddFilterControlsReady()
    {
        return AddFilterServerCheckBox is not null &&
               AddFilterFileCheckBox is not null &&
               AddFilterWebCheckBox is not null &&
               AddFilterOtherCheckBox is not null;
    }

    private bool AreUserFilterControlsReady()
    {
        return UserFilterServerCheckBox is not null &&
               UserFilterFileCheckBox is not null &&
               UserFilterWebCheckBox is not null &&
               UserFilterOtherCheckBox is not null;
    }
}
