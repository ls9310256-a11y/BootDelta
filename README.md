# BootDelta

[简体中文](README.zh-CN.md) · Windows x64 · C# / WPF · MIT

**What changed at startup after that reboot?** Save a local snapshot, then compare it with a fresh scan. BootDelta separates startup configuration from observed activity. It never changes a service, edits a registry value or launches a scheduled task.

![Comparison of synthetic Windows startup records](docs/comparison-en.png)

In this demo, **Atlas Sync** still runs after its startup setting changes to Manual. **Cedar Print**, by contrast, starts on demand while its setting stays Manual. The first appears under **Config**, the second under **State only**. All demo names are fictional.

## Build and try it

Use 64-bit Windows 10 or 11 with .NET Framework 4.8 or newer. The build uses the .NET Framework compiler shipped with Windows. No NuGet restore, Visual Studio, background agent or admin prompt is needed.

1. Download the source ZIP and extract it, or clone the repository.
2. Review and double-click **build.cmd** in the extracted folder. The compiler produces **dist\\BootDelta.exe**. This build does not use PowerShell.
3. Double-click the executable to scan your PC, or try the fictional example from a terminal in the project folder.

```powershell
.\dist\BootDelta.exe --demo
```

The demo reads fictional fixtures. Start **BootDelta.exe** without arguments for a live scan. The executable is portable and unsigned. The repository distributes source, tests and sample screenshots.

## Check a reboot or software update

1. Select **Save snapshot** before you restart Windows or update a program. Choose a new file in a private local folder.
2. Afterward, reopen the app under the same Windows account. Select **Compare snapshot** and pick the earlier `.bootdelta.json` file. This starts a fresh scan.
3. Filter by **Config** to find additions, removals and setting changes. **State only** isolates activity changes where the tracked settings stayed the same. Click a row to inspect its details.
4. **Refresh** preserves your baseline. **Close comparison** returns to the current inventory.

Timestamps in the interface use local time. The two boot times help distinguish a new operating system session from a refresh. The app does not verify machine identity. Compare snapshots only from the same PC, user and permission level.

## Coverage in 0.1.0

| Source | What is compared | Limits |
| --- | --- | --- |
| Windows services | Startup mode, delayed start and observed state | Groups matching per-user instances under a template. Conflicting instances show Mixed. Drivers are excluded. |
| Scheduled tasks | Enablement, trigger type and switch, start boundary, daily interval, repeat interval, last run relative to boot | Includes readable hidden tasks. Skips the Microsoft Windows system subtree. Does not compare actions, arguments, end boundaries, detailed weekly or monthly calendars, or prove successful execution. |
| Sign-in entries | Current-user and machine Run value names including 32-bit machine entries, plus observed StartupApproved flags | Flags are hints. Confirm them in Windows Settings. Does not scan RunOnce, startup folders or packaged apps, or infer process activity. |

A newly observed item might have been hidden by earlier permissions. If a source reports a collection error, missing entries on that side are marked **Unverified**. Windows may silently hide items, so use the same access level. A zero-change result covers only the fields above.

## Privacy and testing

No network requests, telemetry, autostart registration or background monitoring. Scans stay in memory until you save. Snapshot files are plain JSON. They contain software and task names, task folders, rule summaries, timestamps and stable comparison keys. Some identifiers are masked, but custom labels may still identify you. **Keep real snapshots private.** The reader accepts schema 1 files up to 16 MiB. Saves refuse to overwrite an existing file.

For development, run `.\build.ps1 -Test` in PowerShell 7 under your usual script policy. This runs offline checks for comparison, snapshot parsing and WPF interactions. To exercise the collectors locally, use a new private path for each run.

```powershell
.\build.ps1 -Test -LocalCapture "$env:TEMP\BootDelta-$([guid]::NewGuid()).bootdelta.json"
```

For a bug report, include your Windows version, the expected change and a fictional example. Please omit real snapshots, system logs and screenshots of your installed software. Contributions should preserve read-only collection and include a failing example for any comparison bug.

## Implementation notes

BootDelta uses [Win32_Service](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-service), [Task Scheduler](https://learn.microsoft.com/en-us/windows/win32/taskschd/taskfolder-gettasks) and [Run keys](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys). [Per-user service names](https://learn.microsoft.com/en-us/windows/application-management/per-user-services-in-windows) can vary across sessions. BootDelta checks the service type before folding a suffix into its template.

For broader startup coverage, see [Sysinternals Autoruns](https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns) and the [AutoRuns PowerShell module](https://github.com/p0w3rsh3ll/AutoRuns). Neither is a dependency.

[MIT license](LICENSE)
