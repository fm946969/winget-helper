using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using WingetHelper.App.ViewModels;
using WingetHelper.Core.Catalog;
using WingetHelper.Core.Installation;

namespace WingetHelper.App.Tests;

public class InstallQueueTests
{
    [AvaloniaFact]
    public async Task InstallsSequentiallyAndKeepsProgressAcrossSearches()
    {
        ControlledInstaller installer = new();
        MemoryRepository repository = new();
        InstallQueueViewModel queue = new(installer, repository, Path.GetTempPath());
        await queue.InitializeAsync();
        InstallItemViewModel first = queue.GetItem(Package("First"));
        InstallItemViewModel second = queue.GetItem(Package("Second"));

        await first.InstallCommand.ExecuteAsync(null);
        await second.InstallCommand.ExecuteAsync(null);
        Assert.Equal(InstallState.Running, first.State);
        Assert.Equal(InstallState.Queued, second.State);
        Assert.Equal(["First"], installer.Started);
        Assert.Same(first, queue.GetItem(Package("FIRST")));
        Assert.False(first.CanInstall);

        installer.Progress!.Report(new("Downloading", 42));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(42, first.Percent);
        Assert.Equal("Downloading", first.Message);

        installer.Completion!.SetResult(new(true, "Installed"));
        await WaitUntilAsync(() => installer.Started.Count == 2);
        Assert.Equal(InstallState.Succeeded, first.State);
        Assert.True(first.IsInstalled);
        Assert.Equal(InstallState.Running, second.State);
        installer.Completion!.SetResult(new(false, "Installer failed"));
        await queue.ProcessingTask;

        Assert.Equal(InstallState.Failed, second.State);
        Assert.True(second.CanInstall);
        Assert.Equal("Installer failed", second.Message);
        Assert.Equal(InstallState.Failed, repository.Queue.Items[1].State);
    }

    [AvaloniaFact]
    public async Task PauseCancelAndRetryDoNotOverlapInstallations()
    {
        ControlledInstaller installer = new();
        InstallQueueViewModel queue = new(installer, new MemoryRepository(), Path.GetTempPath());
        await queue.InitializeAsync();
        InstallItemViewModel first = queue.GetItem(Package("First"));
        InstallItemViewModel second = queue.GetItem(Package("Second"));
        await queue.EnqueueAsync(first);
        await queue.EnqueueAsync(second);
        queue.TogglePauseCommand.Execute(null);

        await first.CancelCommand.ExecuteAsync(null);
        await queue.ProcessingTask;
        Assert.Equal(InstallState.Canceled, first.State);
        Assert.Equal(InstallState.Queued, second.State);
        Assert.Single(installer.Started);

        await queue.CancelAsync(second);
        Assert.Equal(InstallState.Canceled, second.State);
        await queue.EnqueueAsync(first);
        Assert.Equal(InstallState.Queued, first.State);
        queue.TogglePauseCommand.Execute(null);
        Assert.Equal(2, installer.Started.Count);
        installer.Completion!.SetResult(new(true, "Installed"));
        await queue.ProcessingTask;
        Assert.True(first.IsInstalled);
    }

    [AvaloniaFact]
    public async Task RestoresInterruptedItemsWithoutAutomaticallyRunningThem()
    {
        MemoryRepository repository = new()
        {
            Queue = new(1, [new(Package("First"), InstallState.Running, "Downloading", "attempt.log"),
                new(Package("Second"), InstallState.Queued, "Queued", null)])
        };
        ControlledInstaller installer = new();
        InstallQueueViewModel queue = new(installer, repository, Path.GetTempPath());

        await queue.InitializeAsync();

        Assert.True(queue.IsPaused);
        Assert.Empty(installer.Started);
        Assert.Equal(InstallState.Interrupted, queue.Items[0].State);
        Assert.Equal(InstallState.Queued, queue.Items[1].State);
        Assert.Equal(InstallState.Interrupted, repository.Queue.Items[0].State);
    }

    [AvaloniaFact]
    public async Task PersistenceFailurePreventsStartingTheInstaller()
    {
        ControlledInstaller installer = new();
        MemoryRepository repository = new();
        InstallQueueViewModel queue = new(installer, repository, Path.GetTempPath());
        await queue.InitializeAsync();
        repository.FailWrites = true;

        await queue.EnqueueAsync(queue.GetItem(Package("First")));

        Assert.Empty(installer.Started);
        Assert.True(queue.IsPaused);
        Assert.Contains("save failed", queue.Status);
    }

    private static CatalogPackage Package(string id) => new(id, id, "1.0", "winget", null);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class ControlledInstaller : IPackageInstaller
    {
        public List<string> Started { get; } = [];
        public TaskCompletionSource<InstallResult>? Completion { get; private set; }
        public IProgress<InstallProgress>? Progress { get; private set; }

        public async Task<InstallResult> InstallAsync(CatalogPackage package, string logPath,
            IProgress<InstallProgress> progress, CancellationToken cancellationToken)
        {
            Started.Add(package.Id);
            Progress = progress;
            Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return await Completion.Task.WaitAsync(cancellationToken);
        }
    }

    private sealed class MemoryRepository : IQueueRepository
    {
        public SavedQueue Queue { get; set; } = new(1, []);
        public bool FailWrites { get; set; }
        public Task<SavedQueue> LoadAsync() => Task.FromResult(Queue);
        public Task SaveAsync(SavedQueue queue)
        {
            if (FailWrites)
            {
                throw new IOException("Disk full");
            }
            Queue = queue;
            return Task.CompletedTask;
        }
    }
}
