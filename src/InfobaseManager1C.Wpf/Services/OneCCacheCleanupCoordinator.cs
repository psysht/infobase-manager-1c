using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using InfobaseManager1C.Core.Maintenance;

namespace InfobaseManager1C.Wpf.Services;

public sealed class OneCCacheCleanupCoordinator
{
    internal const string ElevatedArgument = "--clear-1c-cache-request";
    private const int ProtocolVersion = 4;
    private const int MaximumRequestBytes = 65_536;
    private const string FilePrefix = "InfobaseManager1C.CacheCleanup.";
    private const string RequestSuffix = ".request.json";
    private const string ResultSuffix = ".result.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly ProfileService _profileService;
    private readonly OneCCacheCleanupService _cleanupService;

    public OneCCacheCleanupCoordinator(ProfileService profileService)
    {
        _profileService = profileService;
        _cleanupService = new OneCCacheCleanupService(profileService.GetUsersRootPath());
    }

    public OneCCachePreview Preview(
        string profilePath,
        OneCCacheScope scope,
        CancellationToken cancellationToken = default) =>
        _cleanupService.Preview(profilePath, scope, cancellationToken);

    public async Task<IReadOnlyList<OneCCacheProfileResult>> ClearAsync(
        IReadOnlyList<OneCCacheSelection> selections,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selections);
        if (selections.Count == 0)
        {
            return [];
        }

        OneCClientProcessGuard.EnsureClientsAreClosed();
        var requiresElevation = !ProcessElevationService.IsElevated() && selections.Any(selection =>
            selection.RequiresElevation);

