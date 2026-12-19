# WingetHelper

WingetHelper is an Avalonia desktop application for searching, queuing, and installing Windows Package Manager packages.

Current status: community-index/Store search and a sequential installation queue are
available. Package details, upgrade management, and the settings UI are not yet implemented.

## Installation

Download `WingetHelper-Setup.exe` from the
[GitHub Releases](https://github.com/fm946969/winget-helper/releases) page and run it.
The installer is per-user and does not require administrator privileges. WingetHelper
requires Windows x64 and WinGet with its official community source enabled.

## Search

Community searches read the official SQLite index from the Windows-registered
`Microsoft.Winget.Source_8wekyb3d8bbwe` package. This uses the locally installed
snapshot without a network request. Search covers package IDs, names, and monikers;
it does not search full manifests, tags, or descriptions.

Use **Refresh community index** to run `winget source update --name winget` explicitly.
WinGet and Windows manage the package and its signature; the app does not download,
extract, or independently verify an MSIX. If the package is missing or its internal
schema changes, search reports an error instead of silently switching sources.
You need WinGet and its official community source installed and enabled.

Select **Microsoft Store** to search that source via the WinGet CLI; Store searches
require network access and parse CLI output. The index is not an offline copy of
installer files or complete manifests, and installing packages still requires WinGet.

Use **Search web** on a package to search Bing for its name and ID in your default
browser. This sends the package name and ID to Bing.

## Install queue

- Click **Install** on a result to queue it. Its button becomes queued/running status,
  live output, and a progress bar. Progress is indeterminate when WinGet does not report it.
- Only one installation runs at a time. Searching again retains the same queue item
  and prevents duplicate active installs for the same package and source.
- **Pause / Resume** controls the next item, not the current install. **Cancel** stops
  a queued item or makes a best-effort attempt to stop the running process tree.
  Cancellation can leave an installer partially finished; check installed state before retrying.
- Failed, canceled, or interrupted items offer **Retry**. **Log** opens the attempt log.
- Installations request silent mode, accept package/source agreements, and use
  `--no-upgrade`: clicking Install never intentionally upgrades an existing app.
  Installers may still require administrator privileges or decline silent installation.
- Queue state is saved atomically to `%APPDATA%\WingetHelper\queue.json` with one backup.
  Logs are in `%APPDATA%\WingetHelper\logs\installs`. Restored queues start paused,
  and previously running items become Interrupted, never automatically retried.
- Closing during an install pauses the queue and keeps the app open. Wait for the
  current item or cancel it, then close again. Each install times out after 60 minutes.

Use **Check installed** to refresh indicators for the currently selected source.
This explicitly invokes `winget list` and may contact sources; ordinary community
search stays offline. Detection matches package IDs, not display names. An unmarked
app may still be installed if WinGet cannot correlate it or its output is truncated
or localized. Successful queue items are marked installed immediately.

## Development

The repository targets .NET 11 and Windows x64. Open `WingetHelper.slnx` in Visual Studio Code and use the generated build/test tasks, or run a normal terminal build with:

```powershell
dotnet restore WingetHelper.slnx
dotnet build WingetHelper.slnx --no-restore
dotnet test WingetHelper.slnx
```

To build the self-contained installer locally, install Inno Setup 6 and run:

```powershell
.\publish.ps1 -Version 0.1.1
```

The setup executable is written to `artifacts\WingetHelper-Setup.exe`. Pushing a
version tag such as `v0.1.1` runs the Windows release workflow, tests the solution,
builds the installer, and attaches it to the GitHub release.
