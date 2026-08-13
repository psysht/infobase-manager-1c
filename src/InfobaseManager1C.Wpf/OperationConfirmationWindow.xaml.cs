using System.Windows;

namespace InfobaseManager1C.Wpf;

public partial class OperationConfirmationWindow : Window
{
    public OperationConfirmationWindow(string title, string message, string confirmButtonText)
    {
        InitializeComponent();
        Title = title;
        MessageTextBlock.Text = message;
        ConfirmButton.Content = confirmButtonText;
        if (string.Equals(confirmButtonText, "Удалить", StringComparison.OrdinalIgnoreCase))
        {
            ConfirmButton.Style = (Style)FindResource("DangerActionButtonStyle");
        }
    }

    public bool CreateBackup => CreateBackupCheckBox.IsChecked == true;

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
