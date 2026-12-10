using WinOptimizer.Services;
using Xunit;

namespace WinOptimizer.Tests;

public sealed class CleanupServiceTests
{
    [Fact]
    public void Constructor_RejectsDriveRoot()
    {
        var driveRoot = Path.GetPathRoot(Environment.SystemDirectory)!;
        Assert.Throws<ArgumentException>(() => new CleanupService([driveRoot]));
    }

    [Fact]
    public async Task ScanAsync_ReportsProgressAndDoesNotDeleteCandidates()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var oldOne = CreateFile(root, "old-one.tmp", 128, DateTime.UtcNow.AddDays(-2));
            var oldTwo = CreateFile(root, "old-two.tmp", 256, DateTime.UtcNow.AddDays(-2));
            var fresh = CreateFile(root, "fresh.tmp", 64, DateTime.UtcNow);

            var reports = new List<CleanupProgress>();
            var progress = new InlineProgress<CleanupProgress>(reports.Add);
            var service = new CleanupService([root], TimeSpan.FromHours(24));

            var result = await service.ScanAsync(progress);

            Assert.Equal(2, result.Files);
            Assert.Equal(1, result.Skipped);
            Assert.Equal(384, result.Bytes);
            Assert.True(File.Exists(oldOne));
            Assert.True(File.Exists(oldTwo));
            Assert.True(File.Exists(fresh));
            Assert.NotEmpty(reports);
            Assert.Equal(3, reports[^1].Scanned);
            Assert.Equal(2, reports[^1].Eligible);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CleanAsync_DeletesOnlyFilesOlderThanTheConfiguredAge()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var oldFile = CreateFile(root, "old.tmp", 512, DateTime.UtcNow.AddDays(-3));
            var freshFile = CreateFile(root, "fresh.tmp", 128, DateTime.UtcNow);
            var service = new CleanupService([root], TimeSpan.FromHours(24));

            var result = await service.CleanAsync();

            Assert.Equal(1, result.Files);
            Assert.Equal(1, result.Skipped);
            Assert.Equal(512, result.Bytes);
            Assert.False(File.Exists(oldFile));
            Assert.True(File.Exists(freshFile));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ScanAsync_CanBeCanceledFromProgressCallbackDuringEnumeration()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            for (var index = 0; index < 96; index++)
                CreateFile(root, $"old-{index:D3}.tmp", 8, DateTime.UtcNow.AddDays(-2));

            using var cancellation = new CancellationTokenSource();
            var lastScanned = 0;
            var progress = new InlineProgress<CleanupProgress>(value =>
            {
                lastScanned = value.Scanned;
                if (value.Scanned >= 32)
                    cancellation.Cancel();
            });
            var service = new CleanupService([root], TimeSpan.FromHours(24));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => service.ScanAsync(progress, cancellation.Token));

            Assert.Equal(32, lastScanned);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ScanAsync_PropagatesCancellation()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var service = new CleanupService([root]);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => service.ScanAsync(cancellationToken: cancellation.Token));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "WinOptimizer-CleanupTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string CreateFile(string root, string name, int size, DateTime lastWriteUtc)
    {
        var path = Path.Combine(root, name);
        File.WriteAllBytes(path, new byte[size]);
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
        return path;
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
