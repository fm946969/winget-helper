using System.Diagnostics;
using System.Text;

namespace WingetHelper.WinGet;

public sealed record WingetProcessResult(int ExitCode, string StandardOutput, string StandardError);

public interface IWingetRunner
{
    Task<WingetProcessResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

public interface IStreamingWingetRunner : IWingetRunner
{
    Task<WingetProcessResult> RunStreamingAsync(IReadOnlyList<string> arguments,
        Action<string, bool> output, CancellationToken cancellationToken);
}

public sealed class WingetProcessRunner(string executablePath = "winget.exe") : IStreamingWingetRunner
{
    public Task<WingetProcessResult> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken) => RunStreamingAsync(arguments, (_, _) => { }, cancellationToken);

    public async Task<WingetProcessResult> RunStreamingAsync(
        IReadOnlyList<string> arguments,
        Action<string, bool> output,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ProcessStartInfo startInfo = new(executablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start winget.");
        Exception? outputFailure = null;
        void Report(string line, bool isError)
        {
            if (Volatile.Read(ref outputFailure) is not null)
            {
                return;
            }
            try
            {
                output(line, isError);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Drain both streams even if logging fails, so a full pipe cannot stall WinGet.
                Interlocked.CompareExchange(ref outputFailure, error, null);
            }
        }
        Task<string> stdout = ReadOutputAsync(process.StandardOutput, false);
        Task<string> stderr = ReadOutputAsync(process.StandardError, true);
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
            }
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            throw;
        }

        string standardOutput = await stdout.ConfigureAwait(false);
        string standardError = await stderr.ConfigureAwait(false);
        if (outputFailure is not null)
        {
            throw new IOException("Install output could not be logged. Check installed state before retrying.", outputFailure);
        }
        return new(process.ExitCode, standardOutput, standardError);

        async Task<string> ReadOutputAsync(StreamReader reader, bool isError)
        {
            StringBuilder captured = new();
            StringBuilder line = new();
            char[] buffer = new char[1024];
            int count;
            while ((count = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
            {
                captured.Append(buffer, 0, count);
                for (int i = 0; i < count; i++)
                {
                    if (buffer[i] is '\r' or '\n' || line.Length >= 8192)
                    {
                        if (line.Length > 0)
                        {
                            Report(line.ToString(), isError);
                            line.Clear();
                        }
                    }
                    if (buffer[i] is not ('\r' or '\n'))
                    {
                        line.Append(buffer[i]);
                    }
                }
            }
            if (line.Length > 0)
            {
                Report(line.ToString(), isError);
            }
            return captured.ToString();
        }
    }
}
