namespace WingetHelper.WinGet.Tests;

public class StreamingOutputTests
{
    [Fact]
    public async Task LoggingFailureStillDrainsTheProcessAndIsReported()
    {
        WingetProcessRunner runner = new("cmd.exe");
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(15));

        IOException error = await Assert.ThrowsAsync<IOException>(() => runner.RunStreamingAsync(
            ["/c", "for /L %i in (1,1,10000) do @echo output that must be drained even when logging fails"],
            (_, _) => throw new IOException("Disk full"), timeout.Token));

        Assert.Contains("could not be logged", error.Message);
        Assert.Equal("Disk full", error.InnerException!.Message);
    }

    [Fact]
    public async Task ReportsCarriageReturnUpdatesBeforeProcessExits()
    {
        string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        WingetProcessRunner runner = new(powershell);
        TaskCompletionSource<string> firstLine = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource cancellation = new(TimeSpan.FromSeconds(15));
        Task<WingetProcessResult> run = runner.RunStreamingAsync(
            ["-NoProfile", "-NonInteractive", "-Command",
             "[Console]::Write(\"Downloading 25%`r\"); [Console]::Out.Flush(); Start-Sleep -Seconds 30"],
            (line, _) => firstLine.TrySetResult(line), cancellation.Token);
        try
        {
            Assert.Equal("Downloading 25%", await firstLine.Task.WaitAsync(cancellation.Token));
            Assert.False(run.IsCompleted);
        }
        finally
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        }
    }
}
