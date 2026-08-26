using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Core.Maintenance;

namespace InfobaseManager1C.Wpf.Services;

public sealed class ProfileIbasesMutationCoordinator
{
    internal const string ElevatedArgument = "--mutate-profile-ibases-request";
    private const int ProtocolVersion = 3;
    private const int MaximumRequestBytes = 16 * 1024 * 1024;
    private const string FilePrefix = "InfobaseManager1C.ProfileMutation.";
    private const string RequestSuffix = ".request.json";
    private const string ResultSuffix = ".result.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private readonly ProfileService _profileService;
    private readonly ProfileIbasesMutationService _mutationService;
    private readonly ProfileIbasesReadService _readService;
    private readonly ProfileIbasesBackupService _backupService;

    public ProfileIbasesMutationCoordinator(ProfileService profileService)
    {
        _profileService = profileService;
        _mutationService = new ProfileIbasesMutationService(profileService.GetUsersRootPath());
        _readService = new ProfileIbasesReadService(profileService.GetUsersRootPath());
        _backupService = new ProfileIbasesBackupService(profileService.GetUsersRootPath());
    }

    public async Task<IReadOnlyList<ProfileIbasesMutationOperationResult>> ApplyAsync(
        IReadOnlyList<ProfileIbasesMutationRequest> operations,
        bool requiresElevation = false,
        CancellationToken cancellationToken = default)
    {
        ValidateOperations(operations);
        return requiresElevation && !ProcessElevationService.IsElevated()
            ? await ApplyElevatedAsync(operations, cancellationToken)
            : operations.Select(operation => ApplyOne(_mutationService, operation)).ToList();
    }

    public async Task<IReadOnlyList<ProfileIbasesReadOperationResult>> ReadAsync(
        IReadOnlyList<string> profilePaths,
        CancellationToken cancellationToken = default)
    {
        ValidateProfilePaths(profilePaths);
        var directResults = profilePaths.Select(path => ReadOne(_readService, path)).ToList();
        if (ProcessElevationService.IsElevated())
        {
            return directResults;
        }

        var deniedPaths = directResults
            .Where(result => result.Error == ProfileIbasesMutationError.AccessDenied)
            .Select(result => result.ProfilePath)
            .ToList();
        if (deniedPaths.Count == 0)
        {
            return directResults;
        }
        var response = await RunElevatedAsync(
            ProfileIbasesProtocolAction.Read,
            [],
            deniedPaths,
            cancellationToken);
        var elevatedByPath = response.ReadResults.ToDictionary(
            result => result.ProfilePath,
            StringComparer.OrdinalIgnoreCase);
        return directResults.Select(result =>
            elevatedByPath.GetValueOrDefault(result.ProfilePath, result)).ToList();
    }

    public Task<IReadOnlyList<ProfileIbasesReadOperationResult>> ReadWithCurrentPermissionsAsync(
        IReadOnlyList<string> profilePaths,
        CancellationToken cancellationToken = default)
    {
        ValidateProfilePaths(profilePaths);
        return Task.Run<IReadOnlyList<ProfileIbasesReadOperationResult>>(
            () => profilePaths.Select(path => ReadOne(_readService, path)).ToList(),
            cancellationToken);
    }

    public Task<ProfileIbasesBackupListOperationResult> GetBackupsWithCurrentPermissionsAsync(
        string profilePath,
        CancellationToken cancellationToken = default)
    {
        ValidateProfilePaths([profilePath]);
        return Task.Run(() => ListBackupsOne(_backupService, profilePath), cancellationToken);
    }

    public async Task<ProfileIbasesBackupListOperationResult> GetBackupsElevatedAsync(
        string profilePath,
        CancellationToken cancellationToken = default)
    {
        ValidateProfilePaths([profilePath]);
        if (ProcessElevationService.IsElevated())
        {
            return ListBackupsOne(_backupService, profilePath);
        }

        var response = await RunElevatedAsync(
            ProfileIbasesProtocolAction.ListBackups,
            [],
            [profilePath],
            cancellationToken);
        return response.BackupListResult
               ?? throw new InvalidDataException("Повышенная операция не вернула список резервных копий.");
    }

    public async Task<ProfileIbasesBackupRestoreOperationResult> RestoreBackupAsync(
        string profilePath,
        string backupFileName,
        string? expectedContentHash,
        CancellationToken cancellationToken = default)
    {
        ValidateProfilePaths([profilePath]);
        ValidateBackupFileName(backupFileName);
        var directResult = RestoreBackupOne(
            _backupService,
            profilePath,
            backupFileName,
            expectedContentHash);
        if (ProcessElevationService.IsElevated() || directResult.Error != ProfileIbasesMutationError.AccessDenied)
        {
            return directResult;
        }

        var response = await RunElevatedAsync(
            ProfileIbasesProtocolAction.RestoreBackup,
            [],
            [profilePath],
            cancellationToken,
            backupFileName,
            expectedContentHash);
        return response.BackupRestoreResult
               ?? throw new InvalidDataException("Повышенная операция не вернула результат восстановления.");
    }

