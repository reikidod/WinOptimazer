using WinOptimizer.Tweaks;
using WinOptimizer.ViewModels;
using Xunit;

namespace WinOptimizer.Tests;

public sealed class TweakRiskTests
{
    [Theory]
    [InlineData(TweakRisk.Low, "Низкий риск")]
    [InlineData(TweakRisk.Moderate, "Средний риск")]
    [InlineData(TweakRisk.High, "Высокий риск")]
    public void ViewModel_ExposesRiskSeparatelyFromEvidence(TweakRisk risk, string expectedLabel)
    {
        var info = new TweakInfo(
            "test-risk", "Тестовый твик", "Описание", EvidenceLevel.Reasoned,
            "Есть техническое обоснование", RequiresReboot: false)
        {
            Risk = risk,
            CompatibilityNote = "Только Windows 11."
        };
        var viewModel = new TweakViewModel(new StubTweak(info));

        Assert.Equal(risk, viewModel.Risk);
        Assert.Equal(expectedLabel, viewModel.RiskLabel);
        Assert.Contains("Риск применения", viewModel.HelpTip);
        Assert.Contains("Совместимость: Только Windows 11.", viewModel.HelpTip);
        Assert.Contains("Насколько помогает: Только обоснование", viewModel.HelpTip);
    }

    [Fact]
    public void TweakInfo_DefaultsToConservativeModerateRisk()
    {
        var info = new TweakInfo(
            "default-risk", "Тест", "Описание", EvidenceLevel.NoData,
            "Нет замеров", RequiresReboot: false);

        Assert.Equal(TweakRisk.Moderate, info.Risk);
    }

    [Fact]
    public void CatalogMarksSecurityDisablingTweaksAsHighRisk()
    {
        var path = Path.Combine(Path.GetTempPath(), "WinOptimizer-TweakRisk-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var catalog = TweakCatalog.Create(new BackupStore(path)).ToDictionary(tweak => tweak.Info.Id);

            Assert.Equal(TweakRisk.High, catalog["vbs-off"].Info.Risk);
            Assert.Equal(TweakRisk.High, catalog["hvci-off"].Info.Risk);
            Assert.Equal(TweakRisk.High, catalog["windows-update-disable"].Info.Risk);
            Assert.Equal(TweakRisk.High, catalog["firewall-disable-all-profiles"].Info.Risk);
            Assert.Equal(TweakRisk.High, catalog["firewall-disable-public"].Info.Risk);
            Assert.Equal(TweakRisk.High, catalog["spectre-meltdown-off"].Info.Risk);
            Assert.Contains("Windows 11", catalog["taskbar-endtask"].Info.CompatibilityNote);
            Assert.Contains("Windows 10", catalog["news-interests-off"].Info.CompatibilityNote);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private sealed class StubTweak(TweakInfo info) : ITweak
    {
        public TweakInfo Info { get; } = info;
        public bool RequiresRestorePoint => false;
        public bool IsApplied() => false;
        public void Apply() { }
        public void Revert() { }
    }
}
