# Changelog

## v1.0.0-rc.1

- Preserved the byte-exact Fontshare license during Windows checkout and added release verification for Satoshi and Setup metadata.
- Hardened Codex App Server parsing against malformed escaped Unicode. The companion handshake now reports the running application version.
- Strengthened Windows CI with locked NuGet advisory checks, build and installer evidence artifacts, and a tag check against the committed project version. Draft creation requires a manually dispatched tagged run.
- Updated the repository's product information, issue and pull request forms, dependency notices, and production release checklist.

The candidate uses manual updates. Public distribution awaits font packaging clearance, trusted signing and direct feed validation. [Release checklist](RELEASE_CHECKLIST.md) · [Windows compatibility](COMPATIBILITY.md)

## v0.9.0 release candidate

- Froze product scope and kept Codex as the sole live provider.
- Bounded App Server JSON-RPC frames, made input decoding stricter, and expanded protocol and updater rejection tests. [Source security review](SECURITY_AUDIT.md)
- Added storage inventory and conservative cleanup, preserved recovery slots and required confirmation for removing older upgrade backups. Added release checks, compatibility notes, issue templates and contribution guidance.

### Verified on Windows 11 26H2

- Actual per-user upgrade from the installed v0.8.0 shut down the original running instance through the maintenance handshake. Setup retained preferences and startup registration. The database passed `quick_check`, and all 714 observations and the existing notification deduplication record survived. Onboarding stayed closed and both taskbars hosted clipped native indicators at 100% DPI.
- The application suites passed. Isolated installer fixtures covered fresh installation, interrupted extraction, failed activation and metadata rollback, safe legacy and other retained slots, junction rejection, incompatible schema refusal, uninstallation with data retention, and reinstall.
- SHA-256, portable archive paths, and the CycloneDX inventory passed release verification. The separate locked online NuGet review reported no advisories. Demo screenshots were captured over a neutral backdrop. Production signing, hosting and hosted CI remain open.
- The Storage page showed local inventory and the backup deletion confirmation was cancelled. The Connection page replaced the App Server without restarting the installed monitor.
- The 125-minute capture kept both native indicators across all 473 measured samples. A closed-window interval was compared with v0.8.0. [Performance report](PERFORMANCE.md)
- Windows mixed DPI at 100%/125%, auto-hide recovery, Win+D, Alt+Tab, Print Screen, Snipping Tool, and 125% text sizing were tested on the installed release. Prior display and text settings were restored.
- The installed process recovered its primary native host after Explorer restarted. The extracted portable ZIP completed Turkish onboarding in demo tray-only mode without creating a native widget.

## v0.8.0

- Applied Kesila Studio branding and the supplied Kesila mark to the app, Setup, shell registration and notification area.
- Added optional first-run setup and an English and Turkish interface. Existing profiles retain their settings and can reopen setup from General.
- Added actionable connection guidance, a native taskbar check, privacy-filtered diagnostic fields, and product information and licenses in About.
- Hardened signed-update parsing and artifact URL checks. Kept production signing and update services disabled for local distribution. Added the [user guide](USER_GUIDE.md), [security model](SECURITY.md), and [privacy notes](PRIVACY.md).

### Verified on Windows 11 26H2

