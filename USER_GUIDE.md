# Kesila Codex Monitor user guide

The local candidate uses manual updates. Settings shows the installed version and the available update controls. Consult the distribution guide for checksums and the supported upgrade path. [Distribution guide](DISTRIBUTION.md)

Kesila Codex Monitor by Kesila Studio is an independent Windows utility for live Codex quotas. The taskbar indicator shows the 5-hour and weekly balances. Click it or the Kesila notification-area icon to open the quota flyout. Press Escape or click away to close it.

## Get started

Run the Windows x64 installer for your Windows account, or extract the portable ZIP and open the executable. Optional setup can help verify Codex, pick a display and theme, and choose startup and quota alerts. Setup can be skipped or reopened under **Settings → General → Open setup guide**. To use English or Turkish, select a display language under **General** and restart the monitor. The default follows the Windows display language when supported.

The monitor normally finds Codex Desktop and uses its existing sign-in to read quotas. If Codex is missing, open or install Codex Desktop, or select an executable under **Settings → Connection**. If the quota request fails, check your Codex sign-in and account quota availability, then reconnect.

## Choose a display

Use **Settings → Displays** to select a specific taskbar or attach on all available displays. **Settings → Taskbar** controls size, percentages and bars. If a widget cannot find a gap on the taskbar, try Compact size or use the notification-area icon. Windows controls the notification-area overflow.

## History and alerts

Open **History** in the quota flyout to see observed quota changes. Breaks identify gaps in coverage. Reset markers indicate observed rollovers. Recent consumption rates and exhaustion times are estimates based on quota percentages. **Settings → History** controls retention and exports. **Settings → Notifications** controls thresholds and optional reset and exhaustion notices.

## Troubleshoot and update

**Settings → Storage** shows history, backups, staged installers and log sizes plus the installed payload count. Old unused downloads can be cleaned without touching history. **Clean older backups** requires confirmation, keeps the two newest backups and considers only recognized backups older than 30 days. Clearing active history does not remove previous backup copies.

**Settings → Connection → Run diagnostics** checks Codex, the detected Windows taskbars, the attached widgets, and the tray icon. The Codex provider then refreshes its normal quota read. **Settings → About → Export diagnostics** saves selected connection, version, taskbar and event information to a file you choose. Review it before sharing it.

Open **Settings → Updates** to view the release channel and last check. Local release builds use manual distribution. Upgrade with the newer Setup executable. Uninstall through Windows Installed Apps. The default uninstall keeps local settings and history. [Distribution](DISTRIBUTION.md) · [Privacy](PRIVACY.md) · [Security](SECURITY.md)
