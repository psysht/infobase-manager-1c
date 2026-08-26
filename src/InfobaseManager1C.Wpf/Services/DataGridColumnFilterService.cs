using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using DataBinding = System.Windows.Data.Binding;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf.Services;

internal static class DataGridColumnFilterService
{
    private static readonly ConditionalWeakTable<DataGrid, FilterState> States = new();

    public static readonly DependencyProperty IsFilterActiveProperty = DependencyProperty.RegisterAttached(
        "IsFilterActive",
        typeof(bool),
        typeof(DataGridColumnFilterService),
        new FrameworkPropertyMetadata(false));

    public static bool GetIsFilterActive(DependencyObject element) =>
        (bool)element.GetValue(IsFilterActiveProperty);

    public static void SetIsFilterActive(DependencyObject element, bool value) =>
        element.SetValue(IsFilterActiveProperty, value);

    public static void ShowFilter(DataGridColumnHeader header)
    {
        var grid = FindVisualParent<DataGrid>(header);
        var propertyPath = GetPropertyPath(header.Column);
        if (grid?.ItemsSource is not IEnumerable source || string.IsNullOrWhiteSpace(propertyPath))
        {
            return;
        }

        var view = CollectionViewSource.GetDefaultView(grid.ItemsSource);
        if (!view.CanFilter)
        {
            MessageBox.Show(
                "Этот список не поддерживает фильтрацию.",
                "Фильтр столбца",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var state = States.GetOrCreateValue(grid);
        if (!ReferenceEquals(state.View, view))
        {
            state.Reset(view);
        }
        state.TrackHeader(header);

        var values = source.Cast<object>()
            .Select(item => CreateValue(GetPropertyValue(item, propertyPath)))
            .DistinctBy(value => value.Key, StringComparer.Ordinal)
            .OrderBy(value => value.Display, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (values.Count == 0)
        {
            return;
        }

        state.ColumnFilters.TryGetValue(propertyPath, out var selectedKeys);
        var window = new ColumnFilterWindow(
            header.Column.Header?.ToString() ?? propertyPath,
            values,
            selectedKeys)
        {
            Owner = Window.GetWindow(grid)
        };

        if (window.ShowDialog() != true)
        {
            return;
        }

        if (window.ResetRequested || window.SelectedKeys.Count == values.Count)
        {
            state.ColumnFilters.Remove(propertyPath);
            SetIsFilterActive(header, false);
        }
        else
        {
            state.ColumnFilters[propertyPath] = window.SelectedKeys.ToHashSet(StringComparer.Ordinal);
            SetIsFilterActive(header, true);
        }

        ApplyFilters(state);
    }

    private static void ApplyFilters(FilterState state)
    {
        state.View!.Filter = item =>
            (state.BaseFilter?.Invoke(item) ?? true) &&
            state.ColumnFilters.All(filter =>
                filter.Value.Contains(CreateValue(GetPropertyValue(item, filter.Key)).Key));
        state.View.Refresh();
    }

    private static string? GetPropertyPath(DataGridColumn column)
    {
        if (column is DataGridBoundColumn boundColumn &&
            boundColumn.Binding is DataBinding binding &&
            !string.IsNullOrWhiteSpace(binding.Path?.Path))
        {
            return binding.Path.Path;
        }

        return string.IsNullOrWhiteSpace(column.SortMemberPath) ? null : column.SortMemberPath;
    }

    private static object? GetPropertyValue(object? item, string propertyPath)
    {
        var value = item;
        foreach (var segment in propertyPath.Split('.'))
        {
            if (value is null)
            {
                return null;
            }

            var property = value.GetType().GetProperty(segment);
            if (property is null)
            {
                return null;
            }

            value = property.GetValue(value);
        }

        return value;
    }

    private static (string Key, string Display) CreateValue(object? value)
    {
        if (value is null || string.IsNullOrEmpty(value.ToString()))
        {
            return ("<null>", "(пусто)");
        }

        var display = Convert.ToString(value, CultureInfo.CurrentCulture) ?? value.ToString()!;
        return ($"{value.GetType().FullName}\u001f{display}", display);
    }

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child is not null)
        {
            if (child is T match)
            {
                return match;
            }

            child = System.Windows.Media.VisualTreeHelper.GetParent(child);
        }

        return null;
    }

    private sealed class FilterState
    {
        public ICollectionView? View { get; private set; }
        public Predicate<object>? BaseFilter { get; private set; }
        public Dictionary<string, HashSet<string>> ColumnFilters { get; } = new(StringComparer.Ordinal);
        private List<WeakReference<DataGridColumnHeader>> Headers { get; } = [];

        public void TrackHeader(DataGridColumnHeader header)
        {
            if (!Headers.Any(reference => reference.TryGetTarget(out var target) && ReferenceEquals(target, header)))
            {
                Headers.Add(new WeakReference<DataGridColumnHeader>(header));
            }
        }

        public void Reset(ICollectionView view)
        {
            foreach (var reference in Headers)
            {
                if (reference.TryGetTarget(out var header))
                {
                    SetIsFilterActive(header, false);
                }
            }

            View = view;
            BaseFilter = view.Filter;
            ColumnFilters.Clear();
            Headers.Clear();
        }
    }
}
