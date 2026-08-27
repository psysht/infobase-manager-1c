using System.IO;
using System.Text;
using InfobaseManager1C.Core.Security;

namespace InfobaseManager1C.Wpf.Services;

public sealed class OperationAuditLogService
{
    private const long MaximumLogSize = 10_485_760;
    private readonly OperationAuditFormatter _formatter = new();
    private readonly string _path;

    public OperationAuditLogService(string path)
    {
        _path = Path.GetFullPath(path);
    }

    public bool TryAppend(OperationAuditEntry entry)
    {
        try
        {
            var directory = Path.GetDirectoryName(_path) ?? AppContext.BaseDirectory;
            Directory.CreateDirectory(directory);
            var content = _formatter.Format(entry);
            RotateIfNeeded(Encoding.UTF8.GetByteCount(content));
            File.AppendAllText(_path, content, new UTF8Encoding(false));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void RotateIfNeeded(int upcomingBytes)
    {
        if (!File.Exists(_path) || new FileInfo(_path).Length + upcomingBytes < MaximumLogSize)
        {
            return;
        }

        var previousPath = Path.Combine(
            Path.GetDirectoryName(_path) ?? AppContext.BaseDirectory,
            $"{Path.GetFileNameWithoutExtension(_path)}.previous{Path.GetExtension(_path)}");
        File.Copy(_path, previousPath, overwrite: true);
        File.WriteAllText(_path, string.Empty, new UTF8Encoding(false));
    }
}
