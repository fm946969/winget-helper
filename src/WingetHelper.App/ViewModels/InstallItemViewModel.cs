using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WingetHelper.Core.Catalog;
using WingetHelper.Core.Installation;
using System.Diagnostics;
using System.ComponentModel;

namespace WingetHelper.App.ViewModels;

public partial class InstallItemViewModel(
    CatalogPackage package, InstallQueueViewModel queue, Action<Uri>? openBrowser = null) : ViewModelBase
{
    private readonly Action<Uri> openBrowser = openBrowser ?? OpenInBrowser;
    public CatalogPackage Package { get; } = package;
    public string Name => Package.Name;
    public string Id => Package.Id;
    public string Version => Package.Version;
    public string Source => Package.Source;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall), nameof(ShowProgress), nameof(CanCancel), nameof(ActionText))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand), nameof(CancelCommand))]
    public partial InstallState State { get; set; }

    [ObservableProperty]
    public partial string Message { get; set; } = "";

    [ObservableProperty]
    public partial string BrowserSearchError { get; set; } = "";

    [ObservableProperty]
    public partial string InstalledText { get; set; } = "Installed status not checked";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial bool IsInstalled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate), nameof(ProgressValue))]
    public partial double? Percent { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLog))]
    public partial string? LogPath { get; set; }

    public bool HasLog => LogPath is not null;
    public bool CanInstall => !IsInstalled && State is InstallState.Ready or InstallState.Failed
        or InstallState.Canceled or InstallState.Interrupted or InstallState.Succeeded;
    public bool ShowProgress => State == InstallState.Running;
    public bool CanCancel => State is InstallState.Queued or InstallState.Running;
    public bool IsIndeterminate => Percent is null;
    public double ProgressValue => Percent ?? 0;
    public string ActionText => State == InstallState.Ready ? "Install" : "Retry";

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private Task InstallAsync() => queue.EnqueueAsync(this);

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private Task CancelAsync() => queue.CancelAsync(this);

    [RelayCommand]
    private void SearchWeb()
    {
        BrowserSearchError = "";
        var uri = new Uri($"https://www.bing.com/search?q={Uri.EscapeDataString($"{Name} {Id}")}");
        try
        {
            openBrowser(uri);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            BrowserSearchError = $"Could not open browser: {error.Message}";
        }
    }

    private static void OpenInBrowser(Uri uri) =>
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });

    [RelayCommand]
    private void OpenLog()
    {
        if (LogPath is null || !File.Exists(LogPath))
        {
            Message = "No installation log is available yet.";
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { LogPath }, UseShellExecute = false });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            Message = $"Could not open log: {error.Message}";
        }
    }

    public SavedInstall Snapshot() => new(Package, State, Message, LogPath);
}
