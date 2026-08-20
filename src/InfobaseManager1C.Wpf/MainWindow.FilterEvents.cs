using System.Windows;
using System.Windows.Controls;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private void TemplateSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _templateView?.Refresh();
        UpdateVisibleCounts();
        UpdateTemplateActionSummary();
    }

    private void TemplateFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!AreTemplateFilterControlsReady())
        {
            return;
        }

        if (TemplateFilterServerCheckBox.IsChecked != true &&
            TemplateFilterFileCheckBox.IsChecked != true &&
            TemplateFilterWebCheckBox.IsChecked != true &&
            TemplateFilterOtherCheckBox.IsChecked != true)
        {
            if (sender is System.Windows.Controls.CheckBox changedCheckBox)
            {
                changedCheckBox.IsChecked = true;
            }
        }

        _templateView?.Refresh();
        UpdateVisibleCounts();
        UpdateTemplateActionSummary();
    }

    private void AddFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!AreAddFilterControlsReady())
        {
            return;
        }

        EnsureAtLeastOneTypeFilterSelected(
            sender,
            AddFilterServerCheckBox,
            AddFilterFileCheckBox,
            AddFilterWebCheckBox,
            AddFilterOtherCheckBox);
        _addView?.Refresh();
        UpdateVisibleCounts();
        UpdateAddSelectionSummary();
    }

    private void UserFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!AreUserFilterControlsReady())
        {
            return;
        }

        EnsureAtLeastOneTypeFilterSelected(
            sender,
            UserFilterServerCheckBox,
            UserFilterFileCheckBox,
            UserFilterWebCheckBox,
            UserFilterOtherCheckBox);
        _userProfileBasesView?.Refresh();
        UpdateVisibleCounts();
        UpdateUserProfileBasesSummary();
    }

}
