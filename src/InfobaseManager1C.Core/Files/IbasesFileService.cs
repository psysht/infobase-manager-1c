using System.Security.Cryptography;
using System.Text;

namespace InfobaseManager1C.Core.Files;

public sealed class IbasesFileService
{
    static IbasesFileService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public IbasesFileSnapshot Read(string path, bool allowMissing = false)
    {
        var fullPath = ValidatePath(path);
        if (!File.Exists(fullPath))
        {
            if (allowMissing)
            {
                return IbasesFileSnapshot.Missing(fullPath);
            }

            throw new FileNotFoundException("Файл списка баз не найден.", fullPath);
        }

        var bytes = ReadAllBytesShared(fullPath);
        var (encoding, preambleLength, formatEncoding, hasBom) = DetectEncoding(bytes);
        var content = encoding.GetString(bytes, preambleLength, bytes.Length - preambleLength);
        var newLine = DetectNewLine(content);

        return new IbasesFileSnapshot(
            fullPath,
            Exists: true,
            content,
            new IbasesTextFormat(formatEncoding, hasBom, newLine),
            Convert.ToHexString(SHA256.HashData(bytes)));
    }

    public bool IsCurrent(IbasesFileSnapshot expected)
    {
        if (!File.Exists(expected.Path))
        {
            return !expected.Exists;
        }

        if (!expected.Exists)
        {
            return false;
        }

        var bytes = ReadAllBytesShared(expected.Path);
        return string.Equals(
            expected.ContentHash,
            Convert.ToHexString(SHA256.HashData(bytes)),
            StringComparison.Ordinal);
    }

    public string WriteAtomic(
        string path,
        string content,
        IbasesFileSnapshot? expected = null,
        bool createBackup = true)
    {
        var fullPath = ValidatePath(path);
        try
        {
            var baseline = expected ?? Read(fullPath, allowMissing: true);
            return WriteBytesAtomic(fullPath, Encode(content, baseline.Format), baseline, createBackup);
        }
        catch (IbasesFileChangedException)
        {
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException($"Нет доступа для сохранения файла списка баз: {fullPath}.", ex);
        }
        catch (EncoderFallbackException ex)
        {
            throw new IOException($"Файл списка баз нельзя сохранить в исходной кодировке: {fullPath}.", ex);
        }
        catch (IOException ex) when (!ex.Message.StartsWith("Не удалось безопасно", StringComparison.Ordinal))
        {
            throw new IOException($"Не удалось безопасно сохранить файл списка баз: {fullPath}. {ex.Message}", ex);
        }
    }

    public string RestoreAtomic(string targetPath, string sourcePath, bool createSafetyBackup = true)
    {
        var fullTargetPath = ValidatePath(targetPath);
        var fullSourcePath = ValidatePath(sourcePath);
        try
        {
            if (!File.Exists(fullSourcePath))
            {
                throw new FileNotFoundException("Резервная копия не найдена.", fullSourcePath);
            }

            var baseline = Read(fullTargetPath, allowMissing: true);
            var sourceBytes = ReadAllBytesShared(fullSourcePath);
            return WriteBytesAtomic(fullTargetPath, sourceBytes, baseline, createSafetyBackup);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException($"Нет доступа для восстановления файла списка баз: {fullTargetPath}.", ex);
        }
        catch (IOException ex) when (ex is not FileNotFoundException &&
                                     !ex.Message.StartsWith("Не удалось безопасно", StringComparison.Ordinal))
        {
            throw new IOException($"Не удалось безопасно восстановить файл списка баз: {fullTargetPath}. {ex.Message}", ex);
        }
    }