    internal static bool TryRunElevatedCommand(IReadOnlyList<string> args, out int exitCode)
    {
        exitCode = 0;
        if (args.Count != 2 || !string.Equals(args[0], ElevatedArgument, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var requestPath = ValidateProtocolPath(args[1], RequestSuffix);
        var resultPath = BuildResultPath(requestPath);
        ProfileIbasesMutationProtocolResponse response;
        try
        {
            var request = ReadRequest(requestPath);
            var profileService = new ProfileService();
            if (request.Action == ProfileIbasesProtocolAction.Mutate)
            {
                var service = new ProfileIbasesMutationService(profileService.GetUsersRootPath());
                var results = request.Operations.Select(operation => ApplyOne(service, operation)).ToList();
                response = new ProfileIbasesMutationProtocolResponse(ProtocolVersion, results, []);
            }
            else if (request.Action == ProfileIbasesProtocolAction.Read)
            {
                var service = new ProfileIbasesReadService(profileService.GetUsersRootPath());
                var results = request.ProfilePaths.Select(path => ReadOne(service, path)).ToList();
                response = new ProfileIbasesMutationProtocolResponse(ProtocolVersion, [], results);
            }
            else
            {
                var service = new ProfileIbasesBackupService(profileService.GetUsersRootPath());
                var profilePath = request.ProfilePaths.Single();
                response = request.Action == ProfileIbasesProtocolAction.ListBackups
                    ? new ProfileIbasesMutationProtocolResponse(
                        ProtocolVersion,
                        [],
                        [],
                        ListBackupsOne(service, profilePath))
                    : new ProfileIbasesMutationProtocolResponse(
                        ProtocolVersion,
                        [],
                        [],
                        BackupRestoreResult: RestoreBackupOne(
                            service,
                            profilePath,
                            request.BackupFileName!,
                            request.ExpectedContentHash));
            }
        }
        catch
        {
            response = new ProfileIbasesMutationProtocolResponse(
                ProtocolVersion,
                [],
                [],
                FatalError: "ElevatedOperationFailed");
            exitCode = 1;
        }

        WriteNewJson(resultPath, response);
        return true;
    }

    private async Task<IReadOnlyList<ProfileIbasesMutationOperationResult>> ApplyElevatedAsync(
        IReadOnlyList<ProfileIbasesMutationRequest> operations,
        CancellationToken cancellationToken)
    {
        var response = await RunElevatedAsync(
            ProfileIbasesProtocolAction.Mutate,
            operations,
            [],
            cancellationToken);
        return response.Results;
    }

    private async Task<ProfileIbasesMutationProtocolResponse> RunElevatedAsync(
        ProfileIbasesProtocolAction action,
        IReadOnlyList<ProfileIbasesMutationRequest> operations,
        IReadOnlyList<string> profilePaths,
        CancellationToken cancellationToken,
        string? backupFileName = null,
        string? expectedContentHash = null)
    {
        var requestPath = ElevatedProtocolPathService.CreateRequestPath(FilePrefix, RequestSuffix);
        var resultPath = BuildResultPath(requestPath);
        try
        {
            WriteNewJson(requestPath, new ProfileIbasesMutationProtocolRequest(
                ProtocolVersion,
                action,
                operations.Select(operation => operation with
                {
                    ProfilePath = Path.GetFullPath(operation.ProfilePath)
                }).ToList(),
                profilePaths.Select(Path.GetFullPath).ToList(),
                backupFileName,
                expectedContentHash));

            using var process = Process.Start(CreateElevatedProcess(requestPath))
                                ?? throw new InvalidOperationException("Не удалось запустить изменение списков с повышенными правами.");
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
                throw new InvalidOperationException("Повышенная операция не вернула результат.");
            }

            var response = JsonSerializer.Deserialize<ProfileIbasesMutationProtocolResponse>(
                               File.ReadAllText(resultPath),
                               JsonOptions)
                           ?? throw new InvalidDataException("Получен пустой результат изменения списков.");
            if (response.Version != ProtocolVersion || response.FatalError is not null)
            {
                throw new InvalidOperationException("Повышенная операция со списками завершилась с ошибкой.");
            }

            return response;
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

    private static ProfileIbasesMutationOperationResult ApplyOne(
        ProfileIbasesMutationService service,
        ProfileIbasesMutationRequest operation)
    {
        try
        {
            return new ProfileIbasesMutationOperationResult(
                Path.GetFullPath(operation.ProfilePath),
                service.Apply(operation),
                ProfileIbasesMutationError.None);
        }
        catch (IbasesFileChangedException)
        {
            return Failure(operation, ProfileIbasesMutationError.FileChanged);
        }
        catch (UnauthorizedAccessException)
        {
            return Failure(operation, ProfileIbasesMutationError.AccessDenied);
        }
        catch (IOException ex) when (ex.InnerException is UnauthorizedAccessException)
        {
            return Failure(operation, ProfileIbasesMutationError.AccessDenied);
        }
        catch (ArgumentException)
        {
            return Failure(operation, ProfileIbasesMutationError.InvalidRequest);
        }
        catch (InvalidOperationException)
        {
            return Failure(operation, ProfileIbasesMutationError.InvalidRequest);
        }
        catch
        {
            return Failure(operation, ProfileIbasesMutationError.Failed);
        }
    }

    private static ProfileIbasesMutationProtocolRequest ReadRequest(string requestPath)
    {
        var file = new FileInfo(requestPath);
        if (!file.Exists || file.Length is 0 or > MaximumRequestBytes ||
            (file.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Недопустимый запрос изменения списков.");
        }

        var request = JsonSerializer.Deserialize<ProfileIbasesMutationProtocolRequest>(
                          File.ReadAllText(requestPath),
                          JsonOptions)
                      ?? throw new InvalidDataException("Запрос изменения списков пуст.");
        if (request.Version != ProtocolVersion ||
            request.Action is not (ProfileIbasesProtocolAction.Read or
                ProfileIbasesProtocolAction.Mutate or
                ProfileIbasesProtocolAction.ListBackups or
                ProfileIbasesProtocolAction.RestoreBackup))
        {
            throw new InvalidDataException("Версия запроса изменения списков не поддерживается.");
        }

        if (request.Action == ProfileIbasesProtocolAction.Mutate)
        {
            ValidateOperations(request.Operations);
            if (request.ProfilePaths.Count != 0 || request.BackupFileName is not null ||
                request.ExpectedContentHash is not null)
            {
                throw new InvalidDataException("Запрос изменения не должен содержать отдельные пути чтения.");
            }
        }
        else if (request.Action == ProfileIbasesProtocolAction.Read)
        {
            ValidateProfilePaths(request.ProfilePaths);
            if (request.Operations.Count != 0 || request.BackupFileName is not null ||
                request.ExpectedContentHash is not null)
            {
                throw new InvalidDataException("Запрос чтения не должен содержать изменения.");
            }
        }
        else
        {
            ValidateProfilePaths(request.ProfilePaths);
            if (request.ProfilePaths.Count != 1 || request.Operations.Count != 0)
            {
                throw new InvalidDataException("Запрос резервных копий должен содержать ровно один профиль.");
            }

            if (request.Action == ProfileIbasesProtocolAction.ListBackups)
            {
                if (request.BackupFileName is not null || request.ExpectedContentHash is not null)
                {
                    throw new InvalidDataException("Запрос списка резервных копий содержит лишние данные.");
                }
            }
            else
            {
                ValidateBackupFileName(request.BackupFileName);
            }
        }
        return request;
    }

    private static void ValidateOperations(IReadOnlyList<ProfileIbasesMutationRequest> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        if (operations.Count is 0 or > 10_000 || operations.Any(operation =>
                operation.Kind is < ProfileIbasesMutationKind.CreateEmpty or > ProfileIbasesMutationKind.Delete ||
                operation.Sections.Count > 100_000 ||
                operation.OriginalSections?.Count > 100_000))
        {
            throw new InvalidDataException("Состав запроса изменения списков недопустим.");
        }
    }

    private static void ValidateProfilePaths(IReadOnlyList<string> profilePaths)
    {
        ArgumentNullException.ThrowIfNull(profilePaths);
        if (profilePaths.Count is 0 or > 10_000 || profilePaths.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidDataException("Состав запроса чтения списков недопустим.");
        }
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

    private static string ValidateProtocolPath(string path, string suffix)
    {
        return ElevatedProtocolPathService.Validate(path, FilePrefix, suffix);
    }

    private static string BuildResultPath(string requestPath)
    {
        var validated = ValidateProtocolPath(requestPath, RequestSuffix);
        return validated[..^RequestSuffix.Length] + ResultSuffix;
    }

    private static void WriteNewJson<T>(string path, T value)
    {
        var suffix = typeof(T) == typeof(ProfileIbasesMutationProtocolRequest) ? RequestSuffix : ResultSuffix;
        var validated = ValidateProtocolPath(path, suffix);
        using var stream = new FileStream(validated, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(stream, value, JsonOptions);
    }

    private static ProfileIbasesMutationOperationResult Failure(
        ProfileIbasesMutationRequest operation,
        ProfileIbasesMutationError error) =>
        new(Path.GetFullPath(operation.ProfilePath), null, error);

    private static ProfileIbasesReadOperationResult ReadOne(ProfileIbasesReadService service, string profilePath)
    {
        try
        {
            return new ProfileIbasesReadOperationResult(
                Path.GetFullPath(profilePath),
                service.Read(profilePath),
                ProfileIbasesMutationError.None);
        }
        catch (UnauthorizedAccessException)
        {
            return ReadFailure(profilePath, ProfileIbasesMutationError.AccessDenied);
        }
        catch (IOException ex) when (ex.InnerException is UnauthorizedAccessException)
        {
            return ReadFailure(profilePath, ProfileIbasesMutationError.AccessDenied);
        }
        catch (ArgumentException)
        {
            return ReadFailure(profilePath, ProfileIbasesMutationError.InvalidRequest);
        }
        catch (InvalidOperationException)
        {
            return ReadFailure(profilePath, ProfileIbasesMutationError.InvalidRequest);
        }
        catch
        {
            return ReadFailure(profilePath, ProfileIbasesMutationError.Failed);
        }
    }

    private static ProfileIbasesReadOperationResult ReadFailure(
        string profilePath,
        ProfileIbasesMutationError error) =>
        new(Path.GetFullPath(profilePath), null, error);

    private static ProfileIbasesBackupListOperationResult ListBackupsOne(
        ProfileIbasesBackupService service,
        string profilePath)
    {
        try
        {
            return new ProfileIbasesBackupListOperationResult(
                Path.GetFullPath(profilePath),
                service.GetBackups(profilePath),
                ProfileIbasesMutationError.None);
        }
        catch (UnauthorizedAccessException)
        {
            return BackupListFailure(profilePath, ProfileIbasesMutationError.AccessDenied);
        }
        catch (IOException ex) when (ex.InnerException is UnauthorizedAccessException)
        {
            return BackupListFailure(profilePath, ProfileIbasesMutationError.AccessDenied);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BackupListFailure(profilePath, ProfileIbasesMutationError.InvalidRequest);
        }
        catch
        {
            return BackupListFailure(profilePath, ProfileIbasesMutationError.Failed);
        }
    }

    private static ProfileIbasesBackupRestoreOperationResult RestoreBackupOne(
        ProfileIbasesBackupService service,
        string profilePath,
        string backupFileName,
        string? expectedContentHash)
    {
        try
        {
            return new ProfileIbasesBackupRestoreOperationResult(
                Path.GetFullPath(profilePath),
                service.Restore(profilePath, backupFileName, expectedContentHash),
                ProfileIbasesMutationError.None);
        }
        catch (IbasesFileChangedException)
        {
            return BackupRestoreFailure(profilePath, ProfileIbasesMutationError.FileChanged);
        }
        catch (UnauthorizedAccessException)
        {
            return BackupRestoreFailure(profilePath, ProfileIbasesMutationError.AccessDenied);
        }
        catch (IOException ex) when (ex.InnerException is UnauthorizedAccessException)
        {
            return BackupRestoreFailure(profilePath, ProfileIbasesMutationError.AccessDenied);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BackupRestoreFailure(profilePath, ProfileIbasesMutationError.InvalidRequest);
        }
        catch
        {
            return BackupRestoreFailure(profilePath, ProfileIbasesMutationError.Failed);
        }
    }

    private static ProfileIbasesBackupListOperationResult BackupListFailure(
        string profilePath,
        ProfileIbasesMutationError error) =>
        new(Path.GetFullPath(profilePath), null, error);

    private static ProfileIbasesBackupRestoreOperationResult BackupRestoreFailure(
        string profilePath,
        ProfileIbasesMutationError error) =>
        new(Path.GetFullPath(profilePath), null, error);

    private static void ValidateBackupFileName(string? backupFileName)
    {
        if (string.IsNullOrWhiteSpace(backupFileName) ||
            backupFileName.Length > 255 ||
            !string.Equals(Path.GetFileName(backupFileName), backupFileName, StringComparison.Ordinal) ||
            !backupFileName.StartsWith("ibases.v8i.", StringComparison.OrdinalIgnoreCase) ||
            !backupFileName.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Недопустимое имя резервной копии.");
        }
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
