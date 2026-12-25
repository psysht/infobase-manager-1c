namespace InfobaseManager1C.Wpf.Models;

public sealed class AppConfig
{
    public double WindowWidth { get; set; } = 1400;
    public double WindowHeight { get; set; } = 1000;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool IsWindowMaximized { get; set; }
    public int SelectedMainTabIndex { get; set; }
    public bool AutoUpdateCheck { get; set; } = true;
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }
    public string LastSelectedUserProfilePath { get; set; } = string.Empty;
    public int ColumnLayoutVersion { get; set; }
    public List<double> SourceGridColumnWidths { get; set; } = new();
    public List<double> UserBasesGridColumnWidths { get; set; } = new();
    public List<double> TemplateGridColumnWidths { get; set; } = new();
}
