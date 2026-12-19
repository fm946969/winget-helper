using WingetHelper.Core.Catalog;

namespace WingetHelper.WinGet;

public sealed class InstalledPackagesService(IWingetRunner runner)
{
    public async Task<CatalogSearchResult> GetAsync(string source, CancellationToken cancellationToken = default)
    {
        if (source is not ("winget" or "msstore"))
        {
            throw new ArgumentException("Source must be winget or msstore.", nameof(source));
        }
        WingetProcessResult result = await runner.RunAsync(
            ["list", "--source", source, "--accept-source-agreements", "--disable-interactivity", "--nowarn"],
            cancellationToken).ConfigureAwait(false);
        if (result.ExitCode == unchecked((int)0x8A150014))
        {
            return new([], []);
        }
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Installed package check failed (0x{unchecked((uint)result.ExitCode):X8}): " +
                $"{result.StandardError.Trim()} {result.StandardOutput.Trim()}".Trim());
        }
        return WingetSearchParser.Parse(result.StandardOutput, source);
    }
}
