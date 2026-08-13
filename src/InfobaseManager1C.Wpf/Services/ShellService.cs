using System.Diagnostics;
using System.IO;

namespace InfobaseManager1C.Wpf.Services;

public sealed class ShellService
{
    public void OpenFileIfExists(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Файл не найден.", path);
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }

    public void OpenInNotepad(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Файл не найден.", path);
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = GetSystemExecutable("notepad.exe"),
            UseShellExecute = false,
            ArgumentList = { Path.GetFullPath(path) }
        });
    }

    private static string GetSystemExecutable(string fileName)
    {
        var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
        if (string.IsNullOrWhiteSpace(systemDirectory))
        {
            throw new InvalidOperationException("Не удалось определить системный каталог Windows.");
        }

        return Path.Combine(systemDirectory, fileName);
    }
}
