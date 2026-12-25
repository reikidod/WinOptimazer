using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WinOptimizer.Infrastructure;

namespace WinOptimizer.Services;

public sealed record DiscoveredGame(
    string Id,
    string Name,
    string ExePath,
    string InstallDir,
    string Platform);

public interface IGameDiscoveryService
{
    Task<IReadOnlyList<DiscoveredGame>> ScanAsync(CancellationToken ct = default);
}

/// <summary>
/// Поиск установленных игр (в духе OptiScaler Client): Steam, Epic, GOG, Xbox Games.
/// </summary>
public sealed class GameDiscoveryService : IGameDiscoveryService
{
    private static readonly HashSet<string> SkipNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "unitycrashhandler64", "unitycrashhandler32", "crashreportclient",
        "ue4prereqsetup", "vc_redist", "dxsetup", "dotnet", "uninstall",
        "redist", "setup", "installer", "launcher_steam", "steamerrorreporter",
        "cefsharp", "notification_helper", "vcredist", "easyanticheat",
        "battleye", "pbsvc", "werfault",
    };

    public Task<IReadOnlyList<DiscoveredGame>> ScanAsync(CancellationToken ct = default)
        => Task.Run(() => ScanCore(ct), ct);

    private IReadOnlyList<DiscoveredGame> ScanCore(CancellationToken ct)
    {
        var list = new List<DiscoveredGame>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try { ScanSteam(list, seen, ct); }
        catch (Exception ex) { Logger.Error("Steam scan", ex); }

        try { ScanEpic(list, seen, ct); }
        catch (Exception ex) { Logger.Error("Epic scan", ex); }

        try { ScanGog(list, seen, ct); }
        catch (Exception ex) { Logger.Error("GOG scan", ex); }

        try { ScanXbox(list, seen, ct); }
        catch (Exception ex) { Logger.Error("Xbox scan", ex); }

        try { ScanCommonFolders(list, seen, ct); }
        catch (Exception ex) { Logger.Error("Folder scan", ex); }

        return list
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static void ScanSteam(List<DiscoveredGame> list, HashSet<string> seen, CancellationToken ct)
    {
        var steamRoot = FindSteamRoot();
        if (steamRoot is null) return;

        var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        var libraries = new List<string> { Path.Combine(steamRoot, "steamapps") };
        if (File.Exists(vdf))
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
            {
                var p = m.Groups[1].Value.Replace(@"\\", @"\");
                var apps = Path.Combine(p, "steamapps");
                if (Directory.Exists(apps)) libraries.Add(apps);
            }
        }

        foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            foreach (var manifest in Directory.EnumerateFiles(lib, "appmanifest_*.acf"))
            {
                try
                {
                    var text = File.ReadAllText(manifest);
                    var name = MatchVdf(text, "name");
                    var dirName = MatchVdf(text, "installdir");
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dirName)) continue;
                    if (name.Contains("Steamworks", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("Proton", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var gameDir = Path.Combine(lib, "common", dirName);
                    if (!Directory.Exists(gameDir)) continue;
                    var exe = FindBestExe(gameDir);
                    if (exe is null) continue;
                    Add(list, seen, name, exe, gameDir, "Steam");
                }
                catch { /* skip broken manifest */ }
            }
        }
    }

    private static string? FindSteamRoot()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var p = k?.GetValue("SteamPath") as string;
            if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return p.Replace('/', '\\');
        }
        catch { }

        foreach (var c in new[]
                 {
                     @"C:\Program Files (x86)\Steam",
                     @"C:\Program Files\Steam",
                     @"D:\Steam", @"E:\Steam",
                 })
        {
            if (Directory.Exists(c)) return c;
        }
        return null;
    }

    private static string? MatchVdf(string text, string key)
    {
        var m = Regex.Match(text, $"\"{key}\"\\s+\"([^\"]+)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static void ScanEpic(List<DiscoveredGame> list, HashSet<string> seen, CancellationToken ct)
    {
        var manifests = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(manifests)) return;

        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var json = File.ReadAllText(file);
                var name = JsonString(json, "DisplayName") ?? JsonString(json, "AppName");
                var dir = JsonString(json, "InstallLocation");
                var exeRel = JsonString(json, "LaunchExecutable");
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                if (name.Contains("Unreal Engine", StringComparison.OrdinalIgnoreCase)) continue;

                string? exe = null;
                if (!string.IsNullOrEmpty(exeRel))
                {
                    var candidate = Path.Combine(dir, exeRel.Replace('/', '\\'));
                    if (File.Exists(candidate)) exe = candidate;
                }
                exe ??= FindBestExe(dir);
                if (exe is null) continue;
                Add(list, seen, name, exe, dir, "Epic");
            }
            catch { }
        }
    }

    private static void ScanGog(List<DiscoveredGame> list, HashSet<string> seen, CancellationToken ct)
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var games = baseKey.OpenSubKey(@"SOFTWARE\GOG.com\Games");
                if (games is null) continue;

                foreach (var id in games.GetSubKeyNames())
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        using var game = games.OpenSubKey(id);
                        if (game is null) continue;
                        var name = game.GetValue("gameName") as string ?? game.GetValue("name") as string;
                        var path = game.GetValue("path") as string;
                        var exeName = game.GetValue("exe") as string;
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                            continue;

                        string? exe = null;
                        if (!string.IsNullOrWhiteSpace(exeName))
                        {
                            var candidate = Path.IsPathRooted(exeName) ? exeName : Path.Combine(path, exeName);
                            if (File.Exists(candidate)) exe = candidate;
                        }

                        exe ??= FindBestExe(path, maxDepth: 4);
                        if (exe is not null) Add(list, seen, name, exe, path, "GOG");
                    }
                    catch (Exception ex) { Logger.Error($"GOG manifest {id}", ex); }
                }
            }
            catch (Exception ex) { Logger.Error($"GOG registry ({view})", ex); }
        }
    }

    private static void ScanXbox(List<DiscoveredGame> list, HashSet<string> seen, CancellationToken ct)
    {
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            ct.ThrowIfCancellationRequested();
            var root = Path.Combine(drive.RootDirectory.FullName, "XboxGames");
            if (!Directory.Exists(root)) continue;

            foreach (var dir in EnumerateDirectoriesSafe(root))
            {
                ct.ThrowIfCancellationRequested();
                var content = Path.Combine(dir, "Content");
                var search = Directory.Exists(content) ? content : dir;
                var exe = FindBestExe(search, maxDepth: 4);
                if (exe is not null)
                    Add(list, seen, Path.GetFileName(dir), exe, search, "Xbox");
            }
        }
    }

    private static void ScanCommonFolders(List<DiscoveredGame> list, HashSet<string> seen, CancellationToken ct)
    {
        var roots = new List<string>();
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            roots.Add(Path.Combine(drive.RootDirectory.FullName, "Games"));
            roots.Add(Path.Combine(drive.RootDirectory.FullName, "Program Files", "Epic Games"));
        }
        foreach (var root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var dir in EnumerateDirectoriesSafe(root))
            {
                ct.ThrowIfCancellationRequested();
                // не дублировать глубокий скан Steam/Epic
                if (dir.Contains("steamapps", StringComparison.OrdinalIgnoreCase)) continue;
                var exe = FindBestExe(dir, maxDepth: 2);
                if (exe is null) continue;
                Add(list, seen, Path.GetFileName(dir), exe, dir, "Папка");
            }
        }
    }

    /// <summary>
    /// Безопасно получает каталоги первого уровня. Directory.GetDirectories материализует
    /// результат внутри try, поэтому ошибки доступа не вылетают позже во время foreach.
    /// </summary>
    private static IReadOnlyList<string> EnumerateDirectoriesSafe(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return Array.Empty<string>();

        try
        {
            return Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly);
        }
        catch (Exception ex)
        {
            Logger.Error($"Enumerate game directories in {root}", ex);
            return Array.Empty<string>();
        }
    }

    private static string? FindBestExe(string root, int maxDepth = 3)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return null;

        try
        {
            // Bounded breadth-first traversal avoids recursively scanning large game libraries.
            var queue = new Queue<(string Path, int Depth)>();
            var candidates = new List<string>();
            queue.Enqueue((root, 0));

            while (queue.Count > 0)
            {
                var (directory, depth) = queue.Dequeue();
                try
                {
                    foreach (var file in Directory.EnumerateFiles(directory, "*.exe", SearchOption.TopDirectoryOnly))
                    {
                        if (!IsLikelyGameExe(file)) continue;
                        var fileName = Path.GetFileName(file);
                        if (directory.EndsWith("Win64", StringComparison.OrdinalIgnoreCase) &&
                            fileName.Contains("Shipping", StringComparison.OrdinalIgnoreCase))
                            return file;
                        candidates.Add(file);
                    }

                    if (depth >= maxDepth) continue;
                    foreach (var child in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
                    {
                        var name = Path.GetFileName(child);
                        if (name.Equals("Windows", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("Engine", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("EasyAntiCheat", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("BattlEye", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
                            continue;

                        try
                        {
                            if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                                queue.Enqueue((child, depth + 1));
                        }
                        catch (UnauthorizedAccessException) { }
                        catch (IOException) { }
                    }
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }

            return candidates.OrderByDescending(SafeFileLength).FirstOrDefault();
        }
        catch (Exception ex)
        {
            Logger.Error($"Find game executable in {root}", ex);
            return null;
        }
    }

    private static long SafeFileLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }

    private static int DepthFrom(string root, string file)
    {
        var rel = Path.GetRelativePath(root, file);
        return rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length - 1;
    }

    private static bool IsLikelyGameExe(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (SkipNames.Contains(name)) return false;
        if (name.Contains("crash", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Contains("redist", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.EndsWith("Setup", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.EndsWith("Installer", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            if (new FileInfo(path).Length < 1_000_000) return false; // < 1MB unlikely
        }
        catch { return false; }
        return true;
    }

    internal static string CreateStableId(string platform, string executablePath)
    {
        var normalizedPath = Path.GetFullPath(executablePath);
        var key = $"{platform.Trim()}|{normalizedPath}".ToUpperInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(hash.AsSpan(0, 12));
    }

    private static void Add(List<DiscoveredGame> list, HashSet<string> seen, string name, string exe, string dir, string platform)
    {
        if (string.IsNullOrWhiteSpace(name) || !File.Exists(exe)) return;
        string normalizedExe;
        try { normalizedExe = Path.GetFullPath(exe); }
        catch { return; }
        if (!seen.Add(normalizedExe)) return;
        list.Add(new DiscoveredGame(CreateStableId(platform, normalizedExe), name.Trim(), normalizedExe, dir, platform));
    }

    private static string? JsonString(string json, string key)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (JsonException) { return null; }
    }
}
