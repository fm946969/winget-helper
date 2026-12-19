using WingetHelper.Core.Catalog;

namespace WingetHelper.Tests;

public class WingetSearchParserTests
{
    [Theory]
    [InlineData("search-7zip.txt", "winget", 13)]
    [InlineData("search-msstore.txt", "msstore", 15)]
    public void ParsesCapturedSearchOutput(string fixture, string source, int expectedCount)
    {
        string output = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));

        CatalogSearchResult result = WingetSearchParser.Parse(output, source);

        Assert.Empty(result.Warnings);
        Assert.Equal(expectedCount, result.Packages.Count);
    }

    [Fact]
    public void ParsesOverflowingNameAndAdjacentIdFromCapturedOutput()
    {
        string output = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "search-7zip.txt"));

        CatalogSearchResult result = WingetSearchParser.Parse(output, "winget");

        CatalogPackage package = Assert.Single(result.Packages, p => p.Id == "Elcomsoft.ArchivePassword");
        Assert.Equal("Advanced Archive Password Recovery", package.Name);
        Assert.Equal("4.66.266.6965", package.Version);
        Assert.Equal("Tag: 7zip", package.Match);
    }

    [Fact]
    public void ParsesSearchResultsIncludingMatchAndSource()
    {
        const string output = """
            Name                               Id                        Version         Match         Source
            --------------------------------------------------------------------------------------------------
            7-Zip                              7zip.7zip                 26.06           Moniker: 7zip winget
            7zip. Zip11 App                    9MTNM25FSDRS              Unknown                       msstore
            """;

        CatalogSearchResult result = WingetSearchParser.Parse(output, "winget");

        Assert.Empty(result.Warnings);
        Assert.Equal(2, result.Packages.Count);
        Assert.Equal(new CatalogPackage("7-Zip", "7zip.7zip", "26.06", "winget", "Moniker: 7zip"),
            result.Packages[0]);
        Assert.Equal(new CatalogPackage("7zip. Zip11 App", "9MTNM25FSDRS", "Unknown", "msstore", null),
            result.Packages[1]);
    }

    [Fact]
    public void ParsesSourceSpecificRowsWithoutSourceColumnAndWithShiftedId()
    {
        const string output = """
            Name                   Id             Version Match
            ---------------------------------------------------
            Microsoft PowerToys    XP89DCGQ3K6VLD Unknown
            Windows Calculator     9WZDNCRFHVN5   Unknown PackageFamilyName: Microsoft.WindowsCalculator_8wekyb3d8bbwe
            """;

        CatalogSearchResult result = WingetSearchParser.Parse(output, "msstore");

        Assert.Empty(result.Warnings);
        Assert.Equal("Microsoft PowerToys", result.Packages[0].Name);
        Assert.Equal("XP89DCGQ3K6VLD", result.Packages[0].Id);
        Assert.Equal("msstore", result.Packages[0].Source);
        Assert.Equal("PackageFamilyName: Microsoft.WindowsCalculator_8wekyb3d8bbwe", result.Packages[1].Match);
    }

    [Fact]
    public void RecognizesEmptyResultAndReportsUnrecognizedOutput()
    {
        CatalogSearchResult empty = WingetSearchParser.Parse("No package found matching input criteria.", "winget");
        CatalogSearchResult invalid = WingetSearchParser.Parse("Unexpected output", "winget");

        Assert.Empty(empty.Packages);
        Assert.Empty(empty.Warnings);
        Assert.Empty(invalid.Packages);
        Assert.Single(invalid.Warnings);
    }

    [Fact]
    public void ReportsMalformedRowsInsteadOfTreatingThemAsPackages()
    {
        const string output = """
            Name             Id             Version Source
            -----------------------------------------------
            Bad row
            """;

        CatalogSearchResult result = WingetSearchParser.Parse(output, "winget");

        Assert.Empty(result.Packages);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void ParsesNonAsciiNamesWithoutRelyingOnCharacterColumnWidth()
    {
        const string output = """
            Name                   Id             Version Source
            -----------------------------------------------------
            示例应用               Example.App    1.0     winget
            """;

        CatalogSearchResult result = WingetSearchParser.Parse(output, "winget");

        Assert.Empty(result.Warnings);
        Assert.Equal("示例应用", Assert.Single(result.Packages).Name);
        Assert.Equal("Example.App", result.Packages[0].Id);
    }
}
