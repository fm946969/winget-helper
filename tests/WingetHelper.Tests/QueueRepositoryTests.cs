using WingetHelper.Core.Catalog;
using WingetHelper.Core.Installation;

namespace WingetHelper.Tests;

public class QueueRepositoryTests
{
    [Fact]
    public async Task ReplacesQueueAtomicallyAndPreservesPreviousBackup()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"WingetHelper-queue-{Guid.NewGuid():N}");
        string path = Path.Combine(directory, "queue.json");
        try
        {
            JsonQueueRepository repository = new(path);
            CatalogPackage package = new("Example", "Example.App", "1.0", "winget", null);
            await repository.SaveAsync(new(1, [new(package, InstallState.Queued, "Queued", null)]));
            await repository.SaveAsync(new(1, [new(package, InstallState.Running, "Running", "attempt.log")]));

            SavedQueue result = await repository.LoadAsync();

            Assert.Equal(InstallState.Running, Assert.Single(result.Items).State);
            Assert.Equal("attempt.log", result.Items[0].LogPath);
            Assert.Equal(InstallState.Queued, Assert.Single((await new JsonQueueRepository(path + ".bak").LoadAsync()).Items).State);
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bak");
            Directory.Delete(directory);
        }
    }
}
