using Xunit;
using WinOptimizer.Services;

namespace WinOptimizer.Tests;

public sealed class GameDiscoveryServiceTests
{
    [Fact]
    public void StableId_IsDeterministicForSamePlatformAndExecutable()
    {
        var path = Path.Combine(Path.GetTempPath(), "WinOptimizer", "Game", "game.exe");

        var first = GameDiscoveryService.CreateStableId("Steam", path);
        var second = GameDiscoveryService.CreateStableId("Steam", path);

        Assert.Equal(first, second);
        Assert.Equal(24, first.Length);
    }

    [Fact]
    public void StableId_ChangesWhenPlatformOrExecutableChanges()
    {
        var path = Path.Combine(Path.GetTempPath(), "WinOptimizer", "Game", "game.exe");

        var steamId = GameDiscoveryService.CreateStableId("Steam", path);
        var epicId = GameDiscoveryService.CreateStableId("Epic", path);
        var otherGameId = GameDiscoveryService.CreateStableId(
            "Steam", Path.Combine(Path.GetTempPath(), "WinOptimizer", "Other", "game.exe"));

        Assert.NotEqual(steamId, epicId);
        Assert.NotEqual(steamId, otherGameId);
    }
}
