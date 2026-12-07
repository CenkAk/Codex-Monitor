# Kesila Codex Monitor v0.9.0

A Windows 11 taskbar monitor for the official 5-hour and weekly Codex quotas. Its compact indicator and Acrylic flyout show live remaining percentages and reset times. Usage history is stored locally. Kesila Studio publishes the independent application.

[Quota flyout with simulated data](docs/screenshots/quota-flyout-demo.png) · [Settings in demo mode](docs/screenshots/settings-demo.png)

## Run on Windows 11

On Windows 11 24H2 or later, run the x64 Setup executable to install for your Windows account. Setup creates a Start menu shortcut and an Installed Apps entry. It preserves your startup preference by default and offers to launch the monitor after installation. If a portable v0.6.0 instance is open, choose **Exit monitor** before continuing with Setup.

For a portable copy, extract the Windows x64 ZIP to a permanent folder and open `KesilaCodexMonitor.exe` from File Explorer. Keep the extracted files together. Both distributions bundle .NET 10 and the Windows App SDK and use the same per-user settings and history. Keep one copy running at a time.

The monitor detects registered Codex Desktop and supported CLI installations. It reads quota data with your existing Codex sign-in. In **Settings → Connection**, you can choose an executable, restore automatic discovery, reconnect, or adjust the reconciliation interval from 60 to 180 seconds. The page shows the connection status, discovery source, and last successful update.

Optional first-run setup guides new users through the Codex connection, display selection, theme, startup, and alerts. Existing installations keep their preferences and open normally. Reopen setup in **Settings → General**, where you can also choose English, Türkçe, or the Windows language. Restart the monitor to apply a language change.

Codex is the only live provider in this release and starts enabled. Turn off **Enable Codex** under **Settings → Connection** to stop its background App Server. The taskbar and history remain available with the connection disabled. See the [provider feasibility notes](ARCHITECTURE.md#claude-code-feasibility) for the Claude Code decision.

- **Open details** by clicking the native taskbar indicator or the notification-area icon. Click outside or press Escape to dismiss.
- **Open History** to expand the flyout. Choose the 5-hour or weekly quota and a 5-hour, 24-hour, 7-day, or 30-day range. Select a chart point with the pointer or use the arrow keys when the chart has focus.
- **Open Settings** from the flyout ellipsis. Use **Appearance** for theme, accent, Acrylic, and motion. Use **Taskbar** for indicator size, display mode, icon, and placement. Both pages show a live preview.
- **Choose displays** in **Settings → Displays**. Choose one display or request a widget on each active Windows taskbar. The monitor uses only gaps that Explorer can accommodate. `--monitor=1` temporarily targets the first secondary taskbar and `--monitor=0` the primary.
- **Manage local history** in **Settings → History**. Retention defaults to 30 days. CSV and JSON exports include the provider and quota window for each observation or gap/reset marker. Clearing history preserves notification deduplication.
- **Configure notifications** in **Settings → Notifications**. Set one or more remaining-percent thresholds, such as `25, 10, 5`, and optionally enable exhaustion or observed-reset alerts. Delivery follows Windows notification settings. New installations start with alerts off.
- **Start with Windows** and **Restore defaults** are under **Settings → General**. Existing preferences migrate at first launch. When startup is already enabled, run the new executable once to update its registered path.
- **Check for updates** under **Settings → Updates**. The local release candidate uses manual distribution. A configured, signed feed also supports optional checks and cancellable downloads.
- **Review disk use** under **Settings → Storage**. Removing old upgrade backups requires confirmation. Clearing active history leaves earlier backup copies in place.
- **Run diagnostics** under **Settings → Connection**. Check Codex and the actual Explorer hosts or save a privacy-filtered report from **About**.
- **Use the fallback** with `--tray-only` to keep only the notification-area icon. The same icon remains available when taskbar space is insufficient.
- **Try demo mode** with `--demo --details` or `--demo --settings`. Demo quotas and settings are temporary, and the demo sends no alerts.
- **Exit** with **Exit monitor** in the ellipsis menu.

## Read the history

The chart plots official remaining percentages at observed times. Breaks indicate missing observations or interrupted coverage. An observed rollover is marked when a recovery and a new official deadline corroborate the old deadline passing. An unobserved reset can leave a break without a reset marker.

The recent rate is an estimate in quota percentage points per hour. The exhaustion estimate appears when the recent decline is sufficiently established and would exhaust the quota before its official reset. Unusual-pace detection compares that rate with earlier usable intervals in the selected view. Estimates can be unavailable after a reset or while data is sparse or stale. The app measures quota percentage changes without attributing them to tokens, projects, or conversations.

The database is stored in `%LOCALAPPDATA%\Kesila\CodexMonitor\quota-history.sqlite3`. Its tables store observed quota percentages and timestamps, gap/reset markers, and notification deduplication keys. Authentication, conversation contents, and prompts stay out of the database and logs. Logs are stored beside the database in `monitor.jsonl`. **Settings → About** exports a diagnostic report with selected event codes, connection status, and version information.

The first history access in v0.6.0 migrates the database in a transaction and preserves existing observations and alert keys as Codex data. Earlier builds require the previous database format. If you intend to return to an earlier release, copy the database while the monitor is closed before upgrading.

## Build and test

From PowerShell 7 on Windows with the SDK in `global.json` and the Inno Setup compiler:

```powershell
./build/Build-Release.ps1 -CompilerPath 'C:\Path\To\ISCC.exe'
dotnet run --project tests/ProtocolChecks -- --live
```

The live check uses your existing Codex sign-in. [User guide](USER_GUIDE.md) · [Compatibility](COMPATIBILITY.md) · [Distribution](DISTRIBUTION.md) · [Release notes](RELEASE_NOTES.md) · [Security](SECURITY.md) · [Privacy](PRIVACY.md)