- The installed v0.7.0 process closed through the maintenance handshake. Setup started one installed v0.8.0 instance and registered Kesila Studio and the branded executable in Installed Apps and the Start menu. The existing preferences were unchanged, startup followed the new path, and onboarding stayed closed. The new instance attached to both native taskbars at 100% scaling.
- The upgraded SQLite database passed `quick_check` and contained every row in the installer backup, including 408 quota observations and one notification deduplication record.
- The locked release build passed settings, localization, SQLite, quota protocol, provider lifecycle, and signed-update checks. Installer fixtures covered Turkish setup messages, graceful shutdown and refusal, activation rollback, downgrade and future-schema refusal, uninstall retention, and reinstall.
- The online direct and transitive NuGet advisory check completed without advisory warnings. The published SBOM contains the 19 locked libraries, the .NET runtime, and Satoshi Variable. The local Git repository has no configured remote.
- The extracted portable release completed Turkish onboarding using the native controls in tray-only mode. The installed 1,810-second dual-taskbar profile retained both widgets across all 182 samples, with the flyout, Settings, and onboarding closed. [Performance comparison](PERFORMANCE.md)
- English onboarding reopened from General and could be skipped. The Connection check reported the native host count on the currently active display. The flyout and Settings closed through three repeated cycles. Both quota labels and the flyout menu remained visible at 125% Windows text size and in the Aquatic contrast theme. The Aquatic test produced the high-contrast backdrop event and Escape closed the flyout. The original Windows settings were restored.
- Win+D, Alt+Tab, Print Screen, and Win+Shift+S preserved the hosted widget on the active primary display. The installed monitor found the registered Codex Desktop package and connected.
- Native Save dialogs exported CSV and JSON history and a schema 3 diagnostics report. The diagnostics report contained only the expected provider, taskbar, version and event fields. With Windows animations off, the published demo expanded and collapsed History without intermediate resize frames.

Production signing, live update hosting and GitHub-hosted CI remain open. Verification covered Windows UI Automation and keyboard controls. A narrated walkthrough, a full sign-in cycle and physical monitor hot-plug remain unverified for this release.

## v0.7.0

- Added a self-contained Windows x64 installer with per-user registration, Start menu launch, optional startup and launch after setup, and a default of preserving data on uninstall. The portable ZIP remains available.
- Added a versioned payload directory, pre-upgrade backup, maintenance handshake, and compatibility checks before upgrade. Setup protects a running legacy monitor by requiring it to exit first.
- Added an Updates settings page and a signed stable/beta update client with an explicit installation decision. Local builds use manual distribution while production hosting and signing are unavailable.
- Switched application text to Satoshi Variable with system fallback. Added locked build inputs, local artifact checksums, dependency notices, a CycloneDX SBOM, and an opt-in draft release workflow.

### Windows 11 26H2 verification

- The installer ran per user without administrative install mode. It safely refused to upgrade while stock v0.6.0 was running, and cancelling the interactive wizard left the product unregistered. Setup then installed into a versioned folder, created a Start menu shortcut and Installed Apps entry, and backed up preferences and SQLite data. The upgrade kept 384 observations, one alert deduplication record, and the existing preferences in the reference run.
- Explorer launched the corrected installed package from its Start menu shortcut. It displayed both live quotas through the existing Codex Desktop sign-in and attached to both 100% DPI taskbars. The Acrylic flyout passed the top-edge check and Escape dismissal on both displays. Setup safely exchanged a running v0.7.0 instance for the replacement. Default uninstall and reinstall preserved the settings, 392 observations and one deduplication record in the later check.
- The installed executable registered and removed its Run command. The original enabled startup preference was restored. The Updates page showed Stable and v0.7.0, displayed the manual-download state, and saved the manual check time. The extracted portable ZIP opened its Acrylic flyout in demo tray-only mode and shut down through the maintenance request.
- Automated tests passed for settings, SQLite history, Codex App Server protocol, provider lifecycle, and signed updates. An isolated Windows installer fixture also passed rollback on activation failure, uninstall with data retention, reinstall, and refusal to install over a newer schema or version.
- Stock v0.6.0 ran on both Windows taskbars for the 30-minute release baseline. Memory categories, CPU, live reconciliation activity, and tracing limits are in the [performance report](PERFORMANCE.md).

Production signing, a live update feed, hosted CI execution, and an interactive sign-in cycle from the installed v0.7.0 path remain open. Local dependency restore used locked packages while the online NuGet advisory source was unreachable. [Distribution procedures](DISTRIBUTION.md)

## v0.6.0

