using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using InfobaseManager1C.Core.WebPublishing;

namespace InfobaseManager1C.Wpf.Services;

public sealed class WebPublicationCoordinator
{
    internal const string ElevatedArgument = "--web-publication-request";
    private const int ProtocolVersion = 1;
    private const int MaximumOperations = 20;
    private const int MaximumRequestBytes = 1_048_576;
    private const string FilePrefix = "InfobaseManager1C.WebPublication.";
    private const string RequestSuffix = ".request.json";
    private const string ResultSuffix = ".result.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public async Task<IisWebPublicationSnapshot> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        if (ProcessElevationService.IsElevated())
        {
            return await new IisWebPublicationDiscoveryService().DiscoverAsync(cancellationToken);
        }

        var response = await RunElevatedAsync(
            new WebPublicationProtocolRequest(ProtocolVersion, WebPublicationProtocolOperation.Discover),
            cancellationToken);
        return response.Snapshot ?? throw new InvalidOperationException("Повышенная проверка IIS не вернула список публикаций.");
    }

    public Task<IisWebPublicationSnapshot> DiscoverWithCurrentPermissionsAsync(
        CancellationToken cancellationToken = default) =>
        new IisWebPublicationDiscoveryService().DiscoverAsync(cancellationToken);

    public async Task<WebPublicationExecutionResult> ExecuteAsync(
        WebPublicationExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalized = request with { Version = ProtocolVersion, BackupRoot = AppPaths.WebPublicationBackupRoot };
        if (ProcessElevationService.IsElevated())
        {
            await ValidateExecutionRequestAsync(normalized, cancellationToken);
            return await new WebPublicationExecutionService().ExecuteAsync(normalized, cancellationToken);
        }

        var response = await RunElevatedAsync(
            new WebPublicationProtocolRequest(ProtocolVersion, WebPublicationProtocolOperation.Execute, normalized),
            cancellationToken);
        return response.ExecutionResult ?? throw new InvalidOperationException("Повышенная операция не вернула результат публикации.");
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
        WebPublicationProtocolResponse response;
        try
        {
            var request = ReadRequest(requestPath);
            if (request.Operation == WebPublicationProtocolOperation.Discover)
            {
                var snapshot = Task.Run(() => new IisWebPublicationDiscoveryService().DiscoverAsync())
                    .GetAwaiter()
                    .GetResult();
                response = new WebPublicationProtocolResponse(ProtocolVersion, snapshot);
            }
            else
            {
                var executionRequest = request.ExecutionRequest
                                       ?? throw new InvalidDataException("Не передан план веб-публикации.");
                var result = Task.Run(async () =>
                    {
                        await ValidateExecutionRequestAsync(executionRequest);
                        return await new WebPublicationExecutionService().ExecuteAsync(executionRequest);
                    })
                    .GetAwaiter()
                    .GetResult();
                response = new WebPublicationProtocolResponse(ProtocolVersion, ExecutionResult: result);
                exitCode = result.Success ? 0 : 1;
            }
        }
        catch
        {
            response = new WebPublicationProtocolResponse(ProtocolVersion, FatalError: "ElevatedOperationFailed");
            exitCode = 1;
        }

        WriteNewJson(resultPath, response);
        return true;
    }

    private static async Task<WebPublicationProtocolResponse> RunElevatedAsync(
        WebPublicationProtocolRequest request,
        CancellationToken cancellationToken)
    {
        var requestPath = ElevatedProtocolPathService.CreateRequestPath(FilePrefix, RequestSuffix);
        var resultPath = BuildResultPath(requestPath);
        try
        {
            WriteNewJson(requestPath, request);
            using var process = Process.Start(CreateElevatedProcess(requestPath))
                                ?? throw new InvalidOperationException("Не удалось запустить проверку IIS с повышенными правами.");
            using var registration = cancellationToken.Register(() =>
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
                throw new InvalidOperationException("Повышенная операция IIS не вернула результат.");
            }

            var response = JsonSerializer.Deserialize<WebPublicationProtocolResponse>(
                               File.ReadAllText(resultPath),
                               JsonOptions)
                           ?? throw new InvalidDataException("Получен пустой ответ операции IIS.");
            if (response.Version != ProtocolVersion || response.FatalError is not null)
            {
                throw new InvalidOperationException("Повышенная операция IIS завершилась с ошибкой.");
            }

            return response;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException("Запрос повышения прав отменён.", exception, cancellationToken);
        }
        finally
        {
            TryDelete(requestPath);
            TryDelete(resultPath);
            ElevatedProtocolPathService.TryRemoveDirectory();
        }
    }

    private static WebPublicationProtocolRequest ReadRequest(string requestPath)
    {
        var file = new FileInfo(requestPath);
        if (!file.Exists || file.Length is 0 or > MaximumRequestBytes ||
            (file.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Недопустимый запрос веб-публикации.");
        }

        var request = JsonSerializer.Deserialize<WebPublicationProtocolRequest>(File.ReadAllText(requestPath), JsonOptions)
                      ?? throw new InvalidDataException("Запрос веб-публикации пуст.");
        if (request.Version != ProtocolVersion ||
            request.Operation is not (WebPublicationProtocolOperation.Discover or WebPublicationProtocolOperation.Execute) ||
            (request.Operation == WebPublicationProtocolOperation.Execute && request.ExecutionRequest is null))
        {
            throw new InvalidDataException("Версия или состав запроса веб-публикации недопустимы.");
        }

        return request;
    }

    private static async Task ValidateExecutionRequestAsync(
        WebPublicationExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Version != ProtocolVersion || request.Operations.Count is 0 or > MaximumOperations ||
            request.Operations.Any(operation => !Enum.IsDefined(operation.Kind)) ||
            !string.Equals(
                Path.GetFullPath(request.BackupRoot),
                Path.GetFullPath(AppPaths.WebPublicationBackupRoot),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Недопустимый состав запроса веб-публикации.");
        }

        WebPublicationPathGuard.EnsureSafePathWithin(
            request.BackupRoot,
            AppPaths.AppDirectory,
            "Каталог резервных копий веб-публикаций");
        ValidateExecutionOptions(request);
        ValidateUniqueOperations(request.Operations);

        var installed = new OneCPlatformDiscoveryService().Discover();
        if (request.Operations.Any(operation =>
                operation.Kind == WebPublicationOperationKind.Publish &&
                (operation.TargetPlatform is null || !installed.Any(item =>
                    string.Equals(item.WebinstPath, operation.TargetPlatform.WebinstPath, StringComparison.OrdinalIgnoreCase) &&
                    item.Architecture == operation.TargetPlatform.Architecture &&
                    string.Equals(item.Version, operation.TargetPlatform.Version, StringComparison.OrdinalIgnoreCase)))))
        {
            throw new InvalidDataException("Одна из выбранных платформ 1С не найдена в стандартных каталогах установки.");
        }

        var snapshot = await new IisWebPublicationDiscoveryService().DiscoverAsync(cancellationToken);
        foreach (var operation in request.Operations.Where(item => item.Kind == WebPublicationOperationKind.Publish))
        {
            var plan = new WebPublicationPlanService().Build(
                [operation.Publication],
                snapshot.ApplicationPools,
                operation.TargetPlatform,
                snapshot.Sites);
            if (!plan.CanApply)
            {
                var errors = plan.GlobalIssues
                    .Concat(plan.Items.SelectMany(item => item.Issues))
                    .Where(issue => issue.Severity == WebPublicationIssueSeverity.Error)
                    .Select(issue => issue.Message);
                throw new InvalidDataException($"Повторная проверка IIS не пройдена: {string.Join(" ", errors)}");
            }
        }

        foreach (var operation in request.Operations)
        {
            var publication = operation.Publication;
            var currentPublication = snapshot.Publications.FirstOrDefault(current =>
                string.Equals(current.IisApplication, publication.IisApplication, StringComparison.OrdinalIgnoreCase));
            if (publication.IsExisting &&
                (currentPublication is null ||
                 !string.Equals(currentPublication.Name, publication.Name, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(currentPublication.SiteName, publication.SiteName, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(currentPublication.ApplicationPath, publication.ApplicationPath, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(currentPublication.Directory, publication.Directory, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(currentPublication.DescriptorPath, publication.DescriptorPath, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException($"Публикация '{publication.Name}' была удалена или её основные пути изменились после предпросмотра.");
            }

            if (operation.Kind == WebPublicationOperationKind.Delete && !publication.IsExisting)
            {
                throw new InvalidDataException("Черновик нельзя передавать в повышенную операцию удаления IIS.");
            }

            if (!publication.IsExisting &&
                (!string.IsNullOrWhiteSpace(publication.IisApplication) ||
                 !string.IsNullOrWhiteSpace(publication.DescriptorPath) ||
                 !string.Equals(publication.ApplicationPath, $"/{publication.Name}", StringComparison.Ordinal)))
            {
                throw new InvalidDataException($"Недопустимые параметры новой публикации '{publication.Name}'.");
            }

            if (!publication.IsExisting && snapshot.Publications.Any(existing =>
                    string.Equals(existing.Name, publication.Name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(existing.Directory, publication.Directory, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException(
                    $"Публикация или каталог '{publication.Name}' уже существуют в IIS. " +
                    "Обновите список из IIS и редактируйте существующую строку.");
            }


            if (publication.IsExisting)
            {
                WebPublicationPathGuard.EnsureSafePath(publication.Directory, "Каталог веб-публикации");
                WebPublicationPathGuard.EnsureSafePath(publication.DescriptorPath, "Файл default.vrd");
            }
            else
            {
                var site = snapshot.Sites.First(item =>
                    string.Equals(item.Name, publication.SiteName, StringComparison.OrdinalIgnoreCase));
                WebPublicationPathGuard.EnsureSafePathWithin(
                    publication.Directory,
                    site.PhysicalPath,
                    "Каталог новой веб-публикации");
            }

            if (operation.Kind == WebPublicationOperationKind.Publish)
            {
                var site = snapshot.Sites.First(item =>
                    string.Equals(item.Name, publication.SiteName, StringComparison.OrdinalIgnoreCase));
                if (!WebPublicationSecurity.IsTrustedHealthUrl(
                        publication.HealthCheckUrl,
                        site,
                        publication.ApplicationPath))
                {
                    throw new InvalidDataException(
                        $"URL проверки публикации '{publication.Name}' не относится к выбранному сайту IIS.");
                }
            }
        }
    }

    private static void ValidateExecutionOptions(WebPublicationExecutionRequest request)
    {
        var standardCodes = new HashSet<int> { 200, 302, 401, 403 };
        if (request.HealthTimeoutSeconds is < 1 or > 60 ||
            request.HealthRetries is < 1 or > 5 ||
            request.HealthRetryDelaySeconds is < 0 or > 30 ||
            request.AllowedHttpStatusCodes is { Count: > 0 } codes &&
            (codes.Count > standardCodes.Count || codes.Any(code => !standardCodes.Contains(code))))
        {
            throw new InvalidDataException("Недопустимые параметры HTTP-проверки веб-публикации.");
        }
    }

    private static void ValidateUniqueOperations(IReadOnlyList<WebPublicationOperation> operations)
    {
        static bool HasDuplicates(IEnumerable<string> values) => values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .GroupBy(value => value, StringComparer.OrdinalIgnoreCase)
            .Any(group => group.Count() > 1);

        if (HasDuplicates(operations.Select(item => item.Publication.Name)) ||
            HasDuplicates(operations.Select(item => item.Publication.IisApplication)) ||
            HasDuplicates(operations.Select(item => Path.GetFullPath(item.Publication.Directory))))
        {
            throw new InvalidDataException("Один запрос содержит повторяющиеся веб-публикации или каталоги.");
        }
    }

    private static ProcessStartInfo CreateElevatedProcess(string requestPath)
    {
        var executable = Path.ChangeExtension(Environment.ProcessPath, ".exe");
        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
        {
            throw new FileNotFoundException("Не найден исполняемый файл программы для повышения прав.");
        }

        var startInfo = new ProcessStartInfo { FileName = executable, UseShellExecute = true, Verb = "runas" };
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
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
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
            // Остаток временного файла не должен скрывать основной результат.
        }
    }

    private enum WebPublicationProtocolOperation
    {
        Discover,
        Execute
    }

    private sealed record WebPublicationProtocolRequest(
        int Version,
        WebPublicationProtocolOperation Operation,
        WebPublicationExecutionRequest? ExecutionRequest = null);

    private sealed record WebPublicationProtocolResponse(
        int Version,
        IisWebPublicationSnapshot? Snapshot = null,
        WebPublicationExecutionResult? ExecutionResult = null,
        string? FatalError = null);
}
