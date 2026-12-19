using WingetHelper.Core.Catalog;

namespace WingetHelper.WinGet.Tests;

public class SourceCatalogTests
{
    [Theory]
    [InlineData("winget", true)]
    [InlineData("msstore", false)]
    public async Task RoutesSearchToTheSelectedSource(string source, bool isCommunity)
    {
        FakeCatalog community = new();
        FakeCatalog store = new();
        SourceCatalog catalog = new(community, store);

        await catalog.SearchAsync("example", source, true, 20);

        Assert.Equal(isCommunity, community.Called);
        Assert.Equal(!isCommunity, store.Called);
    }

    [Fact]
    public void RejectsUnknownSource()
    {
        SourceCatalog catalog = new(new FakeCatalog(), new FakeCatalog());
        Assert.Throws<ArgumentException>(() => { _ = catalog.SearchAsync("example", "other", false, 10); });
    }

    [Fact]
    public async Task RefreshRunsOnlyRequestedWinGetSourceAndReportsFailures()
    {
        FakeRunner runner = new(new(1, "", "update failed"));
        CommunityIndexRefresh refresh = new(runner);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => refresh.RefreshAsync());

        Assert.Equal(["source", "update", "--name", "winget", "--disable-interactivity"], runner.Arguments);
        Assert.Contains("update failed", error.Message);
    }

    private sealed class FakeCatalog : IPackageCatalog
    {
        public bool Called { get; private set; }

        public Task<CatalogSearchResult> SearchAsync(string query, string source, bool exact, int limit,
            CancellationToken cancellationToken = default)
        {
            Called = true;
            return Task.FromResult(new CatalogSearchResult([], []));
        }
    }

    private sealed class FakeRunner(WingetProcessResult result) : IWingetRunner
    {
        public IReadOnlyList<string>? Arguments { get; private set; }

        public Task<WingetProcessResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Arguments = arguments;
            return Task.FromResult(result);
        }
    }
}
