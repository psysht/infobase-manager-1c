using System.IO;
using System.Text;
using System.Windows;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace InfobaseManager1C.Wpf;

public partial class TextReportWindow : Window
{
    private readonly string _content;

    public TextReportWindow(string title, string content)
    {
        _content = content;
        InitializeComponent();
        DataContext = new ReportViewModel
        {
            Title = title,
            Content = content
        };
    }

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Сохранить отчет",
            Filter = "Текстовый файл (*.txt)|*.txt|Все файлы (*.*)|*.*",
            FileName = "report.txt"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        File.WriteAllText(dialog.FileName, _content, new UTF8Encoding(false));
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private sealed class ReportViewModel
    {
        public string Title { get; init; } = string.Empty;
        public string Content { get; init; } = string.Empty;
    }
}
