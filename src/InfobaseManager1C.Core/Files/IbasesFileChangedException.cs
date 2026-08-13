namespace InfobaseManager1C.Core.Files;

public sealed class IbasesFileChangedException : IOException
{
    public IbasesFileChangedException(string path)
        : base($"Файл списка баз был изменен другим процессом: {path}. Обновите данные и повторите операцию.")
    {
        FilePath = path;
    }

    public string FilePath { get; }
}
