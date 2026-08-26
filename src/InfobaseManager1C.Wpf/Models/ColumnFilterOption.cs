using InfobaseManager1C.Wpf.Infrastructure;

namespace InfobaseManager1C.Wpf.Models;

public sealed class ColumnFilterOption : ObservableObject
{
    private bool _isSelected;

    public required string Key { get; init; }
    public required string Display { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
