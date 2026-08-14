using System.Windows;
using System.Windows.Data;
using InfobaseManager1C.Wpf.Models;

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
        _profilesView = CollectionViewSource.GetDefaultView(_viewModel.UserProfiles);
        _userProfileBasesView = CollectionViewSource.GetDefaultView(_viewModel.UserProfileSections);

        if (_templateView is not null)
        {
            _templateView.Filter = FilterTemplateBase;
        }

        if (_profilesView is not null)
        {
            _profilesView.Filter = FilterProfiles;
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
        _profilesView?.Refresh();
        _userProfileBasesView?.Refresh();
        UpdateVisibleCounts();
        UpdateAddSelectionSummary();
        UpdateTemplateActionSummary();
        UpdateProfilesSummary();
        UpdateUserProfileBasesSummary();
        UpdateOperationSummary();
    }

    private bool OpenTemplateEditorDialog()
    {
        var window = new TemplateEditorWindow(_viewModel)
        {
            Owner = this
        };

        var result = window.ShowDialog();
        if (result == true)
        {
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

        IEnumerable<IbaseSection> sourceCollection = sourceMode switch
        {
            AddSourceMode.ActiveProfile => _viewModel.UserProfileSections,
            AddSourceMode.Manual => _manualSourceSections,
            _ => _viewModel.AddableBases
        };

        AddGrid.ItemsSource = sourceCollection;
        _addView = CollectionViewSource.GetDefaultView(sourceCollection);
        if (_addView is not null)
        {
            _addView.Filter = FilterAddBase;
        }

        if (SourceModeTextBlock is not null)
        {
            SourceModeTextBlock.Text = sourceMode switch
            {
                AddSourceMode.ActiveProfile => "Источник: выбранный профиль Windows",
                AddSourceMode.Manual => "Источник: вручную",
                _ => "Источник: эталонный список"
            };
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
        UpdateOperationSummary();
    }

    private string BuildSelectedProfileSourceDescription()
    {
        var profileName = _viewModel.SelectedUserProfile?.Name;
        return string.IsNullOrWhiteSpace(profileName)
            ? "Профиль Windows не выбран. Выберите его на вкладке «Базы пользователей»."
            : $"Базы профиля Windows «{profileName}». Другой профиль можно выбрать на вкладке «Базы пользователей».";
    }

    private void UpdateVisibleCounts()
    {
        if (AddCountTextBlock is not null)
        {
            AddCountTextBlock.Text = $"Показано: {_addView?.Cast<object>().Count() ?? 0}";
        }

        if (TemplateCountTextBlock is not null)
        {
            TemplateCountTextBlock.Text = $"Показано: {_templateView?.Cast<object>().Count() ?? 0}";
        }

        if (ProfilesCountTextBlock is not null)
        {
            ProfilesCountTextBlock.Text = $"Показано: {_profilesView?.Cast<object>().Count() ?? 0}";
        }

        if (UserProfileBasesCountTextBlock is not null)
        {
            UserProfileBasesCountTextBlock.Text = $"Показано: {_userProfileBasesView?.Cast<object>().Count() ?? 0}";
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

    private bool FilterProfiles(object item)
    {
        if (item is not WindowsProfileItem profile)
        {
            return false;
        }

        if (ProfilesOnlyWithFileCheckBox.IsChecked == true && !profile.HasIbasesFile)
        {
            return false;
        }

        return MatchesSearch(ProfilesSearchTextBox.Text, profile.Name, profile.IbasesPath, profile.FileStatusLabel);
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
