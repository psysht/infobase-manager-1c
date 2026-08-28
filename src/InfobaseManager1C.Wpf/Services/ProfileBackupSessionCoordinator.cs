using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using InfobaseManager1C.Core.Maintenance;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed record ProfileBackupSessionRestore(
    string BackupFileName,
    string SafetyBackupPath);

public sealed record ProfileBackupSessionResult(
    ProfileIbasesReadResult Snapshot,
    IReadOnlyList<ProfileBackupSessionRestore> Restores);

internal sealed record ProfileBackupSessionRequest(
    int Version,
    string ProfilePath);

internal sealed record ProfileBackupSessionResponse(
    int Version,
    ProfileIbasesReadResult? Snapshot,
    IReadOnlyList<ProfileBackupSessionRestore> Restores,
    string? Error = null);

public sealed class ProfileBackupSessionCoordinator
{
    internal const string ElevatedArgument = "--manage-profile-backups-request";
    private const int ProtocolVersion = 1;
    private const int MaximumProtocolBytes = 16 * 1024 * 1024;
    private const string FilePrefix = "InfobaseManager1C.ProfileBackupSession.";
    private const string RequestSuffix = ".request.json";
    private const string ResultSuffix = ".result.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public async Task<ProfileBackupSessionResult> RunElevatedAsync(
        string profilePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profilePath);
        var requestPath = ElevatedProtocolPathService.CreateRequestPath(FilePrefix, RequestSuffix);
        var resultPath = BuildResultPath(requestPath);
        try
        {
            WriteNewJson(requestPath, new ProfileBackupSessionRequest(
                ProtocolVersion,
                Path.GetFullPath(profilePath)));

            using var process = Process.Start(CreateElevatedProcess(requestPath))
                                ?? throw new InvalidOperationException("Не удалось открыть резервные копии с правами администратора.");
            using var cancellationRegistration = cancellationToken.Register(() =>
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // Процесс мог завершиться одновременно с отменой.
                }
            });
            await process.WaitForExitAsync(cancellationToken);
            if (!File.Exists(resultPath))
            {
                throw new InvalidOperationException("Окно резервных копий не вернуло результат.");
            }

            var response = ReadResponse(resultPath);
            if (response.Version != ProtocolVersion || response.Snapshot is null || response.Error is not null)
            {
                throw new InvalidOperationException(response.Error ??
                    "Работа с резервными копиями завершилась с ошибкой.");
            }

            return new ProfileBackupSessionResult(response.Snapshot, response.Restores);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException("Запрос повышения прав отменён.", ex, cancellationToken);
        }
        finally
        {
            TryDelete(requestPath);
            TryDelete(resultPath);
            ElevatedProtocolPathService.TryRemoveDirectory();
        }
    }

    internal static bool TryRunElevatedCommand(IReadOnlyList<string> args, out int exitCode)
    {
        exitCode = 0;
        if (args.Count != 2 || !string.Equals(args[0], ElevatedArgument, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var requestPath = ElevatedProtocolPathService.Validate(args[1], FilePrefix, RequestSuffix);
        var resultPath = BuildResultPath(requestPath);
        ProfileBackupSessionResponse response;
        try
        {
            System.Windows.Application.Current.ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
            var request = ReadRequest(requestPath);
            var profileService = new ProfileService();
            var usersRoot = profileService.GetUsersRootPath();
            var readService = new ProfileIbasesReadService(usersRoot);
            var backupService = new ProfileIbasesBackupService(usersRoot);
            var snapshot = readService.Read(request.ProfilePath);
            var expectedHash = snapshot.Exists ? snapshot.ContentHash : string.Empty;
            var restores = new List<ProfileBackupSessionRestore>();
            ProfileIbasesBackupRestoreResult? latestRestore = null;

            var window = new BackupManagerWindow(
                snapshot.FilePath,
                $"Резервные копии списка баз профиля Windows '{Path.GetFileName(snapshot.ProfilePath)}'. Окно запущено с правами администратора.",
                _ => Task.FromResult<IReadOnlyList<BackupFileItem>>(
                    MapBackups(backupService.GetBackups(request.ProfilePath), snapshot.FilePath)),
                restoreBackup: (backup, _) =>
                {
                    latestRestore = backupService.Restore(
                        request.ProfilePath,
                        backup.FileName,
                        expectedHash);
                    expectedHash = latestRestore.ContentHash;
                    return Task.FromResult(latestRestore.SafetyBackupPath);
                },
                backupRestored: (backup, _) =>
                {
                    if (latestRestore is not null)
                    {
                        restores.Add(new ProfileBackupSessionRestore(
                            backup.FileName,
                            latestRestore.SafetyBackupPath));
                    }
                },
                allowDelete: false,
                allowOpenFolder: false)
            {
                WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen
            };
            window.ShowDialog();

            snapshot = readService.Read(request.ProfilePath);
            response = new ProfileBackupSessionResponse(
                ProtocolVersion,
                snapshot,
                restores);
        }
        catch (Exception ex)
        {
            response = new ProfileBackupSessionResponse(
                ProtocolVersion,
                null,
                [],
                ex.Message);
            exitCode = 1;
        }

        WriteNewJson(resultPath, response);
        return true;
    }

    private static List<BackupFileItem> MapBackups(
        IReadOnlyList<ProfileIbasesBackupItemData> backups,
        string targetPath)
    {
        var directory = Path.GetDirectoryName(targetPath)!;
        return backups.Select(item => new BackupFileItem
        {
            FullPath = Path.Combine(directory, item.FileName),
            FileName = item.FileName,
            ModifiedAt = item.ModifiedAt,
            SizeBytes = item.SizeBytes
        }).ToList();
    }

    private static ProfileBackupSessionRequest ReadRequest(string path)
    {
        var validated = ElevatedProtocolPathService.Validate(path, FilePrefix, RequestSuffix);
        var file = new FileInfo(validated);
        if (!file.Exists || file.Length is 0 or > MaximumProtocolBytes ||
            (file.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Недопустимый запрос окна резервных копий.");
        }

        var request = JsonSerializer.Deserialize<ProfileBackupSessionRequest>(
                          File.ReadAllText(validated),
                          JsonOptions)
                      ?? throw new InvalidDataException("Запрос окна резервных копий пуст.");
        if (request.Version != ProtocolVersion || string.IsNullOrWhiteSpace(request.ProfilePath))
        {
            throw new InvalidDataException("Запрос окна резервных копий не поддерживается.");
        }

        return request with { ProfilePath = Path.GetFullPath(request.ProfilePath) };
    }

    private static ProfileBackupSessionResponse ReadResponse(string path)
    {
        var validated = ElevatedProtocolPathService.Validate(path, FilePrefix, ResultSuffix);
        var file = new FileInfo(validated);
        if (!file.Exists || file.Length is 0 or > MaximumProtocolBytes ||
            (file.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Недопустимый результат окна резервных копий.");
        }

        return JsonSerializer.Deserialize<ProfileBackupSessionResponse>(
                   File.ReadAllText(validated),
                   JsonOptions)
               ?? throw new InvalidDataException("Результат окна резервных копий пуст.");
    }

    private static ProcessStartInfo CreateElevatedProcess(string requestPath)
    {
        var executable = Path.ChangeExtension(Environment.ProcessPath, ".exe");
        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
        {
            throw new FileNotFoundException("Не найден исполняемый файл программы для повышения прав.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = true,
            Verb = "runas"
        };
        startInfo.ArgumentList.Add(ElevatedArgument);
        startInfo.ArgumentList.Add(requestPath);
        return startInfo;
    }

    private static string BuildResultPath(string requestPath)
    {
        var validated = ElevatedProtocolPathService.Validate(requestPath, FilePrefix, RequestSuffix);
        return validated[..^RequestSuffix.Length] + ResultSuffix;
    }

    private static void WriteNewJson<T>(string path, T value)
    {
        var suffix = typeof(T) == typeof(ProfileBackupSessionRequest) ? RequestSuffix : ResultSuffix;
        var validated = ElevatedProtocolPathService.Validate(path, FilePrefix, suffix);
        using var stream = new FileStream(validated, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(stream, value, JsonOptions);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // Временные файлы не должны скрывать основной результат операции.
        }
    }
}
