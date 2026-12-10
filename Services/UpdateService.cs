using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using WinOptimizer.Infrastructure;

namespace WinOptimizer.Services;

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string CurrentVersion,
    string? LatestVersion,
    string? ReleaseNotes,
    string? DownloadUrl,
    string Message,
    string? ExpectedSha256 = null);

public interface IUpdateService
{
    string CurrentVersion { get; }
    string DisplayVersion { get; }
    string GitHubRepo { get; }
    Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default);
    Task<(bool Ok, string Message)> DownloadAndInstallAsync(string downloadUrl, IProgress<string>? progress = null, CancellationToken ct = default, string? expectedSha256 = null);
}

/// <summary>
/// Проверка и установка обновлений с GitHub Releases (reikidod/WinOptimazer).
/// </summary>
public sealed class UpdateService : IUpdateService
{
    public const string DefaultOwner = "reikidod";
    public const string DefaultRepo = "WinOptimazer";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(5),
        DefaultRequestHeaders = { { "User-Agent", "WinOptimizer-Updater" } },
    };

    public string GitHubRepo => $"{DefaultOwner}/{DefaultRepo}";

    /// <summary>
    /// Версия из той же метки, которую показывает интерфейс. AssemblyVersion может оставаться
    /// базовой (0.6.0.0) при отдельных сценариях публикации, поэтому для обновлений используем
    /// InformationalVersion, куда CI записывает полный номер релиза и канал.
    /// </summary>
    public string CurrentVersion => NormalizeVersion(DisplayVersion);

    /// <summary>Версия для показа: с буквенной меткой канала (например, 0.6.193-beta).</summary>
    public string DisplayVersion
    {
        get
        {
            var info = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (string.IsNullOrWhiteSpace(info))
            {
                var version = Assembly.GetExecutingAssembly().GetName().Version;
                return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
            }

            var plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }
    }

    /// <summary>Приложение поставлено установщиком (рядом лежит unins000.exe), а не распаковано из архива.</summary>
    internal static bool InstalledByInstaller => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    /// <summary>Архив для встроенного обновления: только ZIP, без перехода на новый Setup.exe.</summary>
    internal static string? PickUpdateArchiveAsset(IReadOnlyList<(string Name, string Url)> assets)
    {
        var zip = assets.FirstOrDefault(a =>
            a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            && a.Name.Contains("WinOptimizer", StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrWhiteSpace(zip.Url) ? null : zip.Url;
    }

    internal static string? NormalizeSha256Digest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest)) return null;
        digest = digest.Trim();
        if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            digest = digest["sha256:".Length..];

        return Regex.IsMatch(digest, @"^[0-9a-f]{64}$", RegexOptions.IgnoreCase)
            ? digest.ToLowerInvariant()
            : null;
    }

    internal static (string? Url, string? Sha256) PickUpdateArchiveAssetWithDigest(
        IReadOnlyList<(string Name, string Url, string? Digest)> assets)
    {
        var zip = assets.FirstOrDefault(a =>
            a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            && a.Name.Contains("WinOptimizer", StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrWhiteSpace(zip.Url)
            ? (null, null)
            : (zip.Url, NormalizeSha256Digest(zip.Digest));
    }

    /// <summary>
    /// Принимает только ссылки на assets релизов этого репозитория.
    /// GitHub может перенаправить такую ссылку на собственный CDN после начала загрузки.
    /// </summary>
    internal static bool IsTrustedDownloadUrl(string? downloadUrl)
    {
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri))
            return false;

        return uri.Scheme == Uri.UriSchemeHttps
               && uri.IsDefaultPort
               && string.IsNullOrEmpty(uri.UserInfo)
               && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
               && uri.AbsolutePath.StartsWith(
                   $"/{DefaultOwner}/{DefaultRepo}/releases/download/",
                   StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Канал, из которого собрана запущенная версия: «beta» по метке в версии, иначе «stable».</summary>
    internal string InstalledChannel => ChannelOfLabel(DisplayVersion);

    internal static string ChannelOfLabel(string label) =>
        label.EndsWith("-beta", StringComparison.OrdinalIgnoreCase) ? AppSettings.BetaChannel : AppSettings.StableChannel;

    /// <summary>
    /// Релиз нужного канала: stable пропускает prerelease; beta предпочитает prerelease (тег -beta),
    /// и только если бет нет — берёт свежий стабильный.
    /// </summary>
    internal static JsonElement? PickRelease(JsonElement releases, bool beta)
    {
        if (releases.ValueKind != JsonValueKind.Array) return null;

        // GitHub возвращает релизы по дате публикации, а не по номеру версии.
        // После переиздания/задержанного workflow это может вернуть более старую версию.
        JsonElement? PickHighest(bool prereleaseOnly)
        {
            JsonElement? best = null;
            string? bestVersion = null;

            foreach (var release in releases.EnumerateArray())
            {
                if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
                    continue;

                var tag = release.TryGetProperty("tag_name", out var tagElement)
                    ? tagElement.GetString() ?? string.Empty
                    : string.Empty;
                var prerelease = (release.TryGetProperty("prerelease", out var pre)
                                  && pre.ValueKind == JsonValueKind.True)
                                 || tag.EndsWith("-beta", StringComparison.OrdinalIgnoreCase);
                if (prerelease != prereleaseOnly)
                    continue;

                var version = NormalizeVersion(tag);
                if (!Regex.IsMatch(version, @"^\d+(?:\.\d+){1,3}[a-z]?$", RegexOptions.IgnoreCase))
                    continue;

                if (best is null || CompareVersions(bestVersion!, version) < 0)
                {
                    best = release;
                    bestVersion = version;
                }
            }

            return best;
        }

        // Beta предпочитает prerelease, но если их нет — использует стабильный релиз.
        return beta ? PickHighest(true) ?? PickHighest(false) : PickHighest(false);
    }

    /// <summary>
    /// Предлагать ли обновление. Номера сборок общие для обоих каналов и только растут, поэтому достаточно сравнить версии.
    /// Исключение — возврат с беты на стабильный канал: стабильная версия может быть старше установленной беты.
    /// </summary>
    internal static bool IsUpdate(string current, string installedChannel, string latest, string latestChannel, bool betaSelected)
    {
        var cmp = CompareVersions(current, latest);
        if (cmp < 0) return true;

        // Переход с beta на stable может быть нужен даже при совпадающем номере версии:
        // канал — часть идентичности релиза, а не только суффикс для отображения.
        return !betaSelected && cmp >= 0
               && installedChannel == AppSettings.BetaChannel
               && latestChannel == AppSettings.StableChannel;
    }

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        var current = CurrentVersion;
        try
        {
            var beta = AppSettings.Current.UpdateChannel == AppSettings.BetaChannel;
            // Список, а не /releases/latest: latest не отдаёт бета-релизы (они помечены prerelease).
            var url = $"https://api.github.com/repos/{DefaultOwner}/{DefaultRepo}/releases?per_page=20";
            using var resp = await Http.GetAsync(url, ct).ConfigureAwait(false);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(false, current, null, null, null,
                    "Релизы на GitHub пока не опубликованы.");
            }
            resp.EnsureSuccessStatusCode();
            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            if (PickRelease(doc.RootElement, beta) is not { } root)
            {
                return new UpdateCheckResult(false, current, null, null, null,
                    beta ? "Релизы на GitHub пока не опубликованы." : "Стабильных релизов пока нет.");
            }
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            var latest = NormalizeVersion(tag);
            var notes = root.TryGetProperty("body", out var body) ? body.GetString() : null;
            string? download = null;
            string? downloadSha256 = null;
            if (root.TryGetProperty("assets", out var assets))
            {
                var list = new List<(string Name, string Url, string? Digest)>();
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString() ?? "";
                    var dl = a.GetProperty("browser_download_url").GetString();
                    var digest = a.TryGetProperty("digest", out var digestElement)
                        ? digestElement.GetString()
                        : null;
                    if (dl is not null) list.Add((name, dl, digest));
                }

                (download, downloadSha256) = PickUpdateArchiveAssetWithDigest(list);
            }

            if (string.IsNullOrEmpty(latest))
            {
                return new UpdateCheckResult(false, current, tag, notes, download,
                    "Не удалось разобрать номер версии релиза.");
            }

            var isPre = root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True;
            var latestChannel = isPre || tag.EndsWith("-beta", StringComparison.OrdinalIgnoreCase)
                ? AppSettings.BetaChannel : AppSettings.StableChannel;
            var update = IsUpdate(current, InstalledChannel, latest, latestChannel, beta);
            var label = latestChannel == AppSettings.BetaChannel ? latest + " (бета)" : latest;
            if (update && download is not null && downloadSha256 is not null)
            {
                var switching = CompareVersions(current, latest) >= 0;
                return new UpdateCheckResult(true, current, latest, notes, download,
                    switching
                        ? $"Переход на стабильную версию {label} (сейчас {DisplayVersion})."
                        : $"Доступна версия {label} (сейчас {DisplayVersion}).",
                    downloadSha256);
            }
            if (update && download is not null)
            {
                return new UpdateCheckResult(true, current, latest, notes, null,
                    $"Обновление {latest} найдено, но GitHub не предоставил корректный SHA-256 для ZIP. Установка заблокирована для безопасности.");
            }
            if (update)
            {
                return new UpdateCheckResult(true, current, latest, notes, null,
                    $"Доступна версия {latest}, но ZIP-архив для встроенного обновления в релизе не найден.");
            }

            return new UpdateCheckResult(false, current, latest, notes, download,
                $"У вас актуальная версия {current}.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Отмена — штатный исход запроса, а не ошибка связи с GitHub.
            throw;
        }
        catch (Exception ex)
        {
            Logger.Error("Update check failed", ex);
            return new UpdateCheckResult(false, current, null, null, null,
                "Не удалось проверить обновления: " + ex.Message);
        }
    }

    public async Task<(bool Ok, string Message)> DownloadAndInstallAsync(
        string downloadUrl, IProgress<string>? progress = null, CancellationToken ct = default, string? expectedSha256 = null)
    {
        string? temporaryDownload = null;
        try
        {
            if (!IsTrustedDownloadUrl(downloadUrl))
                return (false, "Ссылка на обновление не принадлежит релизам WinOptimizer на GitHub.");

            var normalizedSha256 = NormalizeSha256Digest(expectedSha256);
            if (normalizedSha256 is null)
                return (false, "Установка обновления заблокирована: нет корректного SHA-256 из GitHub Releases.");

            ct.ThrowIfCancellationRequested();
            Directory.CreateDirectory(AppPaths.DownloadsDirectory);
            var uri = new Uri(downloadUrl, UriKind.Absolute);
            var name = Path.GetFileName(uri.AbsolutePath);
            if (string.IsNullOrWhiteSpace(name)) name = "WinOptimizer-update.bin";
            var path = Path.Combine(AppPaths.DownloadsDirectory, name);
            temporaryDownload = path + "." + Guid.NewGuid().ToString("N") + ".download";

            progress?.Report("Скачиваю обновление…");
            await using (var fs = new FileStream(
                temporaryDownload, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 81920, options: FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await using var stream = await Http.GetStreamAsync(uri, ct).ConfigureAwait(false);
                await stream.CopyToAsync(fs, ct).ConfigureAwait(false);
                await fs.FlushAsync(ct).ConfigureAwait(false);
            }

            ct.ThrowIfCancellationRequested();

            progress?.Report("Проверяю SHA-256…");
            await using (var verifyStream = new FileStream(
                temporaryDownload, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 81920, options: FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(verifyStream, ct).ConfigureAwait(false));
                var expectedBytes = Convert.FromHexString(normalizedSha256);
                var actualBytes = Convert.FromHexString(actualHash);
                if (!CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes))
                    return (false, "SHA-256 загруженного архива не совпадает с GitHub Releases. Обновление не будет установлено.");
            }

            // Файл становится доступен установщику только после успешной проверки целостности.
            File.Move(temporaryDownload, path, overwrite: true);
            temporaryDownload = null;

            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                progress?.Report("Запускаю установщик…");
                var installDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
                // Inno Setup: тихая установка в ту же папку. После успеха сам перезапустит приложение
                // (ShouldRelaunch в WinOptimizer.iss), поэтому NORELAUNCH не передаём.
                // Нужны права администратора — иначе файлы в Program Files не заменятся.
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = path,
                        Arguments = $"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=\"{installDir}\"",
                        UseShellExecute = true,
                        Verb = "runas",
                    });
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    return (false, "Обновление отменено: нужны права администратора для установщика.");
                }

                // Отпускаем мьютекс (AppMutex в iss) и выходим — установщик дождётся и поставит файлы.
                ShutdownApp();
                return (true, "Установщик обновления запущен. Приложение закроется и откроется снова.");
            }

            if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                progress?.Report("Распаковываю обновление…");
                var extract = Path.Combine(AppPaths.DownloadsDirectory, "update-extract");
                if (Directory.Exists(extract)) Directory.Delete(extract, true);
                System.IO.Compression.ZipFile.ExtractToDirectory(path, extract);
                var exe = Directory.EnumerateFiles(extract, "WinOptimizer.exe", SearchOption.AllDirectories).FirstOrDefault()
                           ?? Directory.EnumerateFiles(extract, "*.exe", SearchOption.AllDirectories)
                               .FirstOrDefault(f => !f.Contains("Setup", StringComparison.OrdinalIgnoreCase));
                if (exe is null)
                    return (false, "В архиве не найден WinOptimizer.exe.");

                var targetDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
                var bat = Path.Combine(AppPaths.DownloadsDirectory, "apply-update.bat");
                var pid = Environment.ProcessId;
                var content = $"""
                    @echo off
                    chcp 65001 >nul
                    :wait
                    tasklist /fi "PID eq {pid}" 2>nul | find " {pid} " >nul
                    if not errorlevel 1 (
                        timeout /t 1 /nobreak >nul
                        goto wait
                    )
                    xcopy /y /e /i /q "{extract}\*" "{targetDir}\"
                    if errorlevel 1 (
                        echo xcopy failed
                        exit /b 1
                    )
                    start "" "{Path.Combine(targetDir, Path.GetFileName(exe))}"
                    del "%~f0"
                    """;
                await File.WriteAllTextAsync(bat, content, ct).ConfigureAwait(false);

                // В Program Files нужны права администратора; в пользовательской папке — обычно нет.
                var needAdmin = InstalledByInstaller || targetDir.Contains("Program Files", StringComparison.OrdinalIgnoreCase);
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = bat,
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                    };
                    if (needAdmin)
                        psi.Verb = "runas";
                    Process.Start(psi);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    return (false, "Обновление отменено: для замены файлов нужны права администратора.");
                }

                ShutdownApp();
                return (true, "Обновление будет применено после закрытия. Перезапуск…");
            }

            return (false, "Неизвестный формат файла обновления.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Logger.Info("Загрузка обновления отменена пользователем.");
            return (false, "Загрузка обновления отменена.");
        }
        catch (Exception ex)
        {
            Logger.Error("Update install failed", ex);
            return (false, ex.Message);
        }
        finally
        {
            if (temporaryDownload is not null)
            {
                try { File.Delete(temporaryDownload); }
                catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
                {
                    Logger.Error("Не удалось удалить неполный файл обновления", cleanupError);
                }
            }
        }
    }

    private static void ShutdownApp()
    {
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            System.Windows.Application.Current.Shutdown();
        });
    }

    internal static string NormalizeVersion(string tag)
    {
        tag = tag.Trim();
        if (tag.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            tag = tag[1..];

        // Поддерживаем буквенные patch-релизы (0.7.7a) и их SemVer-метку
        // в сборке (0.7.7-a-beta), не принимая канал beta за буквенный патч.
        var match = Regex.Match(
            tag,
            @"^(?<numeric>\d+(?:\.\d+){1,3})(?:-?(?<patch>[a-z]))?(?:-(?:beta|dev|stable))?$",
            RegexOptions.IgnoreCase);
        return match.Success
            ? match.Groups["numeric"].Value + match.Groups["patch"].Value.ToLowerInvariant()
            : tag;
    }

    internal static int CompareVersions(string a, string b)
    {
        static (int[] Parts, string Patch) Parse(string value)
        {
            var match = Regex.Match(value, @"^(?<numeric>\d+(?:\.\d+){1,3})(?<patch>[a-z]?)$", RegexOptions.IgnoreCase);
            var numeric = match.Success ? match.Groups["numeric"].Value : value;
            var patch = match.Success ? match.Groups["patch"].Value.ToLowerInvariant() : string.Empty;
            var parts = numeric.Split('.').Select(part => int.TryParse(part, out var number) ? number : 0).ToArray();
            return (parts, patch);
        }

        var left = Parse(a);
        var right = Parse(b);
        var length = Math.Max(left.Parts.Length, right.Parts.Length);
        for (var index = 0; index < length; index++)
        {
            var x = index < left.Parts.Length ? left.Parts[index] : 0;
            var y = index < right.Parts.Length ? right.Parts[index] : 0;
            if (x != y) return x.CompareTo(y);
        }

        // Буквенный патч новее базовой версии; a < b < c и т. д.
        return string.CompareOrdinal(left.Patch, right.Patch);
    }
}
