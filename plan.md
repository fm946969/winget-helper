# WingetHelper — Plan

A Windows desktop application (.NET 11 + Avalonia) that lets the user search Windows Package Manager (`winget`) packages, build an install queue, and have the app install queued items one by one.

**Data-source decision:** community search reads the official SQLite index from the Windows-registered `Microsoft.Winget.Source` package; Store search, installed-package checks and installation use the `winget` CLI. Details are planned through the CLI. The installed CLI does not support JSON for search/list/show, so CLI data fetching requires parsing output.

Status: **Queue slice implemented** — search results now have per-item Install actions, sequential CLI installs, reported progress/status, pause/cancel/retry, per-attempt logs, atomic queue persistence and interrupted recovery. Explicit installed checks match IDs from source-scoped `winget list`; community search itself remains offline. Restored queues are paused. Close during install keeps the app open until the user waits or cancels. Full settings, queue reorder/removal, rich shutdown dialogs, package details, and remaining milestone work are not yet implemented. No real installs are run in automated tests.

---

## 1. Verified environment facts

Checked on this machine on 2026-12-18. They shape the design, so they come first.

| Item | Finding |
|---|---|
| .NET SDK | `11.0.101` (only SDK installed). Shared runtimes 8.0.34, 9.0.8, 10.0.16, 11.0.1 present. |
| OS | Windows 10.0.26300 (future build; x64). |
| Avalonia | Latest stable is **12.2.2**. Avalonia 12.2 adds **.NET 11 support** (desktop needs no code changes). .NET 8+ only; .NET Framework/Standard dropped. |
| Avalonia templates | `Avalonia.Templates 12.2.2` installed. `dotnet new avalonia.mvvm` scaffolds `net11.0` + Avalonia 12.2.2 + Fluent2 theme + CommunityToolkit.Mvvm 8.4.2 + AvaloniaUI.DiagnosticsSupport 2.2.3. |
| MVVM toolkit | CommunityToolkit.Mvvm 8.4.2 (latest stable). Avalonia 12 compiled bindings are on by default; the data-annotations binding plugin is off by default (no conflict with the toolkit). |
| Avalonia 12 notes | `Avalonia.Diagnostics` package removed → use `AvaloniaUI.DiagnosticsSupport` (Debug only). Skia is the only rendering backend. |
| winget CLI | **v1.30.320** (App Installer package). |
| winget CLI JSON | **Not supported in this build.** `winget search/list/show --output json` all fail with "Argument name was not recognized". CLI-based operations must parse tables. |
| Community SQLite index | `Microsoft.Winget.Source_8wekyb3d8bbwe` is installed on this machine with a readable `Public\index.db`; its `packages` table supplies IDs, names, monikers and latest versions. |
| **WinGet COM API** | Exists in the winget-cli repo (`doc/specs/#888 - Com Api.md`, `doc/specs/Configuration-COM-API.md`). Namespace `Microsoft.Management.Deployment` (WinRT, out-of-proc COM server hosted by App Installer). Provides catalogs, `FindPackagesAsync`, typed `CatalogPackage`/`MatchResult`, `InstallPackageAsync` with progress, install/list/download/repair etc. |
| COM interop NuGet | **`Microsoft.WindowsPackageManager.ComInterop`** (Microsoft, MIT, project URL = winget-cli). Latest stable **1.29.380** (2026-09-17, ~21.9k downloads); `1.30.100-preview` (2026-08-14) is prerelease. Ships `Microsoft.Management.Deployment.CsWinRTProjection.dll` for `net8.0-windows10.0.26100`, a `uap10.0` winmd, and native `Microsoft.Management.Deployment.dll` (static/dynamic, win-x64/x86/arm64). Consumed by UniGetUI, Winhance, RyTuneX. |
| COM package constraints (historical) | ComInterop requires a Windows TFM and concrete platform. It is no longer a project dependency. |
| COM activation notes (from UniGetUI's source) | They vendor a factory (`WindowsPackageManagerFactory`) and note: elevated processes "WinGet class registration is likely to fail" (they add "lower-trust COM registration" as a fallback). Activation is via CoCreateInstance of the App Installer's registered WinRT classes; the NuGet's `static` linkage supplies the shim. |
| Other options considered | `winget-cli-restsource` (REST source reference implementation for *custom* sources; the default sources are a pre-indexed CDN package + a Store REST source, not something we can query directly). `Microsoft.WinGet.Client` PowerShell module (cmdlets; spawns PowerShell, unsuitable). Community wrapper `SubZeroDev.WinGet` (NuGet, ~203 downloads; too new to depend on, but a reference). Building the client yourself per winget-cli `doc/Developing.md` requires VS C++/WinRT + WinUI 3 + Windows SDK and produces a *replacement* client — not needed. |
| NuGet restore in this agent shell | **Broken for tooling reasons, not project reasons.** `dotnet restore` fails with `XPlatMachineWideSetting` → `Path.Combine(null, …)` (`NuGet.Configuration`). The agent shell lacks `ProgramFiles`/`ProgramFiles(x86)`/`HOME`; setting them via a `cmd` wrapper still fails (CoreCLR folder resolution in the restricted token). PowerShell 5.1 itself resolves the folders fine. ⇒ Builds must run in a normal user context (see Risk R1). |
| Templates | `Avalonia.Templates 12.2.2` already installed in the user template cache. |

Repository state: community index search, Store CLI search and a basic search window exist. `.scratch` contains earlier probes and captured winget sample outputs; search fixtures are also copied into the test project.

---

## 2. Goals and scope

### MVP

1. **Fetch on request** — nothing is fetched in the background. Search, installed-list refresh, source update and package details run only when the user asks.
2. **User search** — text search across winget (and optionally msstore), source filter, exact-match toggle, result limit.
3. **Add to queue** — add packages from results (and by pasted package ID), with duplicate protection.
4. **Queue monitor** — the app installs queued items **one at a time**, sequentially, with status, progress, cancel, retry and pause.
5. **Sources and installer** — community search reads the registered official SQLite index; Store search and installation use the built-in `winget` CLI without a PowerShell wrapper.
6. **Logging** — app log, per-install-attempt raw log, in-app live log viewer, link to winget's own logs.
7. **Auto-save queue** — queue file written on every status change (write-through, debounced, atomic).
8. **Registry/cache** — use the installed official SQLite index for offline community search; cache other data as described in §5.3.

### Non-goals (for now)

Uninstall / repair / upgrade-all UI, pin management, msstore purchase flows, portable-app import/export, auto-update, system tray, multi-user settings sync, localization beyond English, downloading installers (`winget download`), offline full-catalog mode.

---

## 3. Tech stack and repository layout

| Concern | Choice |
|---|---|
| Runtime | .NET 11. Core projects `net11.0`; Windows projects `net11.0-windows10.0.26100.0`; build/publish RID `win-x64` |
| UI | Avalonia 12.2.2 (Fluent2 theme, Skia, compiled bindings) |
| MVVM | CommunityToolkit.Mvvm 8.4.2 (`[ObservableProperty]`, `[RelayCommand]`) |
| Grid | Virtualized, sortable grid; select and verify a compatible package during UI implementation. `Avalonia.Controls.DataGrid` 12.2.2 is not available on nuget.org. |
| WinGet data source | Windows-registered official SQLite index for community search; `winget.exe` and tested output parsers for Store/other operations |
| WinGet installer | built-in `winget.exe` child process |
| DI | `Microsoft.Extensions.DependencyInjection` 11.0.x |
| Logging | `Microsoft.Extensions.Logging` 11.0.x + small custom rolling file provider |
| Cache | SQLite via `Microsoft.Data.Sqlite` 11.0.x (WAL) |
| Tests | xUnit v3 + `Avalonia.Headless.XUnit` 12.2.2 |
| Solution | `WingetHelper.slnx` (verify on SDK 11; fall back to `.sln` if needed) |

Project split (keeps Core free of Windows/interop dependencies and testable on plain `net11.0`):

| Project | TFM | Contents |
|---|---|---|
| `WingetHelper.Core` | `net11.0` | Models, table/show parsers, exit-code map, SQLite cache, queue domain, persistence, logging, settings |
| `WingetHelper.WinGet` | `net11.0-windows10.0.26100.0` | `CommunityIndexCatalog`, `CliCatalog`, `IWingetRunner`, planned locator and capabilities |
| `WingetHelper.App` | `net11.0-windows10.0.26100.0` | Avalonia UI, ViewModels, DI composition root |
| `WingetHelper.Tests` | `net11.0` (+ optional `-windows` interop smoke) | Unit, headless UI, opt-in integration |

Pin dependency versions and include a `THIRD-PARTY-NOTICES.md`.

```
winget-helper/
  plan.md  README.md  THIRD-PARTY-NOTICES.md  .gitignore  .editorconfig
  Directory.Build.props  Directory.Packages.props
  NuGet.config                       # nuget.org only (already added)
  WingetHelper.slnx
  build.cmd                          # restore/build/test wrapper (env workaround, see R1)
  scripts/  build.ps1  publish.ps1
  src/WingetHelper.Core/        (net11.0)
  src/WingetHelper.WinGet/      (net11.0-windows10.0.26100.0; -r win-x64)
  src/WingetHelper.App/         (net11.0-windows10.0.26100.0; -r win-x64)
    Program.cs  App.axaml(.cs)
    Views/          MainWindow, SearchView, QueueView, DetailPane, LogView, SettingsWindow, AboutWindow
    ViewModels/     MainViewModel, SearchViewModel, ResultRowViewModel, QueueViewModel, QueueItemViewModel, SettingsViewModel, LogViewModel
  tests/WingetHelper.Tests/
    Core/    WingetTableParserTests, WingetShowParserTests, WingetExitCodesTests, SqliteCatalogCacheTests, QueueRepositoryTests, QueueProcessorTests
    Headless/ MainWindowSmokeTests
  tests/fixtures/winget/   *.txt captured real outputs (search winget, search msstore, list, show, empty results, CJK names)
```

---

## 4. Data-source strategy

```
                      ┌─────────────────────────────────────────────┐
Search / installed /  │ ISearchService  / InstalledPackagesService  │
details requests  ───▶│        (cache-first, TTL, dedupe)           │
                      └───────────────┬─────────────────────────────┘
                                      │ IPackageCatalog (interface)
                      ┌───────────────┴──────────────┐
                      ▼                              ▼
             CommunityIndexCatalog              CliCatalog
           Windows-managed index.db        msstore search/list/show
                                      │
Install queue ──▶ QueueProcessor ──▶ IWingetRunner ──▶ winget.exe install  (v1)
```

### 4.1 Data fetching

Community search opens the Windows-registered official source index read-only. Validate the expected schema and report errors rather than silently switching sources. It searches ID, name and moniker, not full manifests. Store searches use `winget search`; installed-list refresh and details are planned via `winget list` and `winget show`. Refreshing the community index explicitly invokes `winget source update --name winget`; WinGet and Windows manage the source package and signature.

### 4.2 Install: CLI

`winget install --id <Id> --exact --source <s> --silent --accept-package-agreements --accept-source-agreements --disable-interactivity …` with process runner, exit-code mapping, logs, cancellation (kill process tree). Progress is parsed from text when present; otherwise indeterminate.

---

## 5. Feature designs

### 5.1 Fetch on request + user search

*type query → Enter/Search → `SearchService.SearchAsync(query, source, exact)` → cache → (`IPackageCatalog`) → cache write → results.*

- Debounce keystrokes (300 ms) but only search on Enter/button by default (avoids hammering the source while typing). Setting `liveSearch` off by default.
- Source filter: `winget` (default), `msstore`, or `All` (results merged with `Source` shown).
- Exact mode matches the community package ID case-insensitively, or uses `--id --exact` for Store.
- Result limit: default 100, max 1000.
- The community refresh button runs `winget source update --name winget` on request; the user can then rerun the search.
- Result rows: `Name, Id, Version, Source, Match?, Installed?`; details pane fills from `CatalogPackage` (+ `winget show` on demand, cached).
- States: idle, searching, empty, error (message + "Open log"), stale-cache badge with "fetched N min ago".
- "Add by ID" field in the queue panel: verifies the id via `IPackageCatalog.GetPackageByIdAsync` (or `winget show --id … --exact` in CLI mode), then queues it.

### 5.2 Queue

- Add: multi-select in results grid → "Add to queue" (button, context menu, `Ctrl+Enter`). Item records `PackageId`, `DisplayName`, `Source`, optional `RequestedVersion`, `Scope`.
- Duplicate rule: same `(PackageId, Source)` in a non-terminal state (Queued/Running/Interrupted/Paused) → refuse with a toast; terminal items (Succeeded/Failed/Canceled) can be re-added.
- Queue UI: list order; actions: Move up/down, Remove, Retry, Cancel running, Clear finished, Pause/Resume.
- Item columns: `#`, `Name`, `Id`, `Source`, `Requested version`, `Status`, `Attempts`, `Duration`, `Message`.
- Status badges: Queued (grey), Running (blue + progress), Succeeded (green), Failed (red), Canceled (grey), Interrupted (amber).

### 5.3 Registry cache ("registries is cached")

The local data layer has two purposes:

1. **SQLite query cache** sits above the WinGet data source and stores search results, the installed list, and package details.
2. **Offline community index** is the Windows-registered Microsoft source package. Read the existing index without a network request and let WinGet/Windows update it only when requested. It is an index, not a copy of full manifests or installers. Report missing or unsupported indexes explicitly.

Cache details:

- **Search results** — key `(query, source, exact, count)` → JSON rows + `fetched_at`. TTL default 24 h (setting). Cache hit = zero source calls. Hit/miss logged and shown in the status bar.
- **Installed packages** — from `winget list` → `Id → version, available, source`. TTL default 15 min (setting). Drives the "Installed" badge and `install` vs `upgrade` wording.
- **Package details** (`winget show`) — per id, persisted with 7-day TTL (optional).

"Fetch on request" means live results and offline-catalog refreshes are never started in the background. Startup reads cache only; refresh buttons bypass/refresh.

### 5.4 Queue monitor / installer

```
          add
           ▼
        Queued ──► Running ──► Succeeded
          ▲  │        │  │
   retry  │  │        │  └──► Failed ──► (retry if attempts < RetryCount) ──► Queued
 (manual) │  │        ├──► Canceled     (user cancels current item)
          │  │        └──► Interrupted  (app closed / crash while running; set on next start)
          │  ▼
          └ Paused (queue-level flag; processor idles)
```

- Loop: while not paused/empty → take first `Queued` item → `Running` (+persist) → run winget → classify by exit code → `Succeeded` / `Failed(message, code)` / `Canceled` (+persist) → log.
- Progress: parse `%` when present; otherwise indeterminate spinner + last output line (also appended to the item log).
- Timeout: default 60 min per item (setting) → kill process tree, `Failed(timeout)`.
- Retry: default 0 automatic retries; optional 1–3 with 5 s delay. Transient classification (`network`, timeouts, source update errors) retries automatically; `already installed`, `canceled by user`, `invalid arguments` do not.
- Cancel: per-item `CancellationTokenSource`; kills process tree (`Process.Kill(entireProcessTree: true)`), waits for exit, marks `Canceled`.
- Pause: stops picking new items; running item is *not* affected (setting `pauseStopsCurrent` off by default).
- Exit during install (Q3): ask the user — *Wait for current item / Cancel current item and exit / Exit, leave winget running* (default: ask).
- Restart recovery: on load, `Running` items become `Interrupted` (unknown outcome; never auto-retry). User can Retry or Remove.
- Machine-scope installs: `--scope machine` needs elevation. Support an explicit administrator relaunch and show an elevation-needed error when appropriate.

### 5.5 Logging

| Log | Location | Content |
|---|---|---|
| App log | `%APPDATA%\WingetHelper\logs\app\app-yyyyMMdd.log` | All `ILogger` output (Info default, Debug via setting), rolling by day/size (20 MB), keep 30 days. |
| Install attempt log | `%APPDATA%\WingetHelper\logs\installs\<yyyyMMdd-HHmmss>_<sanitized-id>_<short-guid>.log` | Header (command line, item, start time), raw stdout+stderr lines (prefixed `OUT`/`ERR`), footer (exit code hex, duration). Path stored on the queue item → "Open log" button. |
| In-app viewer | Log tab | Live tail of current install (ring buffer 5 000 lines), app log tail, level filter, copy, open folder. |
| winget's own logs | `%LOCALAPPDATA%\Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState\DiagOutputDir` | "Open winget logs" button. |

Every source invocation logs operation, arguments/filters, duration, result status. Logger is a background `Channel` writer so logging never blocks the UI or the install stream.

### 5.6 Queue persistence

- File `%APPDATA%\WingetHelper\queue.json` (`--data-dir` override for portable/testing).
- Saved on: add, remove, reorder, status change, pause/resume, retry; debounced 200 ms; forced flush on exit and every 30 s if dirty.
- Atomic write: serialize to `queue.json.tmp` in the same folder → `File.Replace(tmp, queue.json, queue.bak)` (fallback `File.Move(tmp, queue.json, overwrite:true)`); keep 5 rotating backups.
- Schema version field.
- Corrupt file: move aside to `queue.corrupt-<ts>.json`, start empty, show warning.

```json
{
  "schemaVersion": 1,
  "updatedAt": "2026-12-18T11:20:00+08:00",
  "items": [
    {
      "id": "3f6b0f9c-1d2e-4a55-9a55-2c4d6c0e0a11",
      "packageId": "7zip.7zip",
      "displayName": "7-Zip",
      "source": "winget",
      "requestedVersion": null,
      "scope": null,
      "silent": true,
      "noUpgrade": false,
      "state": "Queued",
      "attemptCount": 0,
      "lastExitCode": null,
      "lastError": null,
      "lastLogPath": null,
      "addedAt": "2026-12-18T11:20:00+08:00",
      "startedAt": null,
      "finishedAt": null,
      "updatedAt": "2026-12-18T11:20:00+08:00"
    }
  ]
}
```

---

## 6. Architecture

```
Views (XAML, compiled bindings)
   ⇅ commands / INotifyPropertyChanged
ViewModels (CommunityToolkit.Mvvm)
   ⇅
Services (interfaces, constructor-injected)
   ├─ SearchService ── ICatalogCache (SQLite)
   ├─ InstalledPackagesService ─ ICatalogCache
   ├─ QueueService (observable list)
   ├─ QueueProcessor (single loop) ── IPackageInstaller ─ CliInstaller ─ IWingetRunner ─ winget.exe
   ├─ IPackageCatalog ─ SourceCatalog ─ CommunityIndexCatalog / CliCatalog
   ├─ Logging / Settings / AppPaths / ShellLauncher
   └───────────────────────────────────────────────────────────────
```

Rules:

- **UI thread never blocks on processes.** All work is async; results are posted via `Dispatcher.UIThread.Post` or an `IProgress<T>` captured on the UI thread.
- **One place for each dependency**: `IPackageCatalog` (fetching), `IPackageInstaller` (installing), `IWingetRunner` (process execution). Unit tests use fakes.
- **One gate for installs.** `SemaphoreSlim(1,1)` serializes installs. Fetches use their own gate (max 2 concurrent, newest wins, superseded searches are cancelled).
- **Queue processor** is a plain loop started after window load, stopped on shutdown; it does not own UI state; it raises events.
- **State lives in the domain**: `QueueService` owns the list; `QueueItemViewModel` is a thin adapter.

---

## 7. WinGet integration details

### 7.1 CLI commands

| Operation | Command |
|---|---|
| Verify | `winget --version` (timeout 10 s) |
| Search | `winget search --query <q> --source winget --accept-source-agreements --disable-interactivity --count <n> --nowarn` |
| Search by id | `winget search --id <q> --exact --source <s> …` |
| Installed list | `winget list --accept-source-agreements --disable-interactivity --nowarn` |
| Package details | `winget show --id <id> --exact --source <s> --accept-source-agreements --disable-interactivity` |
| Available versions | `winget show --id <id> --exact --source <s> --versions …` |
| Refresh sources | `winget source update --disable-interactivity` |
| **Install** | `winget install --id <id> --exact --source <s> --silent --accept-package-agreements --accept-source-agreements --disable-interactivity [--version <v>] [--scope user\|machine] [--no-upgrade]` |
| Upgrade (only if installed & asked) | `winget upgrade --id <id> --exact --source <s> --silent --accept-package-agreements --accept-source-agreements --disable-interactivity` |

Notes: use `ProcessStartInfo.ArgumentList` (never string concatenation); `winget install` upgrades an older install by default, `--no-upgrade` makes it install-only; `--force` only via an "advanced" toggle (off by default).

### 7.2 Process runner

```csharp
var psi = new ProcessStartInfo(wingetPath) {
    UseShellExecute = false, CreateNoWindow = true,
    RedirectStandardOutput = true, RedirectStandardError = true,
    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
};
foreach (var a in args) psi.ArgumentList.Add(a);
```

- Async line reading (`ReadLineAsync`) for stdout and stderr, merged into `(Source, Line)` events + log.
- Cancellation: `ct.Register(() => process.Kill(entireProcessTree: true))`; `await process.WaitForExitAsync(ct)`.
- Result: `WingetResult(ExitCode, StdOut, StdErr, Lines, Duration)`; never throws for non-zero exit (except missing exe).
- Locator order: `PATH` (`where.exe winget`) → `%LOCALAPPDATA%\Microsoft\WindowsApps\winget.exe` → `Get-AppxPackage Microsoft.DesktopAppInstaller` → `InstallLocation\winget.exe`. Not found → first-run guidance panel.
- Encoding fallback: UTF-8 first, then code page 437 if replacement characters dominate (verify with CJK names in Phase 1).

### 7.3 Table parser

1. Normalize: strip ANSI (`\x1B\[[0-9;?]*[A-Za-z]`), normalize line endings, drop banner lines (`Windows Package Manager v…`, `© …`), drop blank lines.
2. Header detection: regex `^Name\s+Id\s+Version(\s+Match)?(\s+Source)?\s*$`; record start index of each token.
3. Separator line `/^-{10,}$/` marks data start.
4. Row slicing by column start indexes; last column to end of line; `Trim()`.
5. Overflow fix-ups (long Name/Id): `Source` = trailing token if it matches `winget|msstore|^[A-Za-z0-9_.-]+$`; `Match` = trailing `^(Moniker|Tag|Command|ProductCode|PackageFamilyName|Name|Id): .*`; `Id` must match `^[A-Za-z0-9][A-Za-z0-9._+\-]*$`; `Version` = remaining last token; Name = the rest.
6. Empty-result lines (`No package found matching input criteria.` / `No installed package found matching input criteria.`) → empty result.
7. Unparsable lines are collected as warnings (logged + subtle warning under the grid). Never throw.

`WingetShowParser`: first line `Found <Name> [<Id>]` → name/id; then `Key: value`; indented lines append to the previous key (Tags, Release Notes). Typed `PackageDetails`.

### 7.4 Exit codes (CLI install)

- `0` = success.
- `0x8A15xxxx` = `APPINSTALLER_CLI_ERROR_*` (winget's HRESULT range, from `AppInstallerErrors.h` in microsoft/winget-cli). `0x8019xxxx` = network-related HRESULTs; `0x8007xxxx` = raw Win32 errors wrapped as HRESULT.
- `WingetExitCodes.Map(int code) → (FriendlyMessage, IsTransient, IsAlreadyInstalled, IsRebootRequired)`, built in Phase 1 from Microsoft's header (public source) + tests over a few real codes. Unknown → `0x…` hex + last 10 output lines.
- Already-installed results are treated as **Succeeded (already installed)**.

---

## 8. UI / UX design

Single window, three zones:

```
┌─────────────────────────────────────────────────────────────────────────┐
│ WingetHelper                                           _  □  ×          │
├─────────────────────────────────────────────────────────────────────────┤
│ [ Search packages…......................... ] [Search] [Refresh sources]│
│ Source [winget ▾]  [ ] Exact match   Results: 100   Fetched 3 min ago    │
├───────────────────────────────────────────────────┬─────────────────────┤
│ Name              Id              Version  Src     │ 7-Zip               │
│ 7-Zip             7zip.7zip        26.06    winget │ 7zip.7zip · 26.06   │
│ NanaZip           M2Team.NanaZip   7.0…     winget │ Publisher: Igor …   │
│ … (virtualized DataGrid, multi-select)             │ Description …       │
│                                                    │ Installed: no       │
│ [Add to queue (Ctrl+Enter)]  [Copy id]             │ [Show details]      │
├───────────────────────────────────────────────────┴─────────────────────┤
│ [Queue] [Log]                              ▶ Pause  Clear finished  ⚙   │
│ #  Name     Id            Status       Progress      Actions            │
│ 1  7-Zip    7zip.7zip     Installing   ▓▓▓░░ 52%     [Cancel]           │
│ 2  NanaZip  M2Team…       Queued       —             [Cancel] [Remove]   │
├─────────────────────────────────────────────────────────────────────────┤
│ winget 1.30.320 · data: index / CLI · queue 1/2 · cache hit              │
└─────────────────────────────────────────────────────────────────────────┘
```

- Theme: Fluent2, `RequestedThemeVariant="Default"` (follows Windows) with override setting.
- First run: winget missing → guidance panel ("Install App Installer") + "Re-check"; otherwise only the cached installed list is read.
- Error surfacing: inline banner (custom `Banner` control; Avalonia has no `InfoBar`) with severity, message, "Open log".
- Accessibility: `AutomationProperties.Name` on search box, grids, buttons; full keyboard navigation.
- Keyboard: `Ctrl+F` focus search, `Enter` search, `Ctrl+Enter` add selected, `Del` remove queue item, `F5` refresh installed list, `Esc` cancel running install (with confirmation), `Ctrl+L` Log tab.
- Localization: English UI only for now; strings via `Resources.resx` (Q4).
- Settings window: data directory, cache TTLs, max results, default source/msstore, silent default, default scope, retry count, install timeout, log retention, on-exit-during-install behavior, theme, "Clear cache", "Open logs", "Open winget logs", "Refresh sources".

---

## 9. Data and file locations

| Path | Purpose |
|---|---|
| `%APPDATA%\WingetHelper\settings.json` | Settings (schemaVersion, atomic write like queue). |
| `%APPDATA%\WingetHelper\queue.json` (+ `.bak`, `.corrupt-*`) | Queue. |
| `%APPDATA%\WingetHelper\catalog.db` | SQLite cache (WAL). |
| `%APPDATA%\WingetHelper\logs\app\` | App logs. |
| `%APPDATA%\WingetHelper\logs\installs\` | Per-attempt install logs. |
| `%APPDATA%\WingetHelper\logs\crash-*.txt` | Fatal exception dumps. |

SQLite schema:

```sql
CREATE TABLE search_cache (key TEXT PRIMARY KEY, query TEXT NOT NULL, source TEXT NOT NULL,
                           exact INTEGER NOT NULL, fetched_at TEXT NOT NULL, payload TEXT NOT NULL);
CREATE TABLE installed_cache (id TEXT PRIMARY KEY, name TEXT, version TEXT, available TEXT,
                              source TEXT, captured_at TEXT NOT NULL);
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT);
-- schema version in meta; prune rows older than TTL on startup and after writes
```

---

## 10. Testing strategy

| Level | What |
|---|---|
| Unit — parser | Table parser on captured fixtures: normal search, msstore (no Source column), `Match` empty, overflow, banner lines, no-results line, CJK names, list output, empty input. Show parser on captured output. |
| Unit — exit codes | Table-driven over documented codes + unknown code. |
| Unit — queue | Repository round-trip, atomic replace, corrupt-file recovery, schema version; state machine with fake `IPackageInstaller`: sequence, failure, retry, cancel, pause, restart recovery. |
| Unit — cache | SQLite round-trip, TTL expiry, prune, parallel writes (WAL). |
| Unit — search service | With fake `IPackageCatalog`: cache hit/miss and dedupe of in-flight searches. |
| Headless UI | Avalonia.Headless: window loads, results bind, add-to-queue updates count. |
| Integration (opt-in, `[Trait("Category","Integration")]`) | Real `winget search/list/show`; skipped if winget not found. |
| Manual smoke (Phase 6) | Install a small portable package (`7zip.7zip`), cancel mid-install, kill app mid-install and reopen (Interrupted), corrupted queue file, unavailable winget, elevated run. |

No automated test runs `winget install` except explicit manual/VM runs.

---

## 11. Milestones

| Phase | Deliverable | Acceptance criteria |
|---|---|---|
| **0 — Scaffold** | Solution, projects, packages, `.gitignore`, `build.cmd`, README stub, `THIRD-PARTY-NOTICES` | `dotnet build`/`test` clean; Avalonia window runs. |
| **1 — Data source** | Official community index, Store `CliCatalog`, `WingetCapabilities`, exit codes, parsers, locator, runner | Community index and Store search work; `winget list` and `winget show` parsed; non-ASCII names decoded correctly; failures are surfaced. |
| **2 — Cache** | SQLite cache, `SearchService` (cache-first, TTL, dedupe, refresh), installed service | Second identical search → 0 source calls; Refresh → 1; TTL expiry; clear; installed badge. |
| **3 — Queue domain + logging** | Queue models, JSON repo, `QueueService`, `QueueProcessor`, logging, per-install logs, exit-code mapping, fake-installer tests | Strictly in order; transitions persisted; failure → message + log path; cancel kills; restart → Interrupted; logs written. |
| **4 — UI** | Main window (search/results/detail/queue/log), commands, badges, banners, keyboard, theme | End-to-end with real winget: search → add → install a portable package → Succeeded with log; errors visible; empty/loading states; data-source indicator correct. |
| **5 — Settings + polish** | Settings window, first-run check, about dialog, status bar, accessibility pass | Settings persist; cache/logs/refresh buttons work; theme switch; no UI stalls during install. |
| **6 — Hardening + release** | Shutdown behavior, single-instance mutex, timeout, crash handler, README, `publish.ps1` (self-contained single-file win-x64), version 0.1.0 | Manual smoke passes; published exe runs without SDK; README covers requirements and usage. |

Each phase ends with: build clean, tests green, changelog entry, and (from Phase 4) a manual UI check.

---

## 12. Risks and mitigations

| # | Risk | Mitigation |
|---|---|---|
| R1 | **`dotnet restore` fails in the agent shell** (see §1). Blocks *my* ability to build/test autonomously. | `build.cmd` sets the missing env vars and calls `dotnet`; still fails in the agent host. Real fix: the user runs `build.cmd` from a normal terminal; logs land in `artifacts\build.log` and I read them (Q7). Not a project defect: a plain user terminal is expected to restore normally (PowerShell 5.1 resolves the folders; a fresh user process gets the full environment). Not yet verified from the agent host because launched processes inherit the sanitized environment. |
| R2 | The internal SQLite schema and CLI output can change between WinGet versions. | Validate index columns; test captured CLI outputs; surface errors and parsing warnings. |
| R3 | Windows x64 build and publishing assumptions. | Keep project runtime identifiers and publish scripts consistent. |
| R6 | Concurrency: winget CLI has internal locks; search during install may block ("another instance"). | Global gates; search waits with 3 s timeout then shows "winget busy: installing X"; retry once. Verify in Phase 1. |
| R7 | UAC / machine-scope installs fail silently with redirected stdio. | Default scope unset; detect elevation-needed exit codes; offer administrator relaunch. |
| R8 | Killing winget mid-install can leave an installer half-finished. | Cancel = explicit user action with confirmation; on exit default *ask* (Q3); document best-effort. |
| R9 | Output encoding/locale differences (CJK names). | UTF-8 first, code-page fallback; fixtures with CJK names; header regex locale-tolerant. |
| R10 | Cache staleness confuses users. | "Fetched N min ago" + stale badge + Refresh; TTL configurable; clear button. |
| R11 | Avalonia 12 API drift vs. docs/templates. | Pin 12.2.2; templates as baseline; fix against actual package API. |
| R12 | Supply-chain hygiene (third-party NuGet). | Only Microsoft-owned packages for WinGet integration; run `dotnet list package --vulnerable` in `build.cmd`; lock file (`packages.lock.json`) with `RestorePackagesWithLockFile`; THIRD-PARTY-NOTICES. |

---

## 13. Resolved decisions

1. **Registry/cache**: use a local cache and the Windows-registered official community SQLite index for offline search; the index is not a full manifest mirror.
2. **Elevation**: support machine-scope installs via an administrator relaunch.
3. **Closing the app while an install runs**: ask each time.
4. **UI language**: English only.
5. **msstore**: include as a searchable source, hidden by default.
6. **Install path**: use the CLI now.
7. **Build workflow**: the user will run VS Code tasks and share results; no terminal build is assumed unless VS Code tasks require agent execution.

Also worth deciding later (not blocking): live search as you type (default off), tray icon, and "upgrade all" tab.

---

## 14. First implementation steps after approval

1. Finish CLI installed-list and details support, locator, exit-code mapping, and parser tests (Phase 1).
2. Implement the remaining cache (Phase 2), queue domain, persistence and logging (Phase 3).
3. Implement UI (Phases 4–5), then hardening and release (Phase 6).

---

## 15. Sources

- winget-cli repository: https://github.com/microsoft/winget-cli (`doc/Developing.md`, `doc/specs/#888 - Com Api.md`, `doc/specs/Configuration-COM-API.md`)
- Microsoft.WindowsPackageManager.ComInterop (NuGet): https://www.nuget.org/packages/Microsoft.WindowsPackageManager.ComInterop (1.29.380 stable; 1.30.100-preview)
- COM API spec text: https://raw.githubusercontent.com/microsoft/winget-cli/master/doc/specs/%23888%20-%20Com%20Api.md
- UniGetUI (consumer reference): https://github.com/Devolutions/UniGetUI (`src/UniGetUI.PackageEngine.Managers.WinGet/ClientHelpers/NativeWinGetHelper.cs`, `src/WindowsPackageManager.Interop/`)
- Avalonia 12.2 release notes: https://avaloniaui.net/blog/release-12-2
- Avalonia 12 breaking changes: https://v11.docs.avaloniaui.net/docs/avalonia12-breaking-changes
- winget-cli-restsource (custom sources; out of scope): https://github.com/microsoft/winget-cli-restsource
- SubZeroDev.WinGet (community COM wrapper; reference only): https://www.nuget.org/packages/SubZeroDev.WinGet/
