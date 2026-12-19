using System.Globalization;
using System.Text.RegularExpressions;
using WingetHelper.Core.Catalog;
using WingetHelper.Core.Installation;

namespace WingetHelper.WinGet;

public sealed partial class CliInstaller(IStreamingWingetRunner runner) : IPackageInstaller
{
    public async Task<InstallResult> InstallAsync(CatalogPackage package, string logPath,
        IProgress<InstallProgress> progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(logPath))!);
        using StreamWriter log = new(logPath, append: false) { AutoFlush = true };
        object outputGate = new();
        log.WriteLine($"{DateTimeOffset.Now:O} Install {package.Id} from {package.Source}");
        using CancellationTokenSource timeout = new(TimeSpan.FromHours(1));
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeout.Token);
        try
        {
            WingetProcessResult result = await runner.RunStreamingAsync(
                ["install", "--id", package.Id, "--exact", "--source", package.Source,
                 "--silent", "--no-upgrade", "--accept-package-agreements",
                 "--accept-source-agreements", "--disable-interactivity"],
                (line, isError) =>
                {
                    lock (outputGate)
                    {
                        log.WriteLine($"{(isError ? "ERR" : "OUT")} {line}");
                        string clean = Ansi().Replace(line, "").Trim();
                        if (clean.Length > 1)
                        {
                            progress.Report(ParseProgress(clean));
                        }
                    }
                }, linked.Token).ConfigureAwait(false);
            log.WriteLine($"Exit code: 0x{unchecked((uint)result.ExitCode):X8}");
            return result.ExitCode switch
            {
                0 => new(true, "Installed"),
                unchecked((int)0x8A150061) or unchecked((int)0x8A15010D) => new(true, "Already installed"),
                unchecked((int)0x8A150109) => new(true, "Installed; restart required"),
                unchecked((int)0x8A150019) => new(false, "Administrator privileges are required. Restart WingetHelper as administrator to retry."),
                _ => new(false, $"Failed (0x{unchecked((uint)result.ExitCode):X8}). " +
                    string.Join(Environment.NewLine, $"{result.StandardError}\n{result.StandardOutput}"
                        .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).TakeLast(10)))
            };
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            log.WriteLine("Timed out after 60 minutes.");
            return new(false, "Timed out after 60 minutes. Check the log and installed state before retrying.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            log.WriteLine("Canceled by user; installed state may be uncertain.");
            throw;
        }
    }

    public static InstallProgress ParseProgress(string line)
    {
        Match percent = Percent().Match(line);
        if (percent.Success && double.TryParse(percent.Groups[1].Value, CultureInfo.InvariantCulture, out double value))
        {
            return new(line, Math.Clamp(value, 0, 100));
        }
        Match bytes = DownloadSize().Match(line);
        if (bytes.Success)
        {
            double current = double.Parse(bytes.Groups[1].Value, CultureInfo.InvariantCulture) * Unit(bytes.Groups[2].Value);
            double total = double.Parse(bytes.Groups[3].Value, CultureInfo.InvariantCulture) * Unit(bytes.Groups[4].Value);
            if (total > 0)
            {
                return new($"Downloading: {line}", Math.Clamp(current / total * 100, 0, 100));
            }
        }
        return new(line);
    }

    private static double Unit(string unit) => unit.ToUpperInvariant() switch
    {
        "KB" => 1024, "MB" => 1024 * 1024, "GB" => 1024d * 1024 * 1024, _ => 1
    };

    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")]
    private static partial Regex Ansi();
    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*%")]
    private static partial Regex Percent();
    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*(GB|MB|KB|B)\s*/\s*(\d+(?:\.\d+)?)\s*(GB|MB|KB|B)", RegexOptions.IgnoreCase)]
    private static partial Regex DownloadSize();
}
