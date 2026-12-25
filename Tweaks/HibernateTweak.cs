using System.Diagnostics;
using WinOptimizer.Infrastructure;

namespace WinOptimizer.Tweaks;

/// <summary>
/// Управляет гибернацией штатной командой powercfg и сохраняет исходное состояние
/// по наличию hiberfil.sys. Не подменяет системную команду записью одного значения реестра.
/// </summary>
public sealed class HibernateTweak : ITweak
{
    private const string BackupKey = "powercfg:hibernate";
    private readonly BackupStore _backup;

    public HibernateTweak(TweakInfo info, BackupStore backup)
    {
        Info = info;
        _backup = backup;
    }

    public TweakInfo Info { get; }
    public bool RequiresRestorePoint => true;

    private static string HibernateFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "hiberfil.sys");

    public bool IsApplied() => !File.Exists(HibernateFile);

    public void Apply()
    {
        if (IsApplied()) return;

        var wasEnabled = File.Exists(HibernateFile);
        _backup.Save(Info.Id,
        [
            new SavedValue(BackupKey, "enabled", "String", wasEnabled ? "true" : "false", Existed: true)
        ]);

        RunPowerCfg("/hibernate off");
        if (!IsApplied())
            throw new InvalidOperationException("Windows не подтвердила отключение гибернации: hiberfil.sys всё ещё существует.");
    }

    public void Revert()
    {
        var saved = _backup.Get(Info.Id)?.FirstOrDefault(v => v.Key == BackupKey && v.Name == "enabled");
        // Если WinOptimizer не сохранял исходное состояние, откат не должен
        // включать гибернацию, отключённую пользователем до запуска приложения.
        if (saved is null) return;

        if (!bool.TryParse(saved.Data, out var wasEnabled))
            throw new InvalidDataException("В резервной копии отсутствует исходное состояние гибернации.");

        RunPowerCfg(wasEnabled ? "/hibernate on" : "/hibernate off");

        var isEnabledNow = File.Exists(HibernateFile);
        if (wasEnabled != isEnabledNow)
            throw new InvalidOperationException("Не удалось подтвердить восстановление исходного состояния гибернации.");

        _backup.Remove(Info.Id);
    }

    private static void RunPowerCfg(string arguments)
    {
        var executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "powercfg.exe");
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = executable,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        }) ?? throw new InvalidOperationException("Не удалось запустить powercfg.exe.");

        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30_000))
        {
            try { process.Kill(true); } catch { }
            throw new TimeoutException("powercfg.exe не завершился за 30 секунд.");
        }

        var output = stdout.GetAwaiter().GetResult();
        var error = stderr.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"powercfg завершился с кодом {process.ExitCode}. {output} {error}".Trim());
    }
}