- Moved Codex discovery and App Server communication behind an independently managed provider. Existing installations retain the Codex-first flyout, taskbar layout, and appearance fixes.
- Added provider lifecycle controls and status. The flyout can select one provider or show an overview when multiple providers are enabled. The taskbar renders the preferred provider's primary windows.
- Updated settings and SQLite history for provider identity. The database migration keeps existing Codex observations and alert deduplication keys. History and diagnostics exports include provider IDs.
- Evaluated Claude Code's documented access. Its status-line quota fields require a model response in an active session. Codex remains the only live provider. [Claude Code status-line contract](https://code.claude.com/docs/en/statusline#rate-limit-usage)
- Published a self-contained Windows x64 ZIP. Settings, protocol, history migration, and fake-provider lifecycle tests passed. See the [matched stock-build performance comparison](PERFORMANCE.md).

### Verified on Windows 11 26H2

- Two matched stock-build profiles each captured 30 minutes of closed-window idle operation. App Server median working set was 120.16 MiB on v0.4.0 and 120.50 MiB on v0.5.2. About 17 MiB was private resident in each run. [Measurement details](PERFORMANCE.md)
- The v0.6.0 upgrade preserved all 294 existing observations and one alert deduplication record. The migrated database passed SQLite `quick_check`.
- Disabling Codex stopped its App Server and a disabled relaunch created no child process. Re-enabling created one child, and Reconnect replaced it. A live App Server read returned both quota windows.
- The current-user startup command registered, launched the release with `--startup`, and was removed. Explorer confirmed a labeled test notification via `NIN_BALLOONSHOW`.
- Repeated Light, Dark, and System changes from the anchored flyout passed in the extracted release.
- Codex History expanded from 352×292 to 352×532, supported keyboard quota and range selection, and collapsed again without scrollbars. With Windows reduced motion active, expansion and collapse reached their new size with no sampled intermediate heights.
- A separate simulated-provider fixture passed the provider settings, taskbar selection, combined flyout overview, and chart selection for a custom-duration quota window. The release contains only the real Codex provider.
- The extracted release exported provider-tagged CSV and JSON and a diagnostics report containing the expected allowlisted fields. The final Explorer-launched app connected to Codex and hosted both native taskbar indicators. The Acrylic top-edge check and Escape dismissal passed on both monitors.

A complete Windows sign-out and sign-in cycle, physical monitor hot-plug, high-contrast combinations, and a live quota-triggered alert in v0.6.0 remain unverified.

## v0.5.2

- Removed the black one-pixel line across the quota flyout by disabling WinUI's extended title bar for that window. Desktop pixel checks confirmed the top row matched the Acrylic surface on both taskbar displays. The flyout still opened from both indicators and dismissed with Escape.
- The user reported successful Windows startup and successful taskbar widget activation after the secondary monitor became available later. This is historical user-reported verification of startup and delayed activation. Physical monitor hot-plug remains open.

## v0.5.1

- Fixed a WinUI crash during live theme changes. The Acrylic controller now keeps the configuration created when its window connects. This avoids asking WinUI to rebind the backdrop from a theme callback with a transient window target.
- The extracted Windows x64 release passed repeated Light, Dark, and System theme switches from Settings opened via the quota flyout, with both default and customized Acrylic. Settings, history, and App Server protocol checks passed on Windows 11 26H2.

## v0.5.0

- Added a dedicated WinUI settings window with live appearance and taskbar previews. Versioned preferences migrate the previous startup, executable, retention, and alert settings. Reset requires confirmation.
- Added widget sizes, display modes, icon and placement options, and single-display or simultaneous taskbar hosting through Deskband11Lib. The tray remains available when a taskbar cannot accommodate a widget.
- Added CSV and JSON history exports, confirmed local history clearing, configurable thresholds, and clearer chart reset and gap details. Clearing observations preserves the durable alert ledger.
- Added connection metadata, reconnect and automatic discovery controls, a 60–180-second reconciliation setting, and a privacy-filtered diagnostics export.
- Published a self-contained Windows x64 ZIP.

### Verified on Windows 11 26H2 x64, build 26300.9974

