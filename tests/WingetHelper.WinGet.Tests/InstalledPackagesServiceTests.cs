namespace WingetHelper.WinGet.Tests;

public class InstalledPackagesServiceTests
{
    [Fact]
    public async Task QueriesOnlyTheSelectedSourceAndReportsFailures()
    {
        FakeRunner runner = new(new(1, "", "Source is unavailable"));

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new InstalledPackagesService(runner).GetAsync("winget"));

        Assert.Equal(["list", "--source", "winget", "--accept-source-agreements",
            "--disable-interactivity", "--nowarn"], runner.Arguments);
        Assert.Contains("Source is unavailable", error.Message);
    }

    [Fact]
    public async Task EmptyInstalledListIsNotAnError()
    {
        FakeRunner runner = new(new(unchecked((int)0x8A150014), "", ""));

        var result = await new InstalledPackagesService(runner).GetAsync("msstore");

        Assert.Empty(result.Packages);
        Assert.Empty(result.Warnings);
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
