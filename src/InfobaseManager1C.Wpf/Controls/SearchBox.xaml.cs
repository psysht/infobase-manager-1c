using System.Windows;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using TextChangedEventArgs = System.Windows.Controls.TextChangedEventArgs;
using TextChangedEventHandler = System.Windows.Controls.TextChangedEventHandler;
using UserControl = System.Windows.Controls.UserControl;

namespace InfobaseManager1C.Wpf.Controls;

public partial class SearchBox : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(SearchBox),
        new FrameworkPropertyMetadata(
            string.Empty,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnTextChanged));

    private bool _updatingText;

    public SearchBox()
    {
        InitializeComponent();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public event TextChangedEventHandler? TextChanged;

    public new bool Focus() => InputTextBox.Focus();

    private static void OnTextChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var control = (SearchBox)sender;
        var text = e.NewValue as string ?? string.Empty;
        if (string.Equals(control.InputTextBox.Text, text, StringComparison.Ordinal))
        {
            return;
        }

        control._updatingText = true;
        try
        {
            control.InputTextBox.Text = text;
            control.InputTextBox.CaretIndex = text.Length;
        }
        finally
        {
            control._updatingText = false;
        }
    }

    private void InputTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_updatingText)
        {
            SetCurrentValue(TextProperty, InputTextBox.Text);
        }

        ClearButton.Visibility = string.IsNullOrEmpty(InputTextBox.Text)
            ? Visibility.Collapsed
            : Visibility.Visible;
        TextChanged?.Invoke(this, e);
    }

    private void InputTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || string.IsNullOrEmpty(InputTextBox.Text))
        {
            return;
        }

        ClearSearch();
        e.Handled = true;
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e) => ClearSearch();

    private void ClearSearch()
    {
        InputTextBox.Clear();
        InputTextBox.Focus();
    }
}
