using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace InfobaseManager1C.Core.WebPublishing;

public sealed class WebPublicationExecutionService
{
    private const long MinimumFreeSpaceBytes = 100L * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly INativeCommandRunner _commandRunner;
    private readonly string _appCmdPath;

    public WebPublicationExecutionService(
        INativeCommandRunner? commandRunner = null,
        string? appCmdPath = null)
    {
        _commandRunner = commandRunner ?? new NativeCommandRunner();
        _appCmdPath = appCmdPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32",
            "inetsrv",
            "appcmd.exe");
    }

    public async Task<WebPublicationExecutionResult> ExecuteAsync(
        WebPublicationExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);

        using var mutex = new Mutex(true, "Global\\InfobaseManager1C.WebPublishing", out var createdNew);
        if (!createdNew)
        {
            return new WebPublicationExecutionResult(
                false,
                string.Empty,
                string.Empty,
                [],
                "Уже выполняется другая операция с веб-публикациями.");
        }

        var backupDirectory = string.Empty;
        var iisBackupName = string.Empty;
        var itemResults = new List<WebPublicationItemResult>();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureFreeSpace(request.BackupRoot);
            backupDirectory = CreateBackupDirectory(request.BackupRoot);
            iisBackupName = $"InfobaseManager1C-{DateTime.Now:yyyyMMdd-HHmmss}";
            var iisBackup = await _commandRunner.RunAsync(
                _appCmdPath,
                ["add", "backup", iisBackupName],
                cancellationToken);
            if (iisBackup.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"Не удалось создать резервную копию IIS: {iisBackup.StandardError}{iisBackup.StandardOutput}".Trim());
            }

            await WriteManifestAsync(request, backupDirectory, iisBackupName, cancellationToken);
            foreach (var operation in request.Operations)
            {
                var result = operation.Kind == WebPublicationOperationKind.Delete
                    ? await DeleteOneAsync(operation, backupDirectory, cancellationToken)
                    : await PublishOneAsync(request, operation, backupDirectory, cancellationToken);
                itemResults.Add(result);
                await AppendResultLogAsync(backupDirectory, result, cancellationToken);
                if (!result.Success)
                {
                    return new WebPublicationExecutionResult(
                        false,
                        backupDirectory,
                        iisBackupName,
                        itemResults,
                        $"Обработка остановлена на публикации '{operation.Publication.Name}'.");
                }
            }

            if (request.RecycleApplicationPools)
            {
                foreach (var pool in request.Operations
                             .Where(item => item.Kind == WebPublicationOperationKind.Publish)
                             .Select(item => item.Publication.ApplicationPool)
                             .Where(item => !string.IsNullOrWhiteSpace(item))
                             .Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var recycle = await _commandRunner.RunAsync(
                        _appCmdPath,
                        ["recycle", "apppool", $"/apppool.name:{pool}"],
                        cancellationToken);
                    if (recycle.ExitCode != 0)
                    {
                        var warning = new WebPublicationItemResult(
                            pool,
                            WebPublicationOperationKind.Publish,
                            false,
                            true,
                            recycle.ExitCode,
                            null,
                            "Публикации завершены, но пул не удалось переработать.",
                            []);
                        itemResults.Add(warning);
                        await AppendResultLogAsync(backupDirectory, warning, cancellationToken);
                        return new WebPublicationExecutionResult(
                            false,
                            backupDirectory,
                            iisBackupName,
                            itemResults,
                            warning.Message);
                    }
                }
            }

            return new WebPublicationExecutionResult(
                true,
                backupDirectory,
                iisBackupName,
                itemResults);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new WebPublicationExecutionResult(
                false,
                backupDirectory,
                iisBackupName,
                itemResults,
                exception.Message);
        }
        finally
        {
            try
            {
                mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Mutex мог быть освобождён при аварийном завершении.
            }
        }
    }

    private async Task<WebPublicationItemResult> PublishOneAsync(
        WebPublicationExecutionRequest request,
        WebPublicationOperation operation,
        string backupDirectory,
        CancellationToken cancellationToken)
    {
        var publication = operation.Publication;
        var publicationApplied = false;
        try
        {
            var descriptorBackup = string.Empty;
            if (publication.IsExisting)
            {
                descriptorBackup = Path.Combine(backupDirectory, $"{publication.Name}-default.vrd");
                File.Copy(publication.DescriptorPath, descriptorBackup, overwrite: false);
            }
            else
            {
                Directory.CreateDirectory(publication.Directory);
            }

            var arguments = new List<string>
            {
                "-publish",
                "-iis",
                "-wsdir",
                publication.Name,
                "-dir",
                publication.Directory,
                "-connstr",
                publication.ConnectionString
            };
            if (!string.IsNullOrWhiteSpace(descriptorBackup))
            {
                arguments.Add("-descriptor");
                arguments.Add(descriptorBackup);
            }

            await File.AppendAllTextAsync(
                Path.Combine(backupDirectory, "commands.txt"),
                FormatCommand(operation.TargetPlatform!.WebinstPath, arguments) + Environment.NewLine,
                Encoding.UTF8,
                cancellationToken);
            var webinst = await _commandRunner.RunAsync(
                operation.TargetPlatform!.WebinstPath,
                arguments,
                cancellationToken);
            await File.AppendAllTextAsync(
                Path.Combine(backupDirectory, "native-output.log"),
                $"[{DateTime.Now:O}] {publication.Name} exit={webinst.ExitCode}{Environment.NewLine}" +
                WebPublicationSecurity.RedactConnectionString(webinst.StandardOutput) + Environment.NewLine +
                WebPublicationSecurity.RedactConnectionString(webinst.StandardError) + Environment.NewLine,
                Encoding.UTF8,
                cancellationToken);
            if (webinst.ExitCode != 0)
            {
                return Failure(publication.Name, operation.Kind, webinst.ExitCode, "webinst.exe завершился с ошибкой.", publicationApplied);
            }

            publicationApplied = true;

            var iisApplication = string.IsNullOrWhiteSpace(publication.IisApplication)
                ? $"{publication.SiteName}/{publication.Name}"
                : publication.IisApplication;
            var assignPool = await _commandRunner.RunAsync(
                _appCmdPath,
                ["set", "app", iisApplication, $"/applicationPool:{publication.ApplicationPool}"],
                cancellationToken);
            if (assignPool.ExitCode != 0)
            {
                return Failure(
                    publication.Name,
                    operation.Kind,
                    assignPool.ExitCode,
                    $"Публикация создана, но не удалось назначить пул '{publication.ApplicationPool}'.",
                    publicationApplied);
            }

            var descriptorPath = Path.Combine(publication.Directory, "default.vrd");
            if (!File.Exists(descriptorPath))
            {
                return Failure(publication.Name, operation.Kind, webinst.ExitCode, "После публикации отсутствует default.vrd.", publicationApplied);
            }

            var missingParts = string.IsNullOrWhiteSpace(descriptorBackup)
                ? []
                : CompareDescriptorStructure(descriptorBackup, descriptorPath);
            var health = await CheckHealthAsync(request, publication.HealthCheckUrl, cancellationToken);
            if (!health.Success)
            {
                return new WebPublicationItemResult(
                    publication.Name,
                    operation.Kind,
                    false,
                    publicationApplied,
                    webinst.ExitCode,
                    health.StatusCode,
                    health.Message,
                    missingParts);
            }

            var message = missingParts.Count == 0
                ? "Публикация и HTTP-проверка выполнены успешно."
                : "Публикация выполнена, но в новом default.vrd исчезли элементы или атрибуты.";
            return new WebPublicationItemResult(
                publication.Name,
                operation.Kind,
                true,
                publicationApplied,
                webinst.ExitCode,
                health.StatusCode,
                message,
                missingParts);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Failure(publication.Name, operation.Kind, null, exception.Message, publicationApplied);
        }
    }

    private async Task<WebPublicationItemResult> DeleteOneAsync(
        WebPublicationOperation operation,
        string backupDirectory,
        CancellationToken cancellationToken)
    {
        var publication = operation.Publication;
        try
        {
            if (!publication.IsExisting || !File.Exists(publication.DescriptorPath))
            {
                return Failure(publication.Name, operation.Kind, null, "Удалять можно только существующую публикацию с доступным default.vrd.");
            }

            var descriptorBackup = Path.Combine(backupDirectory, $"{publication.Name}-default.vrd");
            File.Copy(publication.DescriptorPath, descriptorBackup, overwrite: false);
            var arguments = new List<string>
            {
                "delete",
                "app",
                publication.IisApplication
            };
            await File.AppendAllTextAsync(
                Path.Combine(backupDirectory, "commands.txt"),
                FormatCommand(_appCmdPath, arguments) + Environment.NewLine,
                Encoding.UTF8,
                cancellationToken);
            var appcmd = await _commandRunner.RunAsync(_appCmdPath, arguments, cancellationToken);
            await File.AppendAllTextAsync(
                Path.Combine(backupDirectory, "native-output.log"),
                $"[{DateTime.Now:O}] delete {publication.Name} exit={appcmd.ExitCode}{Environment.NewLine}" +
                WebPublicationSecurity.RedactConnectionString(appcmd.StandardOutput) + Environment.NewLine +
                WebPublicationSecurity.RedactConnectionString(appcmd.StandardError) + Environment.NewLine,
                Encoding.UTF8,
                cancellationToken);
            return appcmd.ExitCode == 0
                ? new WebPublicationItemResult(
                    publication.Name,
                    operation.Kind,
                    true,
                    true,
                    appcmd.ExitCode,
                    null,
                    "Публикация удалена из IIS. Отдельное удаление физического каталога не выполнялось.",
                    [])
                : Failure(publication.Name, operation.Kind, appcmd.ExitCode, "appcmd.exe не смог удалить приложение IIS.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Failure(publication.Name, operation.Kind, null, exception.Message);
        }
    }

    private static void ValidateRequest(WebPublicationExecutionRequest request)
    {
        if (request.Version != 1 || request.Operations.Count is 0 or > 20)
        {
            throw new InvalidDataException("Недопустимая версия или состав запроса публикации.");
        }

        if (request.Operations.Any(operation => !Enum.IsDefined(operation.Kind)) ||
            request.Operations.Any(operation =>
                operation.Kind == WebPublicationOperationKind.Publish &&
                (operation.TargetPlatform is null || !File.Exists(operation.TargetPlatform.WebinstPath))) ||
            WebPublicationSecurity.ContainsForbiddenSecret(
                string.Join(';', request.Operations
                    .Where(item => item.Kind == WebPublicationOperationKind.Publish)
                    .Select(item => item.Publication.ConnectionString))))
        {
            throw new InvalidDataException("Запрос содержит недопустимый путь или секретные параметры.");
        }

        if (request.HealthTimeoutSeconds is < 1 or > 60 ||
            request.HealthRetries is < 1 or > 5 ||
            request.HealthRetryDelaySeconds is < 0 or > 30 ||
            request.AllowedHttpStatusCodes is { Count: > 0 } codes &&
            (codes.Count > 4 || codes.Any(code => code is not (200 or 302 or 401 or 403))))
        {
            throw new InvalidDataException("Недопустимые параметры HTTP-проверки.");
        }


        if (request.Operations
                .GroupBy(operation => operation.Publication.Name, StringComparer.OrdinalIgnoreCase)
                .Any(group => group.Count() > 1))
        {
            throw new InvalidDataException("Запрос содержит повторяющиеся веб-публикации.");
        }
    }

    private static string CreateBackupDirectory(string backupRoot)
    {
        Directory.CreateDirectory(backupRoot);
        for (var suffix = 0; suffix < 100; suffix++)
        {
            var name = DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + (suffix == 0 ? string.Empty : $"-{suffix}");
            var path = Path.Combine(backupRoot, name);
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
                return path;
            }
        }

        throw new IOException("Не удалось создать уникальный каталог резервной копии.");
    }

    private static void EnsureFreeSpace(string backupRoot)
    {
        var fullPath = Path.GetFullPath(backupRoot);
        var root = Path.GetPathRoot(fullPath) ?? throw new IOException("Не удалось определить диск резервной копии.");
        var drive = new DriveInfo(root);
        if (drive.AvailableFreeSpace < MinimumFreeSpaceBytes)
        {
            throw new IOException($"На диске '{root}' менее 100 МБ свободного места.");
        }
    }

    private static async Task WriteManifestAsync(
        WebPublicationExecutionRequest request,
        string backupDirectory,
        string iisBackupName,
        CancellationToken cancellationToken)
    {
        var manifest = new
        {
            Timestamp = DateTimeOffset.Now,
            Computer = Environment.MachineName,
            User = Environment.UserName,
            IisBackupName = iisBackupName,
            Operations = request.Operations.Select(operation => new
            {
                operation.Kind,
                Platform = operation.TargetPlatform,
                operation.Publication.Name,
                operation.Publication.IisApplication,
                operation.Publication.Directory,
                ConnectionString = WebPublicationSecurity.RedactConnectionString(operation.Publication.ConnectionString),
                operation.Publication.DescriptorPath,
                operation.Publication.HealthCheckUrl,
                operation.Publication.ApplicationPool,
                operation.Publication.IsExisting
            })
        };
        await File.WriteAllTextAsync(
            Path.Combine(backupDirectory, "manifest.json"),
            JsonSerializer.Serialize(manifest, JsonOptions),
            Encoding.UTF8,
            cancellationToken);
    }

    private static async Task AppendResultLogAsync(
        string backupDirectory,
        WebPublicationItemResult result,
        CancellationToken cancellationToken)
    {
        var line = JsonSerializer.Serialize(new { Timestamp = DateTimeOffset.Now, Result = result });
        await File.AppendAllTextAsync(
            Path.Combine(backupDirectory, "results.jsonl"),
            line + Environment.NewLine,
            Encoding.UTF8,
            cancellationToken);
    }

    private static List<string> CompareDescriptorStructure(string beforePath, string afterPath)
    {
        try
        {
            var before = ReadDescriptorSignature(beforePath);
            var after = ReadDescriptorSignature(afterPath);
            return before.Except(after, StringComparer.Ordinal).Order().ToList();
        }
        catch (Exception exception) when (exception is IOException or System.Xml.XmlException)
        {
            return [$"Ошибка сравнения XML: {exception.Message}"];
        }
    }

    private static HashSet<string> ReadDescriptorSignature(string path)
    {
        var document = XDocument.Load(path, LoadOptions.PreserveWhitespace);
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (document.Root is null)
        {
            return result;
        }

        AddSignature(document.Root, string.Empty, result);
        return result;
    }

    private static void AddSignature(XElement element, string parent, ISet<string> result)
    {
        var path = $"{parent}/{element.Name.LocalName}";
        result.Add($"E:{path}");
        foreach (var attribute in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
        {
            result.Add($"A:{path}/@{attribute.Name.LocalName}");
        }

        foreach (var child in element.Elements())
        {
            AddSignature(child, path, result);
        }
    }

    private static async Task<(bool Success, int? StatusCode, string Message)> CheckHealthAsync(
        WebPublicationExecutionRequest request,
        string url,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return (true, null, "HTTP-проверка не задана.");
        }

        var allowedCodes = request.AllowedHttpStatusCodes is { Count: > 0 }
            ? request.AllowedHttpStatusCodes
            : [200, 302, 401, 403];
        int? lastCode = null;
        string lastMessage = string.Empty;
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(request.HealthTimeoutSeconds) };
        for (var attempt = 1; attempt <= request.HealthRetries; attempt++)
        {
            try
            {
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                lastCode = (int)response.StatusCode;
                if (allowedCodes.Contains(lastCode.Value))
                {
                    return (true, lastCode, $"HTTP {lastCode}.");
                }

                lastMessage = $"Получен HTTP {lastCode}.";
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                lastMessage = exception.Message;
            }

            if (attempt < request.HealthRetries && request.HealthRetryDelaySeconds > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(request.HealthRetryDelaySeconds), cancellationToken);
            }
        }

        var guidance = lastCode == 500
            ? " webinst.exe уже выполнил публикацию; проверьте доступность информационной базы, Ref и совпадение версии веб-компонента с сервером 1С."
            : string.Empty;
        return (false, lastCode, $"HTTP-проверка не пройдена: {lastMessage}{guidance}");
    }

    private static string FormatCommand(string fileName, IReadOnlyList<string> arguments)
    {
        var safeArguments = arguments.Select(argument =>
        {
            var safe = WebPublicationSecurity.RedactConnectionString(argument);
            return safe.Any(char.IsWhiteSpace) || safe.Contains('"')
                ? $"\"{safe.Replace("\"", "\\\"")}\""
                : safe;
        });
        return $"\"{fileName}\" {string.Join(' ', safeArguments)}";
    }

    private static WebPublicationItemResult Failure(
        string name,
        WebPublicationOperationKind operationKind,
        int? exitCode,
        string message,
        bool publicationApplied = false) =>
        new(name, operationKind, false, publicationApplied, exitCode, null, message, []);
}
