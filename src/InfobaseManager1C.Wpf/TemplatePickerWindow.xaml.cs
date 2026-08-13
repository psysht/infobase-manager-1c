using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.ViewModels;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class TemplatePickerWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private ICollectionView? _templateView;

    public IReadOnlyList<IbaseSection> SelectedSections { get; private set; } = Array.Empty<IbaseSection>();

    public TemplatePickerWindow(MainWindowViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = _viewModel;
        _templateView = CollectionViewSource.GetDefaultView(_viewModel.TemplateSections);
        if (_templateView is not null)
        {
            _templateView.Filter = FilterTemplate;
        }

        RefreshView();
    }

    private bool FilterTemplate(object item)
    {
        if (item is not IbaseSection section)
        {
            return false;
        }

        var query = SearchTextBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return Contains(section.Name, query) ||
               Contains(section.ConnectTypeLabel, query) ||
               Contains(section.Ref, query) ||
               Contains(section.ConnectValue, query);
    }

    private static bool Contains(string? value, string query)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               value.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void RefreshView()
    {
        _templateView?.Refresh();
        CountTextBlock.Text = $"Показано: {_templateView?.Cast<object>().Count() ?? 0}";
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var count = TemplateGrid.SelectedItems.Count;
        SummaryTextBlock.Text = count == 0
            ? "Выберите одну или несколько баз из эталона."
            : $"Выбрано баз из эталона: {count}.";
    }

    private void SearchTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        RefreshView();
    }

    private void TemplateGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateSummary();
    }

    private void SelectAllButton_Click(object sender, RoutedEventArgs e)
    {
        TemplateGrid.SelectAll();
        UpdateSummary();
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = TemplateGrid.SelectedItems.Cast<IbaseSection>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Выберите хотя бы одну базу из эталона.", "Эталонный список", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SelectedSections = selected;
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
