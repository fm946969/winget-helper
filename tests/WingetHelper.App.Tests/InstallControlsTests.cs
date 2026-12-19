using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WingetHelper.App.ViewModels;
using WingetHelper.App.Views;
using WingetHelper.Core.Catalog;
using WingetHelper.Core.Installation;
using WingetHelper.WinGet;

namespace WingetHelper.App.Tests;

public class InstallControlsTests
{
    [AvaloniaFact]
    public void SearchWebButtonOpensEncodedPackageSearchInBrowser()
    {
        Uri? opened = null;
        InstallQueueViewModel queue = new(new FakeInstaller(), new MemoryRepository(), Path.GetTempPath());
        InstallItemViewModel item = new(new("App & Tools", "Example.App+Tools", "1.0", "winget", null),
            queue, uri => opened = uri);
        MainViewModel model = new(new EmptyCatalog(), new CommunityIndexRefresh(new ListRunner()),
            new InstalledPackagesService(new ListRunner()), queue);
        model.Results.Add(item);
        MainWindow window = new() { DataContext = model };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            ListBox results = window.FindControl<ListBox>("ResultsList")!;
            Button searchWeb = Assert.Single(results.GetVisualDescendants().OfType<Button>(),
                button => Equals(button.Content, "Search web"));

            Assert.True(searchWeb.IsVisible);
            searchWeb.Command!.Execute(null);

            Assert.NotNull(opened);
            Assert.Equal("https://www.bing.com/search?q=App%20%26%20Tools%20Example.App%2BTools",
                opened.AbsoluteUri);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void SearchWebReportsBrowserFailureWithoutChangingInstallationMessage()
    {
        int attempts = 0;
        InstallQueueViewModel queue = new(new FakeInstaller(), new MemoryRepository(), Path.GetTempPath());
        InstallItemViewModel item = new(new("Example", "Example.App", "1.0", "winget", null), queue,
            _ =>
            {
                if (attempts++ == 0)
                {
                    throw new Win32Exception("Browser unavailable");
                }
            })
        { Message = "Installation in progress" };

        item.SearchWebCommand.Execute(null);

        Assert.Contains("Browser unavailable", item.BrowserSearchError);
        Assert.Equal("Installation in progress", item.Message);
        item.SearchWebCommand.Execute(null);
        Assert.Equal("", item.BrowserSearchError);
    }

    [AvaloniaFact]
    public async Task InstallButtonBecomesProgressAndInstalledStatus()
    {
        FakeInstaller installer = new();
        InstallQueueViewModel queue = new(installer, new MemoryRepository(), Path.GetTempPath());
        await queue.InitializeAsync();
        InstallItemViewModel item = queue.GetItem(new("Example", "Example.App", "1.0", "winget", null));
        MainViewModel model = new(new EmptyCatalog(), new CommunityIndexRefresh(new ListRunner()),
            new InstalledPackagesService(new ListRunner()), queue);
        model.Results.Add(item);
        MainWindow window = new() { DataContext = model };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            ListBox results = window.FindControl<ListBox>("ResultsList")!;
            Button install = Assert.Single(results.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "Install"));
            Assert.True(install.IsVisible);

            install.Command!.Execute(null);
            await item.InstallCommand.ExecutionTask!;
            Dispatcher.UIThread.RunJobs();
            Assert.False(install.IsVisible);
            ProgressBar progress = Assert.Single(results.GetVisualDescendants().OfType<ProgressBar>());
            Assert.True(progress.IsVisible);
            Assert.True(progress.IsIndeterminate);

            installer.Progress!.Report(new("Downloading", 25));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(25, progress.Value);
            Assert.False(progress.IsIndeterminate);

            installer.Completion.SetResult(new(true, "Installed"));
            await queue.ProcessingTask;
            Dispatcher.UIThread.RunJobs();
            Assert.False(progress.IsVisible);
            Assert.False(install.IsVisible);
            Assert.True(item.IsInstalled);
            Assert.Equal("Installed", item.InstalledText);
        }
        finally
        {
            installer.Completion.TrySetResult(new(true, "Installed"));
            await queue.ProcessingTask;
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task InstalledIndicatorMatchesIdCaseInsensitivelyAndPreventsInstall()
    {
        InstallQueueViewModel queue = new(new FakeInstaller(), new MemoryRepository(), Path.GetTempPath());
        MainViewModel model = new(new EmptyCatalog(), new CommunityIndexRefresh(new ListRunner()),
            new InstalledPackagesService(new ListRunner()), queue);
        InstallItemViewModel item = queue.GetItem(new("Example", "Example.App", "2.0", "winget", null));
        model.Results.Add(item);

        await model.CheckInstalledCommand.ExecuteAsync(null);

        Assert.True(item.IsInstalled);
        Assert.Equal("Installed: 1.0", item.InstalledText);
        Assert.False(item.CanInstall);
        Assert.False(item.InstallCommand.CanExecute(null));
    }

    private sealed class FakeInstaller : IPackageInstaller
    {
        public TaskCompletionSource<InstallResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IProgress<InstallProgress>? Progress { get; private set; }
        public Task<InstallResult> InstallAsync(CatalogPackage package, string logPath,
            IProgress<InstallProgress> progress, CancellationToken cancellationToken)
        {
            Progress = progress;
            return Completion.Task;
        }
    }

    private sealed class MemoryRepository : IQueueRepository
    {
        public Task<SavedQueue> LoadAsync() => Task.FromResult(new SavedQueue(1, []));
        public Task SaveAsync(SavedQueue queue) => Task.CompletedTask;
    }

    private sealed class EmptyCatalog : IPackageCatalog
    {
        public Task<CatalogSearchResult> SearchAsync(string query, string source, bool exact, int limit,
            CancellationToken cancellationToken = default) => Task.FromResult(new CatalogSearchResult([], []));
    }

    private sealed class ListRunner : IWingetRunner
    {
        public Task<WingetProcessResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
            Task.FromResult(new WingetProcessResult(0, """
                Name            Id             Version
                --------------------------------------
                Example         example.app    1.0
                """, ""));
    }
}
