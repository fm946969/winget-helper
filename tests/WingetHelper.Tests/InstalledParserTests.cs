using WingetHelper.Core.Catalog;

namespace WingetHelper.Tests;

public class InstalledParserTests
{
    [Fact]
    public void ParsesInstalledIdsAndVersionsIncludingAvailableAndBoundedVersions()
    {
        string output = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "list-all.txt"));
        CatalogSearchResult result = WingetSearchParser.Parse(output, "winget");

        Assert.Empty(result.Warnings);
        Assert.Equal(68, result.Packages.Count);
        Assert.Equal("2.56.1.2", Assert.Single(result.Packages, p => p.Id == "Git.Git").Version);
        Assert.Equal("> 4.0.3.65535", Assert.Single(result.Packages, p => p.Id == "Unity.UnityHub").Version);
        Assert.Equal("14.52.37029.0", Assert.Single(result.Packages, p => p.Id == "Microsoft.VCRedist.2015+.x64").Version);
    }
}
