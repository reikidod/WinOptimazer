using WinOptimizer.Infrastructure;

namespace WinOptimizer.Services;

/// <summary>
/// Автозапуск приложения вместе с Windows. Приложению нужны права администратора, а запись в Run их не даёт без окна UAC,
/// поэтому используется задача планировщика с наивысшими правами при входе в систему.
/// </summary>
public static class AutostartService
{
    public const string TaskName = "WinOptimizer";

    internal static string BuildCreateArguments(string exePath) =>
        $"/create /tn \"{TaskName}\" /tr \"\\\"{exePath}\\\"\" /sc onlogon /rl highest /delay 0000:20 /f";

    public static bool IsEnabled()
    {
        try
        {
            return ProcessRunner.Run("schtasks.exe", $"/query /tn \"{TaskName}\"").ExitCode == 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Не удалось проверить автозапуск", ex);
            return false;
        }
    }

    public static async Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await ProcessRunner.RunAsync(
                "schtasks.exe", $"/query /tn \"{TaskName}\"",
                timeoutMs: 15_000, cancellationToken: cancellationToken).ConfigureAwait(false);
            return result.ExitCode == 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Не удалось проверить автозапуск", ex);
            return false;
        }
    }

    /// <summary>Асинхронно включает или выключает автозапуск без блокировки UI-потока.</summary>
    public static async Task<(bool Ok, string Error)> SetAsync(
        bool enable, CancellationToken cancellationToken = default)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (enable && string.IsNullOrEmpty(exe))
                return (false, "Не удалось определить путь к программе.");

            var arguments = enable
                ? BuildCreateArguments(exe!)
                : $"/delete /tn \"{TaskName}\" /f";

            var result = await ProcessRunner.RunAsync(
                "schtasks.exe", arguments,
                timeoutMs: 20_000, cancellationToken: cancellationToken).ConfigureAwait(false);

            if (result.ExitCode == 0)
                return (true, "");

            // Удалять нечего — для выключения это успех.
            if (!enable && !await IsEnabledAsync(cancellationToken).ConfigureAwait(false))
                return (true, "");

            var error = string.IsNullOrWhiteSpace(result.StandardError)
                ? $"schtasks вернул код {result.ExitCode}"
                : result.StandardError.Trim();
            return (false, error);
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Автозапуск: ошибка планировщика", ex);
            return (false, ex.Message);
        }
    }

    /// <summary>Включает или выключает автозапуск. Возвращает false и текст ошибки при неудаче.</summary>
    public static bool Set(bool enable, out string error)
    {
        error = "";
        try
        {
            var exe = Environment.ProcessPath;
            if (enable && string.IsNullOrEmpty(exe))
            {
                error = "Не удалось определить путь к программе.";
                return false;
            }

            var result = enable
                ? ProcessRunner.Run("schtasks.exe", BuildCreateArguments(exe!))
                : ProcessRunner.Run("schtasks.exe", $"/delete /tn \"{TaskName}\" /f");

            if (result.ExitCode == 0) return true;

            // Удалять нечего — для выключения это успех.
            if (!enable && !IsEnabled()) return true;

            error = string.IsNullOrWhiteSpace(result.StandardError) ? $"schtasks вернул код {result.ExitCode}" : result.StandardError.Trim();
            return false;
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Автозапуск: ошибка планировщика", ex);
            error = ex.Message;
            return false;
        }
    }
}
