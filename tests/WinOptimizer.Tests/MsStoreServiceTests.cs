using WinOptimizer.Services;
using Xunit;

namespace WinOptimizer.Tests;

public sealed class MsStoreServiceTests
{
    [Fact]
    public void IsInstalledListOutput_ReturnsTrueForExactPackageIdColumn()
    {
        const string output = """
            Name                         Id                       Version Source
            ----------------------------------------------------------------------
            Spotify                      9NCBCSZSJRSB              1.2.3   msstore
            """;

        Assert.True(MsStoreService.IsInstalledListOutput(output, "9NCBCSZSJRSB"));
    }

    [Fact]
    public void IsInstalledListOutput_IsCaseInsensitiveForPackageId()
    {
        const string output = """
            Name       Id           Version Source
            ---------------------------------------
            App        abcdef123456 1.0     msstore
            """;

        Assert.True(MsStoreService.IsInstalledListOutput(output, "ABCDEF123456"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("No installed package found matching input criteria.")]
    [InlineData("The search term was found in the Microsoft Store catalogue.")]
    public void IsInstalledListOutput_ReturnsFalseWhenPackageIsNotListed(string output)
    {
        Assert.False(MsStoreService.IsInstalledListOutput(output, "9NCBCSZSJRSB"));
    }

    [Theory]
    [InlineData("9NCBCSZSJRSB")]
    [InlineData("XP9KHM4BK9FZ7Q")]
    public void IsStoreProductId_AcceptsMicrosoftStoreProductIds(string id)
    {
        Assert.True(MsStoreService.IsStoreProductId(id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Microsoft.PowerToys")]
    [InlineData("store id with spaces")]
    public void IsStoreProductId_RejectsNonStoreIds(string id)
    {
        Assert.False(MsStoreService.IsStoreProductId(id));
    }
}
