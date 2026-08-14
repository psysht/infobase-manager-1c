using System.IO;
using System.Text.Json;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public AppConfig Load()
    {
        if (!File.Exists(AppPaths.ConfigPath))
        {
            return new AppConfig();
        }

        try
        {
            var raw = File.ReadAllText(AppPaths.ConfigPath);
            return JsonSerializer.Deserialize<AppConfig>(raw, JsonOptions) ?? new AppConfig();
        }
        catch
        {
            return new AppConfig();
        }
    }

    public void Save(AppConfig config)
    {
        Normalize(config);
        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(AppPaths.ConfigPath, json);
    }

    private static void Normalize(AppConfig config)
    {
        config.WindowWidth = PositiveFiniteOrDefault(config.WindowWidth, 1400);
        config.WindowHeight = PositiveFiniteOrDefault(config.WindowHeight, 1000);
        config.WindowLeft = FiniteOrNull(config.WindowLeft);
        config.WindowTop = FiniteOrNull(config.WindowTop);
        config.SourceGridColumnWidths = NormalizeWidths(config.SourceGridColumnWidths);
        config.ProfilesGridColumnWidths = NormalizeWidths(config.ProfilesGridColumnWidths);
        config.UserBasesGridColumnWidths = NormalizeWidths(config.UserBasesGridColumnWidths);
        config.TemplateGridColumnWidths = NormalizeWidths(config.TemplateGridColumnWidths);
    }

    private static double PositiveFiniteOrDefault(double value, double fallback)
    {
        return double.IsFinite(value) && value > 0 ? value : fallback;
    }

    private static double? FiniteOrNull(double? value)
    {
        return value.HasValue && double.IsFinite(value.Value) ? value : null;
    }

    private static List<double> NormalizeWidths(IEnumerable<double>? widths)
    {
        return widths?
            .Select(width => double.IsFinite(width) && width > 0 ? width : 0)
            .ToList() ?? new List<double>();
    }
}
