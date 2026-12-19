using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using WingetHelper.App.ViewModels;
using WingetHelper.App.Views;
using WingetHelper.WinGet;
using WingetHelper.Core.Installation;

namespace WingetHelper.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var runner = new WingetProcessRunner();
            var catalog = new SourceCatalog(
                new CommunityIndexCatalog(InstalledCommunityIndex.GetPath),
                new CliCatalog(runner));
            string dataDirectory = System.IO.Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "WingetHelper");
            var queue = new InstallQueueViewModel(new CliInstaller(runner),
                new JsonQueueRepository(System.IO.Path.Combine(dataDirectory, "queue.json")),
                System.IO.Path.Combine(dataDirectory, "logs", "installs"));
            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainViewModel(catalog, new CommunityIndexRefresh(runner),
                    new InstalledPackagesService(runner), queue),
            };
            desktop.MainWindow.Opened += async (_, _) => await queue.InitializeAsync();
            desktop.MainWindow.Closing += (_, args) =>
            {
                if (queue.IsRunning)
                {
                    args.Cancel = true;
                    queue.IsPaused = true;
                    queue.Status = "Exit paused the queue. Wait for the current item or cancel it, then close again.";
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}