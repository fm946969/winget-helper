namespace WingetHelper.WinGet.Tests;

public class WingetProcessRunnerTests
{
    [Fact]
    public async Task CapturesBothOutputStreamsAndExitCode()
    {
        WingetProcessRunner runner = new("cmd.exe");

        WingetProcessResult result = await runner.RunAsync(
            ["/c", "echo stdout & echo stderr 1>&2 & exit /b 7"], CancellationToken.None);

        Assert.Equal(7, result.ExitCode);
        Assert.Contains("stdout", result.StandardOutput);
        Assert.Contains("stderr", result.StandardError);
    }

    [Fact]
    public async Task CancellationTerminatesTheStartedProcess()
    {
        string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        WingetProcessRunner runner = new(powershell);
        using CancellationTokenSource cancellation = new(TimeSpan.FromSeconds(1));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            runner.RunAsync(["-NoProfile", "-NonInteractive", "-Command", "Start-Sleep -Seconds 30"],
                cancellation.Token));
    }
}
