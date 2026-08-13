namespace InfobaseManager1C.Wpf.Models;

public sealed class AppConfig
{
    public string LastTargetRef { get; set; } = string.Empty;
    public string LastNewServer { get; set; } = string.Empty;
    public double WindowWidth { get; set; } = 1400;
    public double WindowHeight { get; set; } = 900;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool IsWindowMaximized { get; set; }
    public int SelectedMainTabIndex { get; set; }
    public string LastSelectedUserProfilePath { get; set; } = string.Empty;
    public int ColumnLayoutVersion { get; set; }
    public List<double> SourceGridColumnWidths { get; set; } = new();
    public List<double> ProfilesGridColumnWidths { get; set; } = new();
    public List<double> UserBasesGridColumnWidths { get; set; } = new();
    public List<double> TemplateGridColumnWidths { get; set; } = new();
    public List<IbaseSection> ManualSourceSections { get; set; } = new();
}