| Check | Observed result |
| --- | --- |
| Extracted release and settings | The extracted executable, managed assemblies, and application PRI matched the published files. All eight settings sections opened. The extracted build applied theme, Acrylic, motion, and indicator options in the running app. The selected theme survived a full process relaunch. |
| Native taskbar hosting | At 100% DPI the build attached to primary and secondary Explorer taskbar HWNDs simultaneously, with a visible clipped child inside each taskbar. Toggling all-display mode off removed the secondary child. Expanded size updated the primary child in place after rehosting. |
| Mixed-DPI change | Both widgets stayed hosted while the secondary display changed from 100% to 125% and back. The secondary widget was recreated at the right DPI each time, and the primary widget retained its HWND and 100% DPI. |
| Tray-only fallback | Windows resolved the notification-area icon’s location. The flyout opened and the monitor created no taskbar child HWND. |
| Shell regression | File Explorer launched the extracted executable, which located the registered Codex Desktop installation. The same monitor process acquired a replacement taskbar child after Explorer restarted. Win+D, Alt+Tab, Print Screen, and Win+Shift+S preserved hosting. Escape dismissed the 352×292 flyout. |
| Startup and history safeguards | Settings registered and removed the current-user Run command for the extracted executable. A clear-history confirmation was opened and cancelled on the desktop. The automated history checks exercised deletion and preservation of the alert ledger in an isolated database. |
| History and diagnostics exports | Settings opened from the quota flyout menu. The native Save dialogs exported real observations for both quota windows in CSV and JSON. The diagnostic report contained only the expected connection metadata and event fields. |
| Analytics flyout | The published demo opened at 352×292, expanded to 352×532, and returned to the original size at 100% DPI. Both quota windows and all four ranges were available, the chart supported keyboard selection, and the expanded panel had no scrollbar. |
| Windows notifications | Windows was accepting notifications, and Explorer acknowledged display of a labeled test alert with `NIN_BALLOONSHOW`. The threshold logic and durable deduplication passed automated checks. |
| Settings, protocol, and history checks | Settings migration, persistence, reset, and schema handling passed, along with protocol and SQLite history checks. A live, read-only App Server check returned both official quota windows using the existing sign-in. |

### Settings idle sample

Two consecutive 20-second idle samples used the same v0.5.0 monitor and App Server on the primary taskbar, first with Settings open and then after its HWND closed. CPU is expressed as a percentage of one core. Memory values are readings at the end of each sample.

| Process | Settings open CPU | Settings closed CPU | Working set open / closed | Private memory open / closed |
| --- | ---: | ---: | ---: | ---: |
| Monitor | 1.64% | 1.25% | 169.3 / 171.2 MiB | 122.2 / 123.6 MiB |
| Codex App Server | 0.00% | 0.00% | 394.6 / 394.6 MiB | 26.0 / 26.0 MiB |

The Settings HWND closed. Process memory did not return to its earlier reading over this interval. These short samples did not span scheduled reconciliation and do not replace the longer v0.4.0 profile below.

### Remaining coverage

Full sign-out and sign-in, physical monitor hot-plug, and notifications triggered by real threshold crossings remain open. The startup check covered registration and removal without signing out the interactive Windows session. The current build’s high-contrast event subscription was unavailable on this Windows installation. The application uses native settings messages as a fallback, and broader accessibility combinations remain to be tested.

## v0.4.0

- Added SQLite history for both official quota windows, gap and observed reset markers, configurable retention, and durable per-window alert deduplication.
- Added optional native history charts for 5-hour, 24-hour, 7-day, and 30-day views. Recent consumption, quota change, unusual pace, and exhaustion forecasts use observed percentage changes and remain separate from official quotas.
- Added opt-in Windows alerts at 25%, 10%, 5%, exhaustion, and observed reset. Kept the Deskband11Lib taskbar indicator and default Acrylic window size.
- Kept chart creation on demand, avoided hidden flyout rendering and duplicate SQLite rows, and reduced the layout refresh frequency from 600 ms to one second.
- Published a self-contained Windows x64 ZIP.

