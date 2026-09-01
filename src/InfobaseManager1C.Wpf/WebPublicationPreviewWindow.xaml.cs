using System.Windows;
using InfobaseManager1C.Core.WebPublishing;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;

namespace InfobaseManager1C.Wpf;

public partial class WebPublicationPreviewWindow : Window
{
    public WebPublicationPreviewWindow(WebPublicationPlan plan, IReadOnlyList<WebPublicationRow> rows)
    {
        InitializeComponent();
        var global = plan.GlobalIssues.Select(issue => issue.Message).ToList();
        SummaryTextBlock.Text =
            $"Резервные копии: {AppPaths.WebPublicationBackupRoot}. Публикаций: {plan.Items.Count}. " +
            (global.Count == 0 ? "Общая проверка пройдена." : string.Join(" ", global));
        PreviewGrid.ItemsSource = plan.Items.Select(item =>
        {
            var row = rows.FirstOrDefault(candidate => ReferenceEquals(candidate.Publication, item.Publication)) ??
                      rows.FirstOrDefault(candidate => string.Equals(
                          candidate.Name,
                          item.Publication.Name,
                          StringComparison.OrdinalIgnoreCase));
            return new PreviewRow(
                item.Publication.Name,
                item.Publication.IsExisting ? "Переопубликовать" : "Создать",
                row?.ChangeSummary ?? "Параметры изменены",
                item.Publication.ApplicationPool,
                item.Issues.Count == 0 ? "Готово" : string.Join("; ", item.Issues.Select(issue => issue.Message)));
        }).ToList();
        ApplyButton.IsEnabled = plan.CanApply;
        if (!plan.CanApply)
        {
            var blockingReasons = plan.GlobalIssues
                .Concat(plan.Items.SelectMany(item => item.Issues))
                .Where(issue => issue.Severity == WebPublicationIssueSeverity.Error)
                .Select(issue => issue.Message)
                .Distinct(StringComparer.CurrentCulture)
                .ToList();
            var blockingText = string.Join(Environment.NewLine, blockingReasons.Select(reason => $"• {reason}"));
            BlockingReasonsTextBlock.Text = blockingText;
            BlockingReasonsBorder.Visibility = Visibility.Visible;
            ApplyButton.ToolTip = "Сначала устраните перечисленные ошибки проверки.";
            UacExplanationTextBlock.Text =
                "UAC появится только после устранения ошибок и нажатия кнопки «Применить через IIS».";
        }
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private sealed record PreviewRow(string Name, string Action, string Changes, string Pool, string Issues);
}
