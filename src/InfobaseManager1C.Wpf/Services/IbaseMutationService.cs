using System.IO;
using System.Text;
using InfobaseManager1C.Core.Domain;

namespace InfobaseManager1C.Wpf.Services;

public sealed partial class IbaseMutationService
{
    private readonly ProfileService _profileService;
    private readonly IbasesParserService _parserService;
    private readonly IbasesTextMutationService _textMutationService = new();

    public IbaseMutationService(ProfileService profileService, IbasesParserService parserService)
    {
        _profileService = profileService;
        _parserService = parserService;
    }

    private static string WriteLog(
        string appDirectory,
        string logPrefix,
        IEnumerable<string> headerLines,
        params (string Title, IEnumerable<string> Items)[] sections)
    {
        Directory.CreateDirectory(appDirectory);
        var logPath = Path.Combine(appDirectory, $"{logPrefix}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
        var lines = new List<string>(headerLines);

        foreach (var section in sections)
        {
            lines.Add(section.Title);
            var items = section.Items.ToList();
            if (items.Count == 0)
            {
                lines.Add("(нет)");
            }
            else
            {
                lines.AddRange(items);
            }

            lines.Add(string.Empty);
        }

        File.WriteAllLines(logPath, lines, new UTF8Encoding(false));
        return logPath;
    }
}
