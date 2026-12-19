using WingetHelper.Core.Catalog;
using WingetHelper.Core.Installation;

namespace WingetHelper.WinGet.Tests;

public class CliInstallerTests
{
    [Theory]
    [InlineData("50%", 50d)]
    [InlineData("512 KB / 1 MB", 50d)]
    [InlineData("1.5 MB / 3 MB", 50d)]
    [InlineData("Starting package install...", null)]
    public void ParsesOnlyReportedProgress(string text, double? expected)
    {
        Assert.Equal(expected, CliInstaller.ParseProgress(text).Percent);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(unchecked((int)0x8A150061), true)]
    [InlineData(unchecked((int)0x8A15010D), true)]
    [InlineData(unchecked((int)0x8A150109), true)]
    [InlineData(unchecked((int)0x8A150019), false)]
    [InlineData(unchecked((int)0x8A15002B), false)]
    public async Task UsesExactInstallOnlyArgumentsAndWritesAnAttemptLog(int exitCode, bool succeeded)
    {
        string logPath = Path.Combine(Path.GetTempPath(), $"WingetHelper-attempt-{Guid.NewGuid():N}.log");
        try
        {
            FakeRunner runner = new(exitCode);
            CliInstaller installer = new(runner);
            InstallResult result = await installer.InstallAsync(
                new CatalogPackage("Example", "Example.App", "1.0", "winget", null), logPath,
                new Progress<InstallProgress>(), CancellationToken.None);

            Assert.Equal(succeeded, result.Succeeded);
            Assert.Equal(["install", "--id", "Example.App", "--exact", "--source", "winget",
                "--silent", "--no-upgrade", "--accept-package-agreements",
                "--accept-source-agreements", "--disable-interactivity"], runner.Arguments);
            string log = await File.ReadAllTextAsync(logPath);
            Assert.Contains("OUT Downloading 50%", log);
            Assert.Contains($"0x{unchecked((uint)exitCode):X8}", log);
        }
        finally
        {
            File.Delete(logPath);
        }
    }

    private sealed class FakeRunner(int exitCode) : IStreamingWingetRunner
    {
        public IReadOnlyList<string>? Arguments { get; private set; }
        public Task<WingetProcessResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Streaming output is required.");
        public Task<WingetProcessResult> RunStreamingAsync(IReadOnlyList<string> arguments,
            Action<string, bool> output, CancellationToken cancellationToken)
        {
            Arguments = arguments;
            output("Downloading 50%", false);
            return Task.FromResult(new WingetProcessResult(exitCode, "Last output", ""));
        }
    }
}
