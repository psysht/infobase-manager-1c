using System.Diagnostics;

namespace InfobaseManager1C.Wpf.Services;

public static class OneCClientProcessGuard
{
    private static readonly HashSet<string> ClientProcessNames = new(
        ["1cv8", "1cv8c", "1cv8s", "1cv8t"],
        StringComparer.OrdinalIgnoreCase);

    public static void EnsureClientsAreClosed()
    {
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (ClientProcessNames.Contains(process.ProcessName))
                {
                    running.Add(process.ProcessName);
                }
            }
            catch (InvalidOperationException)
            {
                // Процесс завершился во время перечисления.
            }
            finally
            {
                process.Dispose();
            }
        }

        if (running.Count > 0)
        {
            throw new InvalidOperationException(
                $"Закройте клиентские процессы 1С перед очисткой кэша: {string.Join(", ", running.Order(StringComparer.OrdinalIgnoreCase))}.");
        }
    }
}
