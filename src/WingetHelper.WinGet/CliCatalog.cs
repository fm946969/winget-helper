using WingetHelper.Core.Catalog;

namespace WingetHelper.WinGet;

public sealed class CliCatalog(IWingetRunner runner) : IPackageCatalog
{
    private const int NoApplicationsFound = unchecked((int)0x8A150014);

    public async Task<CatalogSearchResult> SearchAsync(
        string query,
        string source,
        bool exact,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (source is not ("winget" or "msstore"))
        {
            throw new ArgumentException("Source must be winget or msstore.", nameof(source));
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 1000);

        List<string> arguments = ["search", exact ? "--id" : "--query", query];
        if (exact)
        {
            arguments.Add("--exact");
        }
        arguments.AddRange(["--source", source, "--count", limit.ToString(
            System.Globalization.CultureInfo.InvariantCulture),
            "--accept-source-agreements", "--disable-interactivity", "--nowarn"]);

        WingetProcessResult result = await runner.RunAsync(arguments, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode == NoApplicationsFound)
        {
            return new([], []);
        }
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"winget search failed with exit code 0x{unchecked((uint)result.ExitCode):X8}: " +
                $"{result.StandardError.Trim()} {result.StandardOutput.Trim()}".Trim());
        }

        return WingetSearchParser.Parse(result.StandardOutput, source);
    }
}
