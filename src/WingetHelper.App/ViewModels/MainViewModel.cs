using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using WingetHelper.Core.Catalog;
using WingetHelper.Core.Installation;
using WingetHelper.WinGet;

namespace WingetHelper.App.ViewModels;

public partial class MainViewModel(
    IPackageCatalog catalog,
    CommunityIndexRefresh indexRefresh,
    InstalledPackagesService installedPackages,
    InstallQueueViewModel queue) : ViewModelBase
{
    private readonly Dictionary<string, IReadOnlyList<CatalogPackage>> installedBySource = new();
    public InstallQueueViewModel Queue { get; } = queue;

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial bool SearchStore { get; set; }

    [ObservableProperty]
    public partial bool Exact { get; set; }

    [ObservableProperty]
    public partial int Limit { get; set; } = 100;

    [ObservableProperty]
    public partial string Status { get; set; } =
        "Ready. Community searches use the installed WinGet index; refresh only when requested.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshIndexCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckInstalledCommand))]
    public partial bool IsBusy { get; set; }

    public ObservableCollection<InstallItemViewModel> Results { get; } = [];
    private bool CanRun() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            Status = "Enter a package name, identifier, or moniker.";
            return;
        }
        IsBusy = true;
        Results.Clear();
        try
        {
            string source = SearchStore ? "msstore" : "winget";
            Status = source == "winget" ? "Searching the community index..." : "Searching Microsoft Store...";
            CatalogSearchResult result = await catalog.SearchAsync(SearchText, source, Exact, Limit);
            foreach (CatalogPackage package in result.Packages)
            {
                InstallItemViewModel item = Queue.GetItem(package);
                UpdateInstalled(item);
                Results.Add(item);
            }
            Status = $"{Results.Count} result(s) from {(source == "winget" ? "the local community index" : "Microsoft Store")}.";
            if (result.Warnings.Count > 0)
            {
                Status += $" {result.Warnings.Count} parsing warning(s): {result.Warnings[0]}";
            }
        }
        catch (Exception error) when (IsExpectedError(error))
        {
            Status = $"Search failed: {error.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task CheckInstalledAsync()
    {
        if (Queue.IsRunning)
        {
            Status = "Wait for the current queue to finish before checking installed packages.";
            return;
        }
        IsBusy = true;
        string source = SearchStore ? "msstore" : "winget";
        Status = "Checking installed packages...";
        try
        {
            CatalogSearchResult result = await installedPackages.GetAsync(source);
            installedBySource[source] = result.Packages;
            foreach (InstallItemViewModel item in Results.Concat(Queue.Items).Where(item => item.Source == source).Distinct())
            {
                UpdateInstalled(item, refreshed: true);
            }
            Status = $"Detected {result.Packages.Count} installed package(s) for {source}. " +
                "Unmarked apps may still be installed under a different identifier.";
            if (result.Warnings.Count > 0)
            {
                Status += $" {result.Warnings.Count} parsing warning(s): {result.Warnings[0]}";
            }
        }
        catch (Exception error) when (IsExpectedError(error))
        {
            Status = $"Installed status unavailable: {error.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void UpdateInstalled(InstallItemViewModel item, bool refreshed = false)
    {
        if (!installedBySource.TryGetValue(item.Source, out IReadOnlyList<CatalogPackage>? packages))
        {
            return;
        }
        CatalogPackage? installed = packages.FirstOrDefault(package =>
            package.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase));
        if (installed is not null)
        {
            item.IsInstalled = true;
            item.InstalledText = $"Installed: {installed.Version}";
        }
        else if (refreshed || item.State != InstallState.Succeeded)
        {
            item.IsInstalled = false;
            item.InstalledText = "Not detected as installed";
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RefreshIndexAsync()
    {
        IsBusy = true;
        Status = "Updating the WinGet community source...";
        try
        {
            await indexRefresh.RefreshAsync();
            Status = "WinGet source update completed. Search again to read the installed index.";
        }
        catch (Exception error) when (IsExpectedError(error))
        {
            Status = $"Source update failed: {error.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static bool IsExpectedError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidOperationException
            or ArgumentException or SqliteException or Win32Exception or COMException;
}
