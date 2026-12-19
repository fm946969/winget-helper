using WingetHelper.WinGet;

namespace WingetHelper.WinGet.Tests;

public class CliCatalogTests
{
    [Fact]
    public async Task ExactSearchPassesTheQueryAsOneArgument()
    {
        FakeRunner runner = new(new(0, "No package found matching input criteria.", ""));
        CliCatalog catalog = new(runner);

        await catalog.SearchAsync("Example.App", "winget", true, 20);

        Assert.Equal(
            ["search", "--id", "Example.App", "--exact", "--source", "winget", "--count", "20",
             "--accept-source-agreements", "--disable-interactivity", "--nowarn"],
            runner.Arguments);
    }

    [Fact]
    public async Task NoApplicationsFoundExitCodeIsAnEmptyResult()
    {
        FakeRunner runner = new(new(unchecked((int)0x8A150014), "No package found matching input criteria.", ""));
        CliCatalog catalog = new(runner);

        var result = await catalog.SearchAsync("missing", "winget", false, 100);

        Assert.Empty(result.Packages);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task OtherFailuresAreReported()
    {
        FakeRunner runner = new(new(42, "", "source unavailable"));
        CliCatalog catalog = new(runner);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => catalog.SearchAsync("example", "winget", false, 100));

        Assert.Contains("0x0000002A", error.Message);
        Assert.Contains("source unavailable", error.Message);
    }

    [Fact]
    public async Task InvalidSourceAndLimitAreRejectedBeforeRunningWinget()
    {
        FakeRunner runner = new(new(0, "", ""));
        CliCatalog catalog = new(runner);

        await Assert.ThrowsAsync<ArgumentException>(() => catalog.SearchAsync("example", "unknown", false, 100));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => catalog.SearchAsync("example", "winget", false, 1001));
        Assert.Null(runner.Arguments);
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
