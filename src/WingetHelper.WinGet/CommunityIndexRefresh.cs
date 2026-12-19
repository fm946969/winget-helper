namespace WingetHelper.WinGet;

public sealed class CommunityIndexRefresh(IWingetRunner runner)
{
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        WingetProcessResult result = await runner.RunAsync(
            ["source", "update", "--name", "winget", "--disable-interactivity"], cancellationToken)
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"WinGet source update failed (0x{unchecked((uint)result.ExitCode):X8}): " +
                $"{result.StandardError.Trim()} {result.StandardOutput.Trim()}".Trim());
        }
    }
}
