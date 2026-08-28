using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf;

public partial class ColumnFilterWindow : Window
{
    private readonly IReadOnlyList<ColumnFilterOption> _options;
    private readonly ICollectionView _view;

    public ColumnFilterWindow(
        string columnName,
        IReadOnlyList<(string Key, string Display)> values,
        IReadOnlySet<string>? selectedKeys)
    {
        InitializeComponent();
        HeaderTextBlock.Text = $"Фильтр: {columnName}";
        _options = values
            .Select(value => new ColumnFilterOption
            {
                Key = value.Key,
                Display = value.Display,
                IsSelected = selectedKeys is null || selectedKeys.Contains(value.Key)
            })
            .ToList();
        ValuesListBox.ItemsSource = _options;
        _view = CollectionViewSource.GetDefaultView(_options);
        _view.Filter = FilterOption;
        Loaded += (_, _) => SearchTextBox.Focus();
    }

    public bool ResetRequested { get; private set; }
    public IReadOnlySet<string> SelectedKeys => _options
        .Where(option => option.IsSelected)
        .Select(option => option.Key)
        .ToHashSet(StringComparer.Ordinal);

    private void SearchTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => _view.Refresh();

    private bool FilterOption(object item) =>
        item is ColumnFilterOption option && MatchesSearch(option);

    private bool MatchesSearch(ColumnFilterOption option) =>
        string.IsNullOrWhiteSpace(SearchTextBox.Text) ||
        option.Display.Contains(SearchTextBox.Text.Trim(), StringComparison.OrdinalIgnoreCase);

    private void SelectShownButton_Click(object sender, RoutedEventArgs e) => SetShownSelection(true);
    private void ClearShownButton_Click(object sender, RoutedEventArgs e) => SetShownSelection(false);

    private void SetShownSelection(bool selected)
    {
        foreach (var option in _view.Cast<ColumnFilterOption>())
        {
            option.IsSelected = selected;
        }
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        ResetRequested = true;
        DialogResult = true;
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(SearchTextBox.Text))
        {
            foreach (var option in _options.Where(option => !MatchesSearch(option)))
            {
                option.IsSelected = false;
            }
        }

        DialogResult = true;
    }
}
