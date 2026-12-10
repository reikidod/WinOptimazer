using System.Text;
using WinOptimizer.Services;
using Xunit;

namespace WinOptimizer.Tests;

public class ProcessRunnerTests
{
    private static string CommandProcessor =>
        Environment.GetEnvironmentVariable("ComSpec")
        ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");

    [Fact]
    public async Task RunAsync_CapturesBothStreamsAndExitCode()
    {
        var result = await ProcessRunner.RunAsync(
            CommandProcessor,
            "/d /c \"echo winoptimizer-stdout & echo winoptimizer-stderr 1>&2 & exit /b 7\"",
            timeoutMs: 5_000,
            outputEncoding: Encoding.UTF8);

        Assert.Equal(7, result.ExitCode);
        Assert.Contains("winoptimizer-stdout", result.StandardOutput, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("winoptimizer-stderr", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RunAsync_KillsProcessTreeWhenTimeoutExpires()
    {
        await Assert.ThrowsAsync<TimeoutException>(() => ProcessRunner.RunAsync(
            CommandProcessor,
            "/d /c \"ping -n 10 127.0.0.1 > nul\"",
            timeoutMs: 150,
            outputEncoding: Encoding.UTF8));
    }

    [Fact]
    public async Task RunAsync_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.CancelAfter(150);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessRunner.RunAsync(
            CommandProcessor,
            "/d /c \"ping -n 10 127.0.0.1 > nul\"",
            timeoutMs: 5_000,
            outputEncoding: Encoding.UTF8,
            cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task RunAsync_RejectsInvalidTimeout()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ProcessRunner.RunAsync(
            CommandProcessor, "/d /c exit 0", timeoutMs: 0));
    }
}
