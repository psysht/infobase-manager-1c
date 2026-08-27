namespace InfobaseManager1C.Wpf.Services;

public sealed class ElevationRequiredException : Exception
{
    public ElevationRequiredException()
        : base("Нет доступа с текущими правами — требуются права администратора.")
    {
    }
}
