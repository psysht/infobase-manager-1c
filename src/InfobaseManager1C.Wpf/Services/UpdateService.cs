using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace InfobaseManager1C.Wpf.Services;

public sealed record AvailableUpdate(Version Version, string Tag, string Notes, Uri ArchiveUrl, Uri ChecksumUrl);

public sealed class UpdateService
{
    private const string ApiUrl = "https://api.github.com/repos/psysht/infobase-manager-1c/releases/latest";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(5) };

    static UpdateService() => Client.DefaultRequestHeaders.UserAgent.ParseAdd("InfobaseManager1C-updater");

    public Version CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Get, ApiUrl);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await Client.SendAsync(request, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
        var root = document.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? string.Empty;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean() ||
            !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) || version <= CurrentVersion)
            return null;

        var archiveName = $"InfobaseManager1C-win-x64-self-contained-{version}.zip";
        var checksumName = archiveName + ".sha256";
        var assets = root.GetProperty("assets").EnumerateArray().ToArray();
        Uri FindAsset(string name)
        {
            var matches = assets.Where(asset => asset.GetProperty("name").GetString() == name).ToArray();
            if (matches.Length != 1 || !Uri.TryCreate(matches[0].GetProperty("browser_download_url").GetString(), UriKind.Absolute, out var url) ||
                url.Scheme != Uri.UriSchemeHttps || url.Host != "github.com" ||
                url.AbsolutePath != $"/psysht/infobase-manager-1c/releases/download/{tag}/{name}")
                throw new InvalidDataException($"В релизе отсутствует ожидаемый файл {name}.");
            return url;
        }

        return new AvailableUpdate(version, tag, root.GetProperty("body").GetString() ?? string.Empty,
            FindAsset(archiveName), FindAsset(checksumName));
    }

    public async Task<string> DownloadAndStageAsync(AvailableUpdate update, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        var stage = Path.Combine(Path.GetTempPath(), "InfobaseManager1C-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            var checksum = await DownloadTextAsync(update.ChecksumUrl, 1024, cancellationToken);
            var archiveName = Path.GetFileName(update.ArchiveUrl.AbsolutePath);
            var fields = checksum.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 2 || fields[1] != archiveName || fields[0].Length != 64 ||
                !fields[0].All(Uri.IsHexDigit))
                throw new InvalidDataException("Некорректная контрольная сумма обновления.");

            var archivePath = Path.Combine(stage, archiveName);
            using (var response = await Client.GetAsync(update.ArchiveUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                var length = response.Content.Headers.ContentLength;
                if (length is null or <= 0 or > 200_000_000)
                    throw new InvalidDataException("Недопустимый размер обновления.");
                await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var output = File.Create(archivePath);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[65536];
                long total = 0;
                int count;
                while ((count = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += count;
                    if (total > length) throw new InvalidDataException("Размер обновления превышен.");
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                    progress?.Report((int)(total * 90 / length.Value));
                }
                if (total != length || !Convert.ToHexString(hash.GetHashAndReset()).Equals(fields[0], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Контрольная сумма обновления не совпадает.");
            }

            var files = Path.Combine(stage, "files");
            Directory.CreateDirectory(files);
            using var archive = ZipFile.OpenRead(archivePath);
            if (archive.Entries.Count is 0 or > 1000) throw new InvalidDataException("Некорректный архив обновления.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long expanded = 0;
            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.FullName != entry.Name || string.IsNullOrWhiteSpace(entry.Name) ||
                    entry.Name is "." or ".." || entry.Name.Contains(':') || !names.Add(entry.Name))
                    throw new InvalidDataException("В архиве обновления обнаружен недопустимый путь.");
                expanded += entry.Length;
                if (expanded > 500_000_000) throw new InvalidDataException("Архив обновления слишком велик.");
                entry.ExtractToFile(Path.Combine(files, entry.Name));
            }
            if (!names.Contains("InfobaseManager1C.exe") || !names.Contains("HELP.md"))
                throw new InvalidDataException("В архиве нет файлов программы.");
            progress?.Report(100);
            return stage;
        }
        catch
        {
            Directory.Delete(stage, recursive: true);
            throw;
        }
    }

    public void StartInstallAfterExit(string stage)
    {
        var appDirectory = AppPaths.AppDirectory;
        if (appDirectory.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
            appDirectory.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Обновление недоступно для сборки в каталоге разработки.");
        var script = Path.Combine(appDirectory, "Apply-Update.ps1");
        if (!File.Exists(script)) throw new FileNotFoundException("Скрипт обновления отсутствует в сборке.", script);
        var stagedScript = Path.Combine(stage, "Apply-Update.ps1");
        File.Copy(script, stagedScript);
        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("Bypass");
        start.ArgumentList.Add("-File");
        start.ArgumentList.Add(stagedScript);
        start.ArgumentList.Add("-ProcessId");
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add("-TargetDirectory");
        start.ArgumentList.Add(appDirectory);
        start.ArgumentList.Add("-StageDirectory");
        start.ArgumentList.Add(stage);
        _ = Process.Start(start) ?? throw new InvalidOperationException("Не удалось запустить установку обновления.");
    }

    private static async Task<string> DownloadTextAsync(Uri url, int maxBytes, CancellationToken token)
    {
        using var response = await Client.GetAsync(url, token);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(token);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Файл контрольной суммы слишком велик.");
        return System.Text.Encoding.ASCII.GetString(bytes);
    }
}
