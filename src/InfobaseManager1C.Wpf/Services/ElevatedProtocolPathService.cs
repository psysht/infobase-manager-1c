using System.IO;

namespace InfobaseManager1C.Wpf.Services;

internal static class ElevatedProtocolPathService
{
    private const string DirectoryName = ".uac";

    public static string CreateRequestPath(string filePrefix, string requestSuffix)
    {
        var directory = EnsureDirectory();
        return Path.Combine(directory, $"{filePrefix}{Guid.NewGuid():N}{requestSuffix}");
    }

    public static string Validate(string path, string filePrefix, string suffix)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = EnsureDirectory();
        if (!string.Equals(Path.GetDirectoryName(fullPath), directory, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Файл запроса находится вне служебного каталога программы.");
        }

        var name = Path.GetFileName(fullPath);
        if (!name.StartsWith(filePrefix, StringComparison.Ordinal) ||
            !name.EndsWith(suffix, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Недопустимое имя файла запроса.");
        }

        var id = name[filePrefix.Length..^suffix.Length];
        if (!Guid.TryParseExact(id, "N", out _))
        {
            throw new InvalidDataException("Недопустимый идентификатор запроса.");
        }

        return fullPath;
    }

    public static void TryRemoveDirectory()
    {
        try
        {
            var directory = GetDirectoryPath();
            if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
        catch
        {
            // Остаток пустого служебного каталога не должен скрывать результат операции.
        }
    }

    private static string EnsureDirectory()
    {
        var directory = GetDirectoryPath();
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Служебный каталог UAC не должен быть ссылкой.");
        }

        return directory;
    }

    private static string GetDirectoryPath() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, DirectoryName));
}