### Verified on Windows 11 26H2 x64, build 26300.9974

| Check | Observed result |
| --- | --- |
| v0.3.0 shell regressions | The original monitor process survived an Explorer restart and acquired a replacement child HWND. Physical Win+D, Print Screen, and Win+Shift+S preserved hosting. The actual secondary taskbar contained the widget at 100%, 125%, and 150%, and the primary taskbar contained it after restoration. The widget matched the taskbar in light and dark modes. Display settings and theme were restored. |
| Executable picker and startup | The v0.3.0 native picker saved the actual packaged CLI and the monitor reconnected. The startup toggle wrote the correct Run command, and the published executable launched through that command. The original registry values were restored. |
| Packaged release | The extracted v0.4.0 executable started from Explorer, selected the registered Desktop package, read real 5-hour and weekly quotas, and hosted its widget directly in Explorer's primary taskbar. |
| External usage propagation | A real 5-hour remaining percentage dropped with the official deadline unchanged during the profile. The monitor received the update on periodic reconciliation without sending a model request. A particular external turn and live push delivery were outside that observation. |
| Live SQLite | Both quota windows were stored and the database passed `PRAGMA quick_check`. A five-hour rollover was recorded with a recovered remaining percentage, a passed previous deadline, and a new future deadline. |
| Analytics flyout | The extracted demo opened from the widget at 352×292, expanded to 352×532, and collapsed to 352×292 at 100% DPI. Both window selectors, all four time ranges, and the chart's accessible element were present. The expanded flyout had no scrollbar or clipping in that check. |
| Windows notification preferences | Calling the exact published notification method for a sample alert returned false while Windows reported that the user was away. No notification was submitted in that state. |
| Automated checks | Protocol and history tests passed with sparse coverage, stale data, reconnection, elapsed-time estimates, gap and rollover handling, retention, threshold crossing, and alert deduplication across reopen. |

### Idle performance

The v0.4.0 release was sampled for nearly 35 minutes on the primary taskbar. Excluding all logged flyout-open intervals left **33 minutes 35 seconds** of idle samples in one monitor and App Server process pair. App Server I/O showed activity at the regular reconciliation cadence. The before sample used the already-running v0.3.0 primary monitor for 70 seconds before Explorer restarted. Memory figures are medians and CPU is an average expressed as a percentage of one core.

| Process | v0.3.0 working set | v0.4.0 working set | v0.3.0 private memory | v0.4.0 private memory | v0.3.0 CPU | v0.4.0 CPU |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Monitor | 257.1 MiB | 229.0 MiB | 185.5 MiB | 171.9 MiB | 1.20% | 0.63% |
| Codex App Server | 91.8 MiB | 119.5 MiB | 23.6 MiB | 27.1 MiB | 0.067% | 0.019% |

The v0.4.0 monitor working set ranged from 191.9 to 241.3 MiB. Its median was below the warm v0.3.0 sample and above the earlier 193 MiB spot reading. These measurements include different process lifetimes and normal Windows desktop activity. Repeat measurements are needed to separate OS residency from application allocations.

### Remaining coverage

Startup removal through the menu and a complete Windows sign-in cycle were outside the successful checks. Expanded analytics at higher DPI and live notification delivery through a real threshold with alerts enabled remain open. Tests use simulated threshold crossings and verify the deduplication policy. The live rollover occurred with notifications disabled.

## v0.3.0

- Fixed Codex Desktop discovery for File Explorer launches by resolving the current user's registered package. Added a native picker, a saved executable preference, an automatic discovery reset, and reconnection when Codex becomes available.
- Preserved Deskband11Lib taskbar hosting and the tray fallback. Added a transparent taskbar surface, a compact terminal mark, and paired quota meters beside the notification area.
- Reworked the flyout with Thin Desktop Acrylic, rounded quota bars, larger percentages, opening and closing animations, and a compact settings menu.
- Published a self-contained Windows x64 ZIP.

