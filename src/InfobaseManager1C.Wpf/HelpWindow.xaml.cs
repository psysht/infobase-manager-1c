using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using InfobaseManager1C.Wpf.Services;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class HelpWindow : Window
{
    public HelpWindow()
    {
        InitializeComponent();
        LoadProgramInfo();
        LoadHelpDocument();
    }

    private void LoadProgramInfo()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? assembly.GetName().Version?.ToString(3)
                      ?? "не указана";
        var copyright = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright
                        ?? "Сведения о правообладателе не указаны";

        ProgramInfoTextBlock.Text = $"Версия {version}  •  {copyright}";
    }

    private void LoadHelpDocument()
    {
        if (!File.Exists(AppPaths.HelpPath))
        {
            throw new FileNotFoundException("Файл пользовательской справки не найден.", AppPaths.HelpPath);
        }

        var lines = File.ReadAllLines(AppPaths.HelpPath);
        HelpDocument.Blocks.Clear();

        for (var index = 0; index < lines.Length;)
        {
            var line = lines[index].TrimEnd();
            if (string.IsNullOrWhiteSpace(line))
            {
                index++;
                continue;
            }

            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                index = AddCodeBlock(lines, index + 1);
                continue;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                HelpDocument.Blocks.Add(CreateHeading(line[4..], 16, new Thickness(0, 14, 0, 5)));
                index++;
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                HelpDocument.Blocks.Add(CreateHeading(line[3..], 19, new Thickness(0, 20, 0, 7)));
                index++;
                continue;
            }

            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                HelpDocument.Blocks.Add(CreateHeading(line[2..], 24, new Thickness(0, 0, 0, 12)));
                index++;
                continue;
            }

            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                index = AddList(lines, index, TextMarkerStyle.Disc, IsBulletLine);
                continue;
            }

            if (IsNumberedLine(line))
            {
                index = AddList(lines, index, TextMarkerStyle.Decimal, IsNumberedLine);
                continue;
            }

            index = AddParagraph(lines, index);
        }
    }

    private int AddParagraph(string[] lines, int startIndex)
    {
        var content = new List<string>();
        var index = startIndex;

        while (index < lines.Length)
        {
            var line = lines[index].Trim();
            if (string.IsNullOrWhiteSpace(line) || (index > startIndex && IsBlockStart(line)))
            {
                break;
            }

            content.Add(line);
            index++;
        }

        HelpDocument.Blocks.Add(new Paragraph(new Run(CleanInline(string.Join(" ", content))))
        {
            Margin = new Thickness(0, 0, 0, 9),
            LineHeight = 21
        });

        return index;
    }

    private int AddList(
        string[] lines,
        int startIndex,
        TextMarkerStyle markerStyle,
        Func<string, bool> belongsToList)
    {
        var list = new System.Windows.Documents.List
        {
            MarkerStyle = markerStyle,
            Margin = new Thickness(18, 0, 0, 10),
            Padding = new Thickness(14, 0, 0, 0)
        };

        var index = startIndex;
        while (index < lines.Length && belongsToList(lines[index].Trim()))
        {
            var text = markerStyle == TextMarkerStyle.Decimal
                ? RemoveNumberPrefix(lines[index].Trim())
                : lines[index].Trim()[2..];
            list.ListItems.Add(new ListItem(new Paragraph(new Run(CleanInline(text)))
            {
                Margin = new Thickness(0, 0, 0, 4),
                LineHeight = 20
            }));
            index++;
        }

        HelpDocument.Blocks.Add(list);
        return index;
    }

    private int AddCodeBlock(string[] lines, int startIndex)
    {
        var content = new List<string>();
        var index = startIndex;
        while (index < lines.Length && !lines[index].TrimStart().StartsWith("```", StringComparison.Ordinal))
        {
            content.Add(lines[index]);
            index++;
        }

        HelpDocument.Blocks.Add(new Paragraph(new Run(string.Join(Environment.NewLine, content)))
        {
            Margin = new Thickness(0, 2, 0, 12),
            Padding = new Thickness(10, 8, 10, 8),
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 250, 252)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(208, 213, 221)),
            BorderThickness = new Thickness(1),
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            FontSize = 13
        });

        return index < lines.Length ? index + 1 : index;
    }

    private static Paragraph CreateHeading(string text, double fontSize, Thickness margin)
    {
        return new Paragraph(new Run(CleanInline(text)))
        {
            Margin = margin,
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 24, 40)),
            KeepWithNext = true
        };
    }

    private static bool IsBulletLine(string line) => line.StartsWith("- ", StringComparison.Ordinal);

    private static bool IsBlockStart(string line) =>
        line.StartsWith("```", StringComparison.Ordinal) ||
        line.StartsWith("# ", StringComparison.Ordinal) ||
        line.StartsWith("## ", StringComparison.Ordinal) ||
        line.StartsWith("### ", StringComparison.Ordinal) ||
        IsBulletLine(line) ||
        IsNumberedLine(line);

    private static bool IsNumberedLine(string line)
    {
        var dotIndex = line.IndexOf('.');
        return dotIndex > 0 && dotIndex < 4 && line[..dotIndex].All(char.IsDigit) &&
               line.Length > dotIndex + 1 && line[dotIndex + 1] == ' ';
    }

    private static string RemoveNumberPrefix(string line)
    {
        var dotIndex = line.IndexOf('.');
        return dotIndex >= 0 ? line[(dotIndex + 1)..].TrimStart() : line;
    }

    private static string CleanInline(string text) => text.Replace("`", string.Empty, StringComparison.Ordinal);

    private void OpenOperationLogButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            new ShellService().OpenInNotepad(AppPaths.OperationLogPath);
        }
        catch (FileNotFoundException)
        {
            MessageBox.Show(this, "Журнал пока пуст: изменяющие операции ещё не выполнялись.", "Журнал операций", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Открытие журнала", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
