using WingetHelper.Core.Catalog;

namespace WingetHelper.Core.Installation;

public enum InstallState { Ready, Queued, Running, Succeeded, Failed, Canceled, Interrupted }

public sealed record InstallProgress(string Message, double? Percent = null);
public sealed record InstallResult(bool Succeeded, string Message);
public sealed record SavedInstall(CatalogPackage Package, InstallState State, string Message, string? LogPath);
public sealed record SavedQueue(int SchemaVersion, IReadOnlyList<SavedInstall> Items);

public interface IPackageInstaller
{
    Task<InstallResult> InstallAsync(CatalogPackage package, string logPath,
        IProgress<InstallProgress> progress, CancellationToken cancellationToken);
}

public interface IQueueRepository
{
    Task<SavedQueue> LoadAsync();
    Task SaveAsync(SavedQueue queue);
}

public sealed class JsonQueueRepository(string path) : IQueueRepository
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private static readonly System.Text.Json.JsonSerializerOptions Options = new() { WriteIndented = true };

    public async Task<SavedQueue> LoadAsync()
    {
        if (!File.Exists(path))
        {
            return new(1, []);
        }

        using FileStream stream = File.OpenRead(path);
        SavedQueue queue = await System.Text.Json.JsonSerializer.DeserializeAsync<SavedQueue>(stream, Options)
            ?? throw new InvalidDataException("The saved queue is empty.");
        if (queue.SchemaVersion != 1 || queue.Items is null || queue.Items.Any(item =>
                item is null || item.Package is null || string.IsNullOrWhiteSpace(item.Package.Id)
                || item.Package.Source is not ("winget" or "msstore") || !Enum.IsDefined(item.State)))
        {
            throw new InvalidDataException("The saved queue has an unsupported schema or invalid items.");
        }
        return queue;
    }

    public async Task SaveAsync(SavedQueue queue)
    {
        await gate.WaitAsync();
        string temporary = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            await using (FileStream stream = new(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await System.Text.Json.JsonSerializer.SerializeAsync(stream, queue, Options);
                await stream.FlushAsync();
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path))
            {
                File.Replace(temporary, path, path + ".bak");
            }
            else
            {
                File.Move(temporary, path);
            }
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