        return requiresElevation
            ? await ClearElevatedAsync(selections, cancellationToken)
            : selections.Select(ClearProfile).ToList();
    }

    public IReadOnlyList<OneCCacheInspectionResult> PreviewSelections(
        IReadOnlyList<OneCCacheSelection> selections)
    {
        ArgumentNullException.ThrowIfNull(selections);
        return selections.Select(selection => InspectProfile(_cleanupService, selection)).ToList();
    }

    public async Task<IReadOnlyList<OneCCacheInspectionResult>> PreviewSelectionsElevatedAsync(
        IReadOnlyList<OneCCacheSelection> selections,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selections);
        if (selections.Count == 0)
        {
            return [];
        }

        if (ProcessElevationService.IsElevated())
        {
            return PreviewSelections(selections);
        }

        var response = await RunElevatedAsync(selections, OneCCacheElevatedOperation.Preview, cancellationToken);
        return response.Inspections;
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
        OneCCacheCleanupResponse response;
        try
        {
            var request = ReadRequest(requestPath);
            var profileService = new ProfileService();
            var cleanupService = new OneCCacheCleanupService(profileService.GetUsersRootPath());
            if (request.Operation == OneCCacheElevatedOperation.Clear)
            {
                OneCClientProcessGuard.EnsureClientsAreClosed();
                var results = request.Selections.Select(selection => ClearProfile(cleanupService, selection)).ToList();
                response = new OneCCacheCleanupResponse(ProtocolVersion, results, []);
            }
            else
            {
                var inspections = request.Selections.Select(selection => InspectProfile(cleanupService, selection)).ToList();
                response = new OneCCacheCleanupResponse(ProtocolVersion, [], inspections);
            }
        }
        catch
        {
            response = new OneCCacheCleanupResponse(ProtocolVersion, [], [], "ElevatedOperationFailed");
            exitCode = 1;
        }

        WriteResponse(resultPath, response);
        return true;
    }

    private OneCCacheProfileResult ClearProfile(OneCCacheSelection selection) =>
        ClearProfile(_cleanupService, selection);

    private static OneCCacheProfileResult ClearProfile(
        OneCCacheCleanupService cleanupService,
        OneCCacheSelection selection)
    {
        try
        {
            var result = cleanupService.Clear(selection.ProfilePath, selection.Scope);
            return new OneCCacheProfileResult(
                Path.GetFullPath(selection.ProfilePath),
                selection.Scope,
                result.CacheDirectories,
                result.DeletedFiles,
                result.FreedBytes,
                OneCCacheCleanupError.None);
        }
        catch (UnauthorizedAccessException)
        {
            return Failure(selection, OneCCacheCleanupError.AccessDenied);
        }
        catch (InvalidOperationException)
        {
            return Failure(selection, OneCCacheCleanupError.UnsafePath);
        }
        catch (IOException)
        {
            return Failure(selection, OneCCacheCleanupError.InUse);
        }
        catch
        {
            return Failure(selection, OneCCacheCleanupError.Failed);
        }
    }

    private async Task<IReadOnlyList<OneCCacheProfileResult>> ClearElevatedAsync(
        IReadOnlyList<OneCCacheSelection> selections,
        CancellationToken cancellationToken)
    {
        var response = await RunElevatedAsync(selections, OneCCacheElevatedOperation.Clear, cancellationToken);
        return response.Results;
    }

    private async Task<OneCCacheCleanupResponse> RunElevatedAsync(
        IReadOnlyList<OneCCacheSelection> selections,
        OneCCacheElevatedOperation operation,
        CancellationToken cancellationToken)
    {
        var requestPath = ElevatedProtocolPathService.CreateRequestPath(FilePrefix, RequestSuffix);
        var resultPath = BuildResultPath(requestPath);

        try
        {
            var request = new OneCCacheCleanupRequest(
                ProtocolVersion,
                operation,
                selections
                    .Select(selection => selection with { ProfilePath = Path.GetFullPath(selection.ProfilePath) })
                    .Distinct()
                    .ToList());
            WriteNewJson(requestPath, request);

            using var process = Process.Start(CreateElevatedProcess(requestPath))
                                ?? throw new InvalidOperationException("Не удалось запустить операцию с повышенными правами.");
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

            var response = JsonSerializer.Deserialize<OneCCacheCleanupResponse>(
                               File.ReadAllText(resultPath),
                               JsonOptions)
                           ?? throw new InvalidDataException("Получен пустой результат операции с кэшем.");
            if (response.Version != ProtocolVersion || response.FatalError is not null)
            {
                throw new InvalidOperationException("Повышенная операция завершилась с ошибкой.");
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

    private static OneCCacheCleanupRequest ReadRequest(string requestPath)
    {
        var file = new FileInfo(requestPath);
        if (!file.Exists || file.Length is 0 or > MaximumRequestBytes ||
            (file.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Недопустимый запрос очистки кэша.");
        }

        var request = JsonSerializer.Deserialize<OneCCacheCleanupRequest>(
                          File.ReadAllText(requestPath),
                          JsonOptions)
                      ?? throw new InvalidDataException("Запрос очистки кэша пуст.");
        if (request.Version != ProtocolVersion ||
            request.Operation is not (OneCCacheElevatedOperation.Preview or OneCCacheElevatedOperation.Clear) ||
            request.Selections.Count is 0 or > 20_000 ||
            request.Selections.Any(selection =>
                selection.Scope is not (OneCCacheScope.Roaming or OneCCacheScope.Local)))
        {
            throw new InvalidDataException("Версия или состав запроса очистки кэша недопустимы.");
        }

        return request;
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

    private static void WriteResponse(string resultPath, OneCCacheCleanupResponse response) =>
        WriteNewJson(ValidateProtocolPath(resultPath, ResultSuffix), response);

    private static void WriteNewJson<T>(string path, T value)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(stream, value, JsonOptions);
    }

    private static OneCCacheProfileResult Failure(OneCCacheSelection selection, OneCCacheCleanupError error) =>
        new(Path.GetFullPath(selection.ProfilePath), selection.Scope, 0, 0, 0, error);

    private static OneCCacheInspectionResult InspectProfile(
        OneCCacheCleanupService cleanupService,
        OneCCacheSelection selection)
    {
        try
        {
            var preview = cleanupService.Preview(selection.ProfilePath, selection.Scope);
            return new OneCCacheInspectionResult(
                Path.GetFullPath(selection.ProfilePath),
                selection.Scope,
                preview.CacheDirectories,
                preview.Files,
                preview.Bytes,
                OneCCacheCleanupError.None);
        }
        catch (UnauthorizedAccessException)
        {
            return InspectionFailure(selection, OneCCacheCleanupError.AccessDenied);
        }
        catch (InvalidOperationException)
        {
            return InspectionFailure(selection, OneCCacheCleanupError.UnsafePath);
        }
        catch (IOException)
        {
            return InspectionFailure(selection, OneCCacheCleanupError.InUse);
        }
        catch
        {
            return InspectionFailure(selection, OneCCacheCleanupError.Failed);
        }
    }

    private static OneCCacheInspectionResult InspectionFailure(
        OneCCacheSelection selection,
        OneCCacheCleanupError error) =>
        new(Path.GetFullPath(selection.ProfilePath), selection.Scope, 0, 0, 0, error);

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
