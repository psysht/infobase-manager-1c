using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private static IbaseSection CloneSection(IbaseSection source)
    {
        return new IbaseSection
        {
            Name = source.Name,
            Body = source.Body,
            ConnectType = source.ConnectType,
            CurrentProfileStatus = source.CurrentProfileStatus,
            CurrentProfileConnection = source.CurrentProfileConnection,
            CurrentProfileBaseName = source.CurrentProfileBaseName,
            ConnectValue = source.ConnectValue,
            Server = source.Server,
            Ref = source.Ref
        };
    }

    private bool ContainsManualDuplicate(IbaseSection candidate, IbaseSection? ignoredSection = null)
    {
        var candidateKey = BuildSectionIdentityKey(candidate);
        return _manualSourceSections.Any(item => !ReferenceEquals(item, ignoredSection) &&
                                                 BuildSectionIdentityKey(item) == candidateKey);
    }

    private static string BuildSectionIdentityKey(IbaseSection section)
    {
        return section.ConnectType switch
        {
            IbaseConnectType.Server => $"server|{section.Ref.Trim().ToLowerInvariant()}",
            IbaseConnectType.File => $"file|{section.ConnectValue.Trim().ToLowerInvariant()}",
            IbaseConnectType.Web => $"web|{section.ConnectValue.Trim().ToLowerInvariant()}",
            _ => $"other|{section.Name.Trim().ToLowerInvariant()}|{section.ConnectValue.Trim().ToLowerInvariant()}|{section.Body.Trim().ToLowerInvariant()}"
        };
    }

    private string BuildManualCopyName(string sourceName)
    {
        var baseName = string.IsNullOrWhiteSpace(sourceName) ? "Новая база" : sourceName.Trim();
        var candidate = $"{baseName} - копия";
        var index = 2;

        while (_manualSourceSections.Any(item => string.Equals(item.Name, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{baseName} - копия {index}";
            index++;
        }

        return candidate;
    }

    private void RestoreManualSourceSections(AppConfig config)
    {
        _manualSourceSections.Clear();

        foreach (var section in config.ManualSourceSections.Select(CloneSection))
        {
            _manualSourceSections.Add(section);
        }
    }

    private void ApplyWindowSettings()
    {
        var config = _configService.Load();

        if (config.WindowWidth > 0)
        {
            Width = config.WindowWidth;
        }

        if (config.WindowHeight > 0)
        {
            Height = config.WindowHeight;
        }

        if (config.WindowLeft is double windowLeft && double.IsFinite(windowLeft))
        {
            Left = windowLeft;
        }

        if (config.WindowTop is double windowTop && double.IsFinite(windowTop))
        {
            Top = windowTop;
        }

        if (config.IsWindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void SaveWindowSettings()
    {
        var config = _configService.Load();
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;

        config.WindowWidth = bounds.Width;
        config.WindowHeight = bounds.Height;
        config.WindowLeft = bounds.Left;
        config.WindowTop = bounds.Top;
        config.IsWindowMaximized = WindowState == WindowState.Maximized;
        config.SelectedMainTabIndex = MainTabControl.SelectedIndex;
        config.LastSelectedUserProfilePath = _viewModel.SelectedUserProfile?.ProfilePath ?? string.Empty;
        config.ColumnLayoutVersion = CurrentColumnLayoutVersion;
        config.SourceGridColumnWidths = ReadColumnWidths(AddGrid);
        config.ProfilesGridColumnWidths = ReadColumnWidths(ProfilesGrid);
        config.UserBasesGridColumnWidths = ReadColumnWidths(UserProfileBasesGrid);
        config.TemplateGridColumnWidths = ReadColumnWidths(TemplateGrid);
        config.ManualSourceSections = _manualSourceSections.Select(CloneSection).ToList();
        _configService.Save(config);
    }

    private static List<double> ReadColumnWidths(DataGrid grid)
    {
        return grid.Columns
            .Select(column =>
            {
                var width = column.ActualWidth > 0 ? column.ActualWidth : column.Width.DisplayValue;
                return double.IsFinite(width) && width > 0 ? width : 0;
            })
            .ToList();
    }

    private static void ApplySavedColumnWidths(DataGrid grid, List<double> widths)
    {
        if (widths.Count == 0)
        {
            return;
        }

        for (var index = 0; index < grid.Columns.Count && index < widths.Count; index++)
        {
            var column = grid.Columns[index];
            if (!column.CanUserResize)
            {
                column.Width = new DataGridLength(column.MinWidth);
                continue;
            }

            if (double.IsFinite(widths[index]) && widths[index] > 0)
            {
                var safeWidth = Math.Clamp(widths[index], column.MinWidth, column.MaxWidth);
                column.Width = new DataGridLength(safeWidth);
            }
        }
    }

    private static void AutoFitDataColumns(DataGrid grid)
    {
        foreach (var column in grid.Columns)
        {
            if (!column.CanUserResize)
            {
                column.Width = new DataGridLength(column.MinWidth);
                continue;
            }

            if (column is not DataGridTextColumn textColumn || textColumn.Binding is not System.Windows.Data.Binding binding)
            {
                continue;
            }

            var header = column.Header?.ToString() ?? string.Empty;
            var desiredWidth = MeasureGridText(header, grid, FontWeights.SemiBold) + 30;
            var propertyName = binding.Path?.Path;
            if (!string.IsNullOrWhiteSpace(propertyName))
            {
                foreach (var item in grid.Items.Cast<object>().Take(500))
                {
                    var property = item.GetType().GetProperty(propertyName);
                    var value = property?.GetValue(item)?.ToString() ?? string.Empty;
                    desiredWidth = Math.Max(desiredWidth, MeasureGridText(value, grid, FontWeights.Normal) + 24);
                }
            }

            var maximumWidth = GetAutoFitMaximum(header);
            column.Width = new DataGridLength(Math.Clamp(desiredWidth, Math.Max(column.MinWidth, 70), maximumWidth));
        }
    }

    private static double MeasureGridText(string text, DataGrid grid, FontWeight fontWeight)
    {
        var textBlock = new TextBlock
        {
            Text = text,
            FontFamily = grid.FontFamily,
            FontSize = grid.FontSize,
            FontStyle = grid.FontStyle,
            FontWeight = fontWeight,
            FontStretch = grid.FontStretch
        };
        textBlock.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        return textBlock.DesiredSize.Width;
    }

    private static double GetAutoFitMaximum(string header)
    {
        return header switch
        {
            "Имя базы" => 380,
            "Подключение" => 420,
            "Ref" => 260,
            "У вас" => 220,
            "Тип" => 130,
            _ => 320
        };
    }
}
