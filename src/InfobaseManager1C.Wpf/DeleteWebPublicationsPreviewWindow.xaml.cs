using System.Windows;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf;

public partial class DeleteWebPublicationsPreviewWindow : Window
{
    public DeleteWebPublicationsPreviewWindow(
        IReadOnlyList<WebPublicationRow> publications,
        int draftCount)
    {
        InitializeComponent();
        PublicationsGrid.ItemsSource = publications.Select(row => new DeletePreviewRow(
            row.Name,
            row.Publication.IisApplication,
            row.Directory,
            row.ApplicationPool)).ToList();
        SummaryTextBlock.Text =
            $"Будет удалено приложений IIS: {publications.Count}." +
            (draftCount > 0 ? $" Также будет убрано черновиков из списка: {draftCount}." : string.Empty);
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private sealed record DeletePreviewRow(
        string Name,
        string IisApplication,
        string Directory,
        string ApplicationPool);
}
