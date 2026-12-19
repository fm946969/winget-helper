using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using WingetHelper.App;
using WingetHelper.App.ViewModels;
using WingetHelper.App.Views;
using WingetHelper.Core.Catalog;
using WingetHelper.WinGet;
using WingetHelper.Core.Installation;

[assembly: AvaloniaTestApplication(typeof(WingetHelper.App.Tests.HeadlessApp))]

namespace WingetHelper.App.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

public class SearchWindowTests
{
    [AvaloniaFact]
    public async Task SearchInputAndResultsAreBoundToTheCatalog()
    {
        FakeCatalog catalog = new();
        MainViewModel model = CreateModel(catalog, new FakeRunner());
        MainWindow window = new() { DataContext = model };
        window.Show();
        try
        {
            TextBox input = window.FindControl<TextBox>("SearchInput")!;
            Button search = window.FindControl<Button>("SearchButton")!;
            ListBox results = window.FindControl<ListBox>("ResultsList")!;
            input.Text = "7zip";
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("7zip", model.SearchText);
            Assert.NotNull(search.Command);
            search.Command.Execute(null);
            await model.SearchCommand.ExecutionTask!;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("winget", catalog.Source);
            Assert.Equal("7zip.7zip", Assert.Single(model.Results).Id);
            Assert.Single(results.Items);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task MissingIndexErrorIsVisible()
    {
        MainViewModel model = CreateModel(new FailingCatalog(), new FakeRunner());
        MainWindow window = new() { DataContext = model };
        window.Show();
        try
        {
            model.SearchText = "example";
            await model.SearchCommand.ExecuteAsync(null);

            Assert.Contains("index unavailable", model.Status);
            Assert.Empty(model.Results);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task RefreshIsExplicitAndReportsTheFailure()
    {
        RefreshRunner runner = new();
        MainViewModel model = CreateModel(new FakeCatalog(), runner);
        MainWindow window = new() { DataContext = model };
        window.Show();
        try
        {
            Assert.False(runner.Called);
            Button refresh = window.FindControl<Button>("RefreshButton")!;
            refresh.Command!.Execute(null);
            await model.RefreshIndexCommand.ExecutionTask!;

            Assert.True(runner.Called);
            Assert.Contains("source unavailable", model.Status);
        }
        finally
        {
            window.Close();
        }
    }

    private static MainViewModel CreateModel(IPackageCatalog catalog, IWingetRunner runner) =>
        new(catalog, new CommunityIndexRefresh(runner), new InstalledPackagesService(runner),
            new InstallQueueViewModel(new NoInstaller(), new EmptyRepository(), Path.GetTempPath()));

    private sealed class NoInstaller : IPackageInstaller
    {
        public Task<InstallResult> InstallAsync(CatalogPackage package, string logPath,
            IProgress<InstallProgress> progress, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No installation was requested.");
    }

    private sealed class EmptyRepository : IQueueRepository
    {
        public Task<SavedQueue> LoadAsync() => Task.FromResult(new SavedQueue(1, []));
        public Task SaveAsync(SavedQueue queue) => Task.CompletedTask;
    }

    private sealed class FakeCatalog : IPackageCatalog
    {
        public string? Source { get; private set; }

        public Task<CatalogSearchResult> SearchAsync(string query, string source, bool exact, int limit,
            CancellationToken cancellationToken = default)
        {
            Source = source;
            return Task.FromResult(new CatalogSearchResult(
                [new CatalogPackage("7-Zip", "7zip.7zip", "26.06", source, null)], []));
        }
    }

    private sealed class FakeRunner : IWingetRunner
    {
        public Task<WingetProcessResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The search must not refresh the source.");
    }

    private sealed class RefreshRunner : IWingetRunner
    {
        public bool Called { get; private set; }

        public Task<WingetProcessResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Called = true;
            return Task.FromResult(new WingetProcessResult(1, "", "source unavailable"));
        }
    }

    private sealed class FailingCatalog : IPackageCatalog
    {
        public Task<CatalogSearchResult> SearchAsync(string query, string source, bool exact, int limit,
            CancellationToken cancellationToken = default) =>
            throw new IOException("index unavailable");
    }
}
