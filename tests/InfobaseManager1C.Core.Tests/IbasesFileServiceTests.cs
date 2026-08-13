using System.Text;
using InfobaseManager1C.Core.Files;
using Xunit;

namespace InfobaseManager1C.Core.Tests;

public sealed class IbasesFileServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"InfobaseManager1C.Tests.{Guid.NewGuid():N}");
    private readonly IbasesFileService _service = new();

    public IbasesFileServiceTests()
    {
        Directory.CreateDirectory(_directory);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    [Fact]
    public void WriteAtomic_PreservesUtf8BomLfAndUnknownParameters()
    {
        var path = GetPath();
        const string original = "[База]\nConnect=Srvr=\"server\";Ref=\"ref\";\nUnknownParameter=Сохранить\n";
        File.WriteAllBytes(path, Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(original)).ToArray());
        var snapshot = _service.Read(path);

        var updated = original.Replace("server", "new-server", StringComparison.Ordinal);
        _service.WriteAtomic(path, updated, snapshot);

        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
        var result = _service.Read(path);
        Assert.Equal("\n", result.Format.NewLine);
        Assert.Contains("UnknownParameter=Сохранить", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("\r\n", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteAtomic_PreservesWindows1251AndCrLf()
    {
        var path = GetPath();
        var encoding = Encoding.GetEncoding(1251);
        const string original = "[Тест]\r\nConnect=File=\"C:\\Базы\\Тест\";\r\nДопПараметр=Да\r\n";
        File.WriteAllBytes(path, encoding.GetBytes(original));
        var snapshot = _service.Read(path);

        _service.WriteAtomic(path, original.Replace("Тест\";", "Рабочая\";", StringComparison.Ordinal), snapshot);

        var result = _service.Read(path);
        Assert.Equal(IbasesTextEncoding.Windows1251, result.Format.Encoding);
        Assert.False(result.Format.HasByteOrderMark);
        Assert.Equal("\r\n", result.Format.NewLine);
        Assert.Contains("ДопПараметр=Да", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteAtomic_RejectsConcurrentChangeAndLeavesItUntouched()
    {
        var path = GetPath();
        File.WriteAllText(path, "before", new UTF8Encoding(false));
        var snapshot = _service.Read(path);
        File.WriteAllText(path, "external change", new UTF8Encoding(false));

        Assert.Throws<IbasesFileChangedException>(() =>
            _service.WriteAtomic(path, "our change", snapshot));

        Assert.Equal("external change", File.ReadAllText(path));
        Assert.Empty(Directory.EnumerateFiles(_directory, "*.tmp"));
    }

    [Fact]
    public void WriteAtomic_CreatesBackupBeforeReplacingExistingFile()
    {
        var path = GetPath();
        File.WriteAllText(path, "old", new UTF8Encoding(false));
        var snapshot = _service.Read(path);

        var backupPath = _service.WriteAtomic(path, "new", snapshot, createBackup: true);

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal("old", File.ReadAllText(backupPath));
    }

    [Fact]
    public void WriteAtomic_CreatesMissingFileOnlyWhenItIsStillMissing()
    {
        var path = GetPath();
        var snapshot = _service.Read(path, allowMissing: true);

        _service.WriteAtomic(path, "created", snapshot, createBackup: true);

        Assert.Equal("created", File.ReadAllText(path));
        Assert.Empty(Directory.EnumerateFiles(_directory, "*.bak"));
    }

    [Fact]
    public void RestoreAtomic_ReplacesWithExactBackupBytesAndKeepsSafetyBackup()
    {
        var path = GetPath();
        var backup = Path.Combine(_directory, "ibases.v8i.source.bak");
        var oldBytes = Encoding.UTF8.GetBytes("current");
        var restoredBytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("[База]\r\nПараметр=Да\r\n")).ToArray();
        File.WriteAllBytes(path, oldBytes);
        File.WriteAllBytes(backup, restoredBytes);

        var safetyBackup = _service.RestoreAtomic(path, backup);

        Assert.Equal(restoredBytes, File.ReadAllBytes(path));
        Assert.Equal(oldBytes, File.ReadAllBytes(safetyBackup));
    }

    [Fact]
    public void WriteAtomic_WhenFileIsLocked_ReturnsClearErrorAndKeepsOriginal()
    {
        var path = GetPath();
        File.WriteAllText(path, "original", new UTF8Encoding(false));
        var snapshot = _service.Read(path);

        using var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var exception = Assert.Throws<IOException>(() => _service.WriteAtomic(path, "updated", snapshot));

        Assert.Contains("Не удалось безопасно сохранить", exception.Message, StringComparison.Ordinal);
        lockStream.Position = 0;
        using var reader = new StreamReader(lockStream, Encoding.UTF8, leaveOpen: true);
        Assert.Equal("original", reader.ReadToEnd());
    }

    [Fact]
    public void RestoreAtomic_AfterSimulatedWriteFailure_RestoresBackupAndPreservesFailedState()
    {
        var path = GetPath();
        var recoveryBackup = Path.Combine(_directory, "ibases.v8i.recovery.bak");
        var currentBytes = Encoding.UTF8.GetBytes("current before failed write");
        var recoveryBytes = Encoding.Unicode.GetPreamble()
            .Concat(Encoding.Unicode.GetBytes("[Восстановленная]\r\nПараметр=Да\r\n"))
            .ToArray();
        File.WriteAllBytes(path, currentBytes);
        File.WriteAllBytes(recoveryBackup, recoveryBytes);
        var snapshot = _service.Read(path);

        using (var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Throws<IOException>(() =>
                _service.WriteAtomic(path, "incomplete replacement", snapshot));
        }

        Assert.Equal(currentBytes, File.ReadAllBytes(path));

        var safetyBackup = _service.RestoreAtomic(path, recoveryBackup);

        Assert.Equal(recoveryBytes, File.ReadAllBytes(path));
        Assert.Equal(currentBytes, File.ReadAllBytes(safetyBackup));
        Assert.Empty(Directory.EnumerateFiles(_directory, "*.tmp"));
    }

    [Fact]
    public void WriteAtomic_WhenTextDoesNotFitOriginalEncoding_KeepsOriginal()
    {
        var path = GetPath();
        var encoding = Encoding.GetEncoding(1251);
        const string original = "[База]\r\nПараметр=Да\r\n";
        File.WriteAllBytes(path, encoding.GetBytes(original));
        var snapshot = _service.Read(path);

        var exception = Assert.Throws<IOException>(() =>
            _service.WriteAtomic(path, original + "Emoji=😀\r\n", snapshot));

        Assert.Contains("исходной кодировке", exception.Message, StringComparison.Ordinal);
        Assert.Equal(original, encoding.GetString(File.ReadAllBytes(path)));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private string GetPath() => Path.Combine(_directory, "ibases.v8i");
}