    private string WriteBytesAtomic(
        string fullPath,
        byte[] bytes,
        IbasesFileSnapshot baseline,
        bool createBackup)
    {
        if (!string.Equals(fullPath, baseline.Path, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Снимок относится к другому файлу.", nameof(baseline));
        }

        if (!IsCurrent(baseline))
        {
            throw new IbasesFileChangedException(fullPath);
        }

        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("Не удалось определить каталог файла списка баз.");
        Directory.CreateDirectory(directory);

        var tempPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(
                       tempPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 64 * 1024,
                       FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            // Повторная проверка закрывает окно между подготовкой временного файла и заменой.
            if (!IsCurrent(baseline))
            {
                throw new IbasesFileChangedException(fullPath);
            }

            var backupPath = string.Empty;
            if (baseline.Exists && createBackup)
            {
                backupPath = CreateAvailableBackupPath(fullPath);
                File.Copy(fullPath, backupPath, overwrite: false);
            }

            File.Move(tempPath, fullPath, overwrite: true);
            return backupPath;
        }
        catch (IbasesFileChangedException)
        {
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException($"Нет доступа для сохранения файла списка баз: {fullPath}.", ex);
        }
        catch (IOException ex)
        {
            throw new IOException($"Не удалось безопасно сохранить файл списка баз: {fullPath}. {ex.Message}", ex);
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    public string NormalizeNewLines(string content, IbasesTextFormat format)
    {
        return content
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal)
            .Replace("\n", format.NewLine, StringComparison.Ordinal);
    }

    private static byte[] ReadAllBytesShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > int.MaxValue)
        {
            throw new IOException("Файл списка баз имеет недопустимо большой размер.");
        }

        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static (Encoding Encoding, int PreambleLength, IbasesTextEncoding Kind, bool HasBom) DetectEncoding(byte[] bytes)
    {
        if (bytes.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()))
        {
            return (new UTF8Encoding(false, true), 3, IbasesTextEncoding.Utf8, true);
        }

        if (bytes.AsSpan().StartsWith(Encoding.Unicode.GetPreamble()))
        {
            return (new UnicodeEncoding(false, false, true), 2, IbasesTextEncoding.Utf16LittleEndian, true);
        }

        if (bytes.AsSpan().StartsWith(Encoding.BigEndianUnicode.GetPreamble()))
        {
            return (new UnicodeEncoding(true, false, true), 2, IbasesTextEncoding.Utf16BigEndian, true);
        }

        try
        {
            var utf8 = new UTF8Encoding(false, true);
            _ = utf8.GetString(bytes);
            return (utf8, 0, IbasesTextEncoding.Utf8, false);
        }
        catch (DecoderFallbackException)
        {
            return (GetWindows1251Encoding(), 0, IbasesTextEncoding.Windows1251, false);
        }
    }

    private static byte[] Encode(string content, IbasesTextFormat format)
    {
        Encoding encoding = format.Encoding switch
        {
            IbasesTextEncoding.Windows1251 => GetWindows1251Encoding(),
            IbasesTextEncoding.Utf16LittleEndian => new UnicodeEncoding(false, false, true),
            IbasesTextEncoding.Utf16BigEndian => new UnicodeEncoding(true, false, true),
            _ => new UTF8Encoding(false, true)
        };

        var body = encoding.GetBytes(content);
        if (!format.HasByteOrderMark)
        {
            return body;
        }

        var preamble = format.Encoding switch
        {
            IbasesTextEncoding.Utf16LittleEndian => Encoding.Unicode.GetPreamble(),
            IbasesTextEncoding.Utf16BigEndian => Encoding.BigEndianUnicode.GetPreamble(),
            _ => Encoding.UTF8.GetPreamble()
        };
        var result = new byte[preamble.Length + body.Length];
        preamble.CopyTo(result, 0);
        body.CopyTo(result, preamble.Length);
        return result;
    }

    private static string DetectNewLine(string content)
    {
        for (var index = 0; index < content.Length; index++)
        {
            if (content[index] == '\r')
            {
                return index + 1 < content.Length && content[index + 1] == '\n' ? "\r\n" : "\r";
            }

            if (content[index] == '\n')
            {
                return "\n";
            }
        }

        return Environment.NewLine;
    }

    private static Encoding GetWindows1251Encoding()
    {
        return Encoding.GetEncoding(1251, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    private static string CreateAvailableBackupPath(string targetPath)
    {
        var basePath = $"{targetPath}.{DateTime.Now:yyyyMMdd_HHmmss}";
        var candidate = $"{basePath}.bak";
        for (var suffix = 2; File.Exists(candidate); suffix++)
        {
            candidate = $"{basePath}_{suffix}.bak";
        }

        return candidate;
    }

    private static string ValidatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Не указан путь к файлу списка баз.", nameof(path));
        }

        return Path.GetFullPath(path);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Временный файл не должен скрывать исходную ошибку сохранения.
        }
    }
}
