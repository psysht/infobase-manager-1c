using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using InfobaseManager1C.Wpf.Models;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using KeyboardFocusChangedEventArgs = System.Windows.Input.KeyboardFocusChangedEventArgs;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using TextChangedEventArgs = System.Windows.Controls.TextChangedEventArgs;
using TextCompositionEventArgs = System.Windows.Input.TextCompositionEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace InfobaseManager1C.Wpf.Controls;

public partial class UserProfilePicker : UserControl
{
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource), typeof(IEnumerable), typeof(UserProfilePicker),
        new PropertyMetadata(null, OnItemsSourceChanged));

    public static readonly DependencyProperty SelectedProfileProperty = DependencyProperty.Register(
        nameof(SelectedProfile), typeof(WindowsProfileItem), typeof(UserProfilePicker),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnSelectedProfileChanged));

    private readonly ObservableCollection<WindowsProfileItem> _suggestions = [];
    private INotifyCollectionChanged? _observableItemsSource;
    private WindowsProfileItem? _selectionBeforeEdit;
    private bool _editing;
    private bool _showAllSuggestions;
    private bool _updatingText;

    public UserProfilePicker()
    {
        InitializeComponent();
        SuggestionsListBox.ItemsSource = _suggestions;
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public WindowsProfileItem? SelectedProfile
    {
        get => (WindowsProfileItem?)GetValue(SelectedProfileProperty);
        set => SetValue(SelectedProfileProperty, value);
    }

    public event EventHandler? SelectionChanged;

    private static void OnItemsSourceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var picker = (UserProfilePicker)sender;
        picker.ObserveItemsSource(e.OldValue as INotifyCollectionChanged, e.NewValue as INotifyCollectionChanged);
        picker.EnsureSelection();
        picker.RefreshSuggestions();
    }

    private static void OnSelectedProfileChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var picker = (UserProfilePicker)sender;
        if (!picker._editing)
        {
            picker.ShowSelectedProfile();
        }

        if (!ReferenceEquals(e.OldValue, e.NewValue))
        {
            picker.SelectionChanged?.Invoke(picker, EventArgs.Empty);
        }
    }

    private void ObserveItemsSource(INotifyCollectionChanged? oldSource, INotifyCollectionChanged? newSource)
    {
        if (oldSource is not null)
        {
            oldSource.CollectionChanged -= ItemsSource_CollectionChanged;
        }

        _observableItemsSource = newSource;
        if (_observableItemsSource is not null)
        {
            _observableItemsSource.CollectionChanged += ItemsSource_CollectionChanged;
        }
    }

    private void ItemsSource_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        EnsureSelection();
        RefreshSuggestions();
    }

    private void EnsureSelection()
    {
        var profiles = GetProfiles();
        if (profiles.Count == 0)
        {
            SetCurrentValue(SelectedProfileProperty, null);
        }
        else if (SelectedProfile is null || !profiles.Contains(SelectedProfile))
        {
            SetCurrentValue(SelectedProfileProperty, profiles[0]);
        }
    }

    private void InputTextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        BeginEditing();
        InputTextBox.SelectAll();
    }

    private void InputTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!InputTextBox.IsKeyboardFocusWithin && _editing)
            {
                CancelEditing();
            }
        });
    }

    private void InputTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        BeginEditing();
        _showAllSuggestions = false;
    }

    private void InputTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updatingText)
        {
            return;
        }

        BeginEditing();
        _showAllSuggestions = false;
        RefreshSuggestions();
        SuggestionsPopup.IsOpen = !string.IsNullOrWhiteSpace(InputTextBox.Text) && _suggestions.Count > 0;
    }

    private void InputTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Down or Key.Up)
        {
            BeginEditing();
            if (!SuggestionsPopup.IsOpen)
            {
                _showAllSuggestions = true;
                RefreshSuggestions();
                SuggestionsPopup.IsOpen = _suggestions.Count > 0;
            }

            if (_suggestions.Count > 0)
            {
                var offset = e.Key == Key.Down ? 1 : -1;
                var currentIndex = SuggestionsListBox.SelectedIndex;
                SuggestionsListBox.SelectedIndex = currentIndex < 0
                    ? (e.Key == Key.Down ? 0 : _suggestions.Count - 1)
                    : Math.Clamp(currentIndex + offset, 0, _suggestions.Count - 1);
                SuggestionsListBox.ScrollIntoView(SuggestionsListBox.SelectedItem);
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && SuggestionsPopup.IsOpen &&
            SuggestionsListBox.SelectedItem is WindowsProfileItem profile)
        {
            CommitSelection(profile);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            CancelEditing();
            e.Handled = true;
        }
    }

    private void OpenListButton_Click(object sender, RoutedEventArgs e)
    {
        BeginEditing();
        _showAllSuggestions = true;
        RefreshSuggestions();
        SuggestionsPopup.IsOpen = _suggestions.Count > 0;
        InputTextBox.Focus();
        InputTextBox.SelectAll();
    }

    private void SuggestionsListBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        while (source is not null && source is not ListBoxItem)
        {
            source = VisualTreeHelper.GetParent(source);
        }

        if (source is ListBoxItem { DataContext: WindowsProfileItem profile })
        {
            CommitSelection(profile);
            e.Handled = true;
        }
    }

    private void BeginEditing()
    {
        if (!_editing)
        {
            _editing = true;
            _selectionBeforeEdit = SelectedProfile;
        }
    }

    private void CommitSelection(WindowsProfileItem profile)
    {
        _editing = false;
        _showAllSuggestions = false;
        SuggestionsPopup.IsOpen = false;
        SetCurrentValue(SelectedProfileProperty, profile);
        ShowSelectedProfile();
        InputTextBox.Focus();
        InputTextBox.SelectAll();
    }

    private void CancelEditing()
    {
        _editing = false;
        _showAllSuggestions = false;
        SuggestionsPopup.IsOpen = false;
        if (_selectionBeforeEdit is not null && GetProfiles().Contains(_selectionBeforeEdit))
        {
            SetCurrentValue(SelectedProfileProperty, _selectionBeforeEdit);
        }

        ShowSelectedProfile();
    }

    private void ShowSelectedProfile()
    {
        if (InputTextBox is null)
        {
            return;
        }

        _updatingText = true;
        try
        {
            InputTextBox.Text = SelectedProfile?.DisplayLabel ?? string.Empty;
            InputTextBox.CaretIndex = InputTextBox.Text.Length;
        }
        finally
        {
            _updatingText = false;
        }
    }

    private void RefreshSuggestions()
    {
        if (SuggestionsListBox is null)
        {
            return;
        }

        var query = _showAllSuggestions ? string.Empty : InputTextBox.Text.Trim();
        var matches = GetProfiles().Where(profile => Matches(profile, query)).ToList();
        _suggestions.Clear();
        foreach (var profile in matches)
        {
            _suggestions.Add(profile);
        }

        SuggestionsListBox.SelectedIndex = _suggestions.Count > 0 ? 0 : -1;
    }

    private List<WindowsProfileItem> GetProfiles() =>
        ItemsSource?.Cast<object>().OfType<WindowsProfileItem>().ToList() ?? [];

    private static bool Matches(WindowsProfileItem profile, string query) =>
        string.IsNullOrWhiteSpace(query) ||
        profile.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        profile.DisplayLabel.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        profile.ProfilePath.Contains(query, StringComparison.OrdinalIgnoreCase);
}
