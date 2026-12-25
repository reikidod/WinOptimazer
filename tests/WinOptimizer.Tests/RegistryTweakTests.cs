using Microsoft.Win32;
using WinOptimizer.Tweaks;
using Xunit;

namespace WinOptimizer.Tests;

public sealed class RegistryTweakTransactionalRevertTests
{
    [Fact]
    public void Revert_WhenLaterEntryFails_RestoresAlreadyProcessedEntriesToPreRevertState()
    {
        var subKey = $@"Software\WinOptimizer.Tests\RegistryTweak\{Guid.NewGuid():N}";
        var backupPath = Path.Combine(Path.GetTempPath(), $"WinOptimizer-{Guid.NewGuid():N}.json");
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);

        try
        {
            using (var key = hive.CreateSubKey(subKey, writable: true))
            {
                Assert.NotNull(key);
                key!.SetValue("First", 1, RegistryValueKind.DWord);
                key.SetValue("Second", 2, RegistryValueKind.DWord);
            }

            var first = new RegistryEntry(RegistryHive.CurrentUser, subKey, "First",
                RegistryValueKind.DWord, 10, DefaultValue: 1);
            var second = new RegistryEntry(RegistryHive.CurrentUser, subKey, "Second",
                RegistryValueKind.DWord, 20, DefaultValue: 2);
            var info = new TweakInfo("registry-rollback-test", "Test", "Test",
                EvidenceLevel.Reasoned, "Unit test", RequiresReboot: false);
            var backup = new BackupStore(backupPath);
            var tweak = new RegistryTweak(info, new[] { first, second }, backup);

            tweak.Apply();

            // Имитируем повреждённую запись второго параметра: первый уже успеет восстановиться,
            // а второй выбросит исключение при декодировании исходного значения.
            backup.Save(info.Id, new[]
            {
                new SavedValue(first.FullKey, first.Name, RegistryValueKind.DWord.ToString(), "1", Existed: true),
                new SavedValue(second.FullKey, second.Name, "Binary", "AA==", Existed: true),
            });

            Assert.Throws<NotSupportedException>(() => tweak.Revert());

            using var verify = hive.OpenSubKey(subKey, writable: false);
            Assert.NotNull(verify);
            Assert.Equal(10, verify!.GetValue("First"));
            Assert.Equal(20, verify.GetValue("Second"));
            Assert.NotNull(backup.Get(info.Id));
        }
        finally
        {
            hive.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
            if (File.Exists(backupPath)) File.Delete(backupPath);
            if (File.Exists(backupPath + ".tmp")) File.Delete(backupPath + ".tmp");
        }
    }

    [Fact]
    public void Revert_WhenValueAlreadyMatchesAndNoBackupExists_PreservesPreExistingValue()
    {
        var subKey = $@"Software\\WinOptimizer.Tests\\RegistryTweak\\{Guid.NewGuid():N}";
        var backupPath = Path.Combine(Path.GetTempPath(), $"WinOptimizer-{Guid.NewGuid():N}.json");
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);

        try
        {
            using (var key = hive.CreateSubKey(subKey, writable: true))
            {
                Assert.NotNull(key);
                key!.SetValue("Enabled", 0, RegistryValueKind.DWord);
            }

            var entry = new RegistryEntry(RegistryHive.CurrentUser, subKey, "Enabled",
                RegistryValueKind.DWord, TweakValue: 0, DefaultValue: 1);
            var info = new TweakInfo("pre-existing-value-test", "Test", "Test",
                EvidenceLevel.Reasoned, "Unit test", RequiresReboot: false);
            var tweak = new RegistryTweak(info, new[] { entry }, new BackupStore(backupPath));

            tweak.Apply();
            Assert.True(tweak.IsApplied());

            tweak.Revert();

            using var verify = hive.OpenSubKey(subKey, writable: false);
            Assert.NotNull(verify);
            Assert.Equal(0, verify!.GetValue("Enabled"));
        }
        finally
        {
            hive.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
            if (File.Exists(backupPath)) File.Delete(backupPath);
            if (File.Exists(backupPath + ".tmp")) File.Delete(backupPath + ".tmp");
        }
    }
}
