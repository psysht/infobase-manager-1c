using System.IO;
using System.Text;
using InfobaseManager1C.Core.Security;

namespace InfobaseManager1C.Wpf.Services;

public sealed class OperationAuditLogService
{
    private const long MaximumLogSize = 1_048_576;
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
            RotateIfNeeded();
            File.AppendAllText(_path, _formatter.Format(entry), new UTF8Encoding(false));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void RotateIfNeeded()
    {
        if (!File.Exists(_path) || new FileInfo(_path).Length < MaximumLogSize)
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
