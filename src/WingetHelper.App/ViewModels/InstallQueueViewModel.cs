using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WingetHelper.Core.Catalog;
using WingetHelper.Core.Installation;

namespace WingetHelper.App.ViewModels;

public partial class InstallQueueViewModel(
    IPackageInstaller installer, IQueueRepository repository, string logDirectory) : ViewModelBase
{
    private readonly Dictionary<string, InstallItemViewModel> knownItems = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? activeCancellation;
    private bool initialized;

    public ObservableCollection<InstallItemViewModel> Items { get; } = [];
    public Task ProcessingTask { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    public partial string Status { get; set; } = "Queue ready.";

    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    public partial bool IsPaused { get; set; }

    public InstallItemViewModel GetItem(CatalogPackage package)
    {
        string key = $"{package.Source}\n{package.Id}";
        if (!knownItems.TryGetValue(key, out InstallItemViewModel? item))
        {
            item = new(package, this);
            knownItems.Add(key, item);
        }
        return item;
    }

    public async Task InitializeAsync()
    {
        if (initialized)
        {
            return;
        }
        try
        {
            SavedQueue saved = await repository.LoadAsync();
            foreach (SavedInstall savedItem in saved.Items)
            {
                InstallItemViewModel item = GetItem(savedItem.Package);
                item.State = savedItem.State == InstallState.Running ? InstallState.Interrupted : savedItem.State;
                item.Message = savedItem.State == InstallState.Running
                    ? "Interrupted; check installed state before retrying." : savedItem.Message;
                item.LogPath = savedItem.LogPath;
                if (item.State == InstallState.Succeeded)
                {
                    item.IsInstalled = true;
                    item.InstalledText = "Installed (previous attempt)";
                }
                if (!Items.Contains(item))
                {
                    Items.Add(item);
                }
            }
            IsPaused = Items.Any(item => item.State is InstallState.Queued or InstallState.Interrupted);
            Status = IsPaused ? "Restored queue paused. Resume queued items or retry interrupted items." : "Queue ready.";
            initialized = true;
            await PersistAsync();
        }
        catch (Exception error) when (IsStorageError(error))
        {
            IsPaused = true;
            Status = $"Queue could not be loaded: {error.Message}. The saved file has not been overwritten.";
        }
    }

    public async Task EnqueueAsync(InstallItemViewModel item)
    {
        if (!initialized)
        {
            Status = "Queue is not available. Resolve the saved queue error before installing.";
            return;
        }
        if (!item.CanInstall)
        {
            return;
        }
        item.State = InstallState.Queued;
        item.Message = "Queued";
        item.Percent = null;
        if (!Items.Contains(item))
        {
            Items.Add(item);
        }
        if (await PersistAsync())
        {
            StartProcessing();
        }
    }

    public async Task CancelAsync(InstallItemViewModel item)
    {
        if (item.State == InstallState.Running)
        {
            item.Message = "Canceling; installer cancellation is best-effort...";
            activeCancellation?.Cancel();
        }
        else if (item.State == InstallState.Queued)
        {
            item.State = InstallState.Canceled;
            item.Message = "Canceled before installation";
            await PersistAsync();
        }
    }

    [RelayCommand]
    private void TogglePause()
    {
        IsPaused = !IsPaused;
        Status = IsPaused ? "Paused; the current installation continues." : "Queue resumed.";
        if (!IsPaused && initialized)
        {
            StartProcessing();
        }
    }

    private void StartProcessing()
    {
        if (!IsRunning && !IsPaused)
        {
            IsRunning = true;
            ProcessingTask = ProcessAsync();
        }
    }

    private async Task ProcessAsync()
    {
        try
        {
            while (!IsPaused && Items.FirstOrDefault(item => item.State == InstallState.Queued) is { } item)
            {
                using CancellationTokenSource cancellation = new();
                activeCancellation = cancellation;
                item.State = InstallState.Running;
                item.Message = "Starting WinGet...";
                item.LogPath = Path.Combine(logDirectory, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.log");
                if (!await PersistAsync())
                {
                    item.State = InstallState.Interrupted;
                    item.Message = "Not started: queue could not be saved.";
                    activeCancellation = null;
                    break;
                }
                Progress<InstallProgress> progress = new(update =>
                {
                    if (item.State == InstallState.Running && activeCancellation == cancellation
                        && !cancellation.IsCancellationRequested)
                    {
                        item.Message = update.Message;
                        item.Percent = update.Percent;
                    }
                });
                try
                {
                    InstallResult result = await installer.InstallAsync(
                        item.Package, item.LogPath, progress, cancellation.Token);
                    item.State = result.Succeeded ? InstallState.Succeeded : InstallState.Failed;
                    item.Message = result.Message;
                    if (result.Succeeded)
                    {
                        item.IsInstalled = true;
                        item.InstalledText = result.Message;
                    }
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    item.State = InstallState.Canceled;
                    item.Message = "Canceled; check installed state before retrying.";
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException
                    or InvalidOperationException or Win32Exception)
                {
                    item.State = InstallState.Failed;
                    item.Message = error.Message;
                }
                finally
                {
                    activeCancellation = null;
                    item.Percent = null;
                }
                Status = $"{item.Name}: {item.Message}";
                if (!await PersistAsync())
                {
                    break;
                }
            }
        }
        finally
        {
            IsRunning = false;
        }
    }

    private async Task<bool> PersistAsync()
    {
        try
        {
            await repository.SaveAsync(new(1, Items.Select(item => item.Snapshot()).ToArray()));
            return true;
        }
        catch (Exception error) when (IsStorageError(error))
        {
            IsPaused = true;
            Status = $"Queue save failed; processing paused: {error.Message}";
            return false;
        }
    }

    private static bool IsStorageError(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException or NotSupportedException;
}