### Validation on Windows 11 26H2 x64

- Reproduced v0.2.0's `codex_cli_missing` in a process started by Explorer. The published v0.3.0 candidate was started from the File Explorer folder view, had `explorer.exe` as its parent, and used the registered package to read both quotas and their reset timestamps without another login or a model request.
- The executable from a fresh extraction of the final ZIP was launched by Explorer in tray-only mode and completed a signed-in read through the registered Desktop package.
- The redesigned taskbar window remained a child of the primary Explorer taskbar beside the notification area. Windows UI Automation reported both quota percentages. The redesigned flyout rendered both quota cards without scrollbars at 100% DPI. Windows reported an active Acrylic controller. The v0.3.0 frame fix cleared the Win32 dialog-frame style that was present in the initial rendering.
- The Windows protocol checks exercised parsing, sparse notifications, stale data, automatic reconnection, and immediate source switching. The live test also passed with the Codex package directory removed from the test shell's PATH.
- During a 20-second sample with the flyout closed, the monitor used 193 MiB working set and 137 MiB private memory, with 2.26% of one CPU core. Its Codex App Server used 89 MiB working set and 25 MiB private memory, with no measured CPU time in that sample. This sample did not span the two-minute reconciliation interval.

### Follow-up verification

The v0.4.0 regression pass completed the v0.3.0 checks for alternate monitor hosting, DPI, theme changes, Explorer recovery, the executable picker, and Windows shortcuts. It also confirmed startup registration and launch with the configured command. Startup removal through the menu and a full sign-in cycle remain open.
## v0.2.0

- Replaced the Python proof of concept with a native C# .NET 10 and WinUI 3 app. The original source and documentation remain under `legacy/v0.1.1`.
- Added a Deskband11Lib taskbar indicator with simultaneous 5-hour and weekly meters and a Windows notification-area fallback.
- Added an anchored Desktop Acrylic flyout, reset countdowns, per-user startup, single-instance handling and local structured logs.
- Added persistent Codex App Server connectivity, rate-limit notification handling, snapshot reconciliation and stale-value rendering.

### Verified on Windows 11 26H2 x64, build 26300.9974

| Check | Observed result |
| --- | --- |
| Real Codex account | The installed, signed-in App Server returned both quota windows with reset timestamps. The published flyout displayed the live values and countdowns. |
| App Server notifications | The simulated server test exercised handshake, read, a pushed sparse update, manual refresh and stale data after rejection. Live notification delivery was outside this test. |
| Primary and secondary taskbars | The process owned a child HWND under each selected Explorer taskbar. On the tested primary layout, the indicator bounds did not intersect the 13 visible Explorer buttons and list items enumerated by UI Automation. |
| Explorer restart | Explorer’s process and the widget HWND changed. The same monitor process reattached and registered its notification icon again. |
| Scaling | The primary widget reattached inside Explorer at 100%, 125% and 150%. Windows reported 96, 120 and 144 DPI. The original display setting was restored. |
| Flyout and Windows shortcuts | Widget click opened the anchored panel. Escape and an outside click dismissed it. Win+D and Alt+Tab preserved the widget. Print Screen and Win+Shift+S opened the Snipping Tool overlay. |
| Light and dark modes | The flyout rendered distinct light and dark palettes with Windows transparency enabled. The original Windows theme was restored. |
| Auto-hide and fullscreen | The indicator followed the taskbar as it hid and reappeared. A borderless fullscreen window covered the indicator’s screen position. |
| Fallback and lifetime | Clicking the monitor icon in the Explorer overflow menu opened the tray-only flyout without a taskbar child. A duplicate exited. The Exit button ended the app cleanly. The startup checkbox wrote and removed the current user’s Run entry. |
| Legacy and distribution | All five prototype tests passed. The x64 app published self-contained and ran from the extracted distribution ZIP. |

See the [roadmap](ROADMAP.md) for remaining validation across shell configurations and accessibility settings.
