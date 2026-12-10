using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WinOptimizer.Services;

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

internal static class ProcessRunner
{
    [DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();

    /// <summary>
    /// Кодировка консольного вывода системных утилит (powercfg, netsh…): на русской Windows это OEM 866, а не UTF-8.
    /// Без неё русские названия (например схем питания) приходят как «кракозябры».
    /// </summary>
    internal static Encoding OemEncoding { get; } = CreateOemEncoding();

    private static Encoding CreateOemEncoding()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding((int)GetOEMCP());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or DllNotFoundException or EntryPointNotFoundException)
        {
            return Encoding.UTF8;
        }
    }

    /// <summary>
    /// Асинхронно запускает консольную утилиту. Поддерживает отмену и жёсткий тайм-аут;
    /// при остановке завершает всё дерево дочерних процессов и дочитывает перенаправленные потоки.
    /// </summary>
    public static async Task<ProcessResult> RunAsync(
        string fileName,
        string arguments,
        int timeoutMs = 15_000,
        Encoding? outputEncoding = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        if (timeoutMs <= 0)
            throw new ArgumentOutOfRangeException(nameof(timeoutMs), "Тайм-аут должен быть больше нуля.");

        cancellationToken.ThrowIfCancellationRequested();

        var encoding = outputEncoding ?? OemEncoding;
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Не удалось запустить {fileName}.");

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        using var timeoutCts = new CancellationTokenSource(timeoutMs);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Процесс успел завершиться сам.
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Не маскируем исходную отмену/тайм-аут ошибкой завершения процесса.
            }

            try
            {
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (InvalidOperationException)
            {
                // Процесс уже завершён или закрыт.
            }

            await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException(cancellationToken);

            throw new TimeoutException(
                $"{Path.GetFileName(fileName)} не ответил за {timeoutMs / 1000.0:0.##} с.");
        }

        await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
        return new ProcessResult(
            process.ExitCode,
            await stdoutTask.ConfigureAwait(false),
            await stderrTask.ConfigureAwait(false));
    }

    /// <summary>
    /// Запускает консольную утилиту без окна и ждёт завершения. Вызывать не из UI-потока.
    /// <paramref name="outputEncoding"/> — кодировка вывода утилиты; null — OEM-кодовая страница системы.
    /// </summary>
    public static ProcessResult Run(string fileName, string arguments, int timeoutMs = 15_000, Encoding? outputEncoding = null)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        // Консольные утилиты пишут в OEM-кодировке; UTF-8 по умолчанию даёт «кракозябры» на русской Windows.
        var encoding = outputEncoding ?? OemEncoding;
        startInfo.StandardOutputEncoding = encoding;
        startInfo.StandardErrorEncoding = encoding;

        using var process = Process.Start(startInfo)
                            ?? throw new InvalidOperationException($"Не удалось запустить {fileName}.");

        // Потоки читаются параллельно с ожиданием, иначе переполнение буфера блокирует процесс.
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(timeoutMs))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Процесс успел завершиться сам.
            }

            throw new TimeoutException($"{Path.GetFileName(fileName)} не ответил за {timeoutMs / 1000} с.");
        }

        process.WaitForExit(); // дожидаемся дочитывания асинхронных потоков
        return new ProcessResult(process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }
}
