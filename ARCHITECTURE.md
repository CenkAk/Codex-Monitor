# Architecture

## Taskbar and application lifetime

`Kesila.Monitor` targets .NET 10 with WinUI 3 and Windows App SDK 2.7.0. `TaskbarWidgets` uses Deskband11Lib.WinUI 1.6.1 to parent an indicator HWND to each requested Explorer taskbar and verifies each native parent. Windows display device names resolve the saved display preference. A missing selected display falls back to the primary taskbar. In all-display mode, each active taskbar is evaluated independently. The layout engine measures taskbar controls and clips each child to an available gap. The indicator adapts to the allocation and stops displaying when it cannot fit both quota rows. WinUIEx supplies the transparent child-window backdrop. The widgets and their WinUI controls remain in the monitor process.

The app verifies the native parent before activating the widget. It retains a separate, normally hidden window for the flyout and keeps a notification-area icon registered. Explorer and DPI changes can invalidate the child HWND. The monitor disposes the old host and creates a replacement independently of the App Server process. Explorer's `TaskbarCreated` broadcast re-registers the tray icon.

A session-local mutex enforces one monitor instance. Optional startup uses the current user's Run key. Setup requests graceful shutdown using a current-user-only named pipe. The running application can decline when it is handling a settings dialog or executable selection. Setup holds the singleton guard before backing up or replacing application files. JSONL diagnostics rotate at 512 KiB and record event codes, timestamps, and optional HRESULTs.

## Settings and appearance

`SettingsService` publishes normalized, strongly typed settings snapshots and change events. The JSON document lives in the `Preferences` value under `HKCU\Software\Kesila\CodexMonitor`. Schema 2 adds enabled provider IDs and the preferred taskbar provider. v0.7.0 extends it with release channel, explicit update-check opt-in, last check, postponement, and per-channel skipped versions. Existing version 1 and legacy settings carry forward with Codex enabled and selected. An explicitly empty enabled list stays empty. The service preserves documents from a newer schema and coordinates startup changes with the current-user Run command. Resetting preferences requires confirmation and leaves quota history in place.

WinUI loads the embedded Satoshi Variable font for application text, with system fallback for unavailable glyphs. Icon glyphs and Windows-owned dialog or shell text use the fonts required by those controls.

v0.8.0 adds language and onboarding state to the existing settings document. A fresh profile can show optional setup. A recognized settings document, legacy preferences, or an existing history database suppresses the automatic offer. Setup holds a draft of the options until completion and reuses the live provider state. Its window and subscriptions follow the application window lifecycle, with no independent timers.

The compiled English and Turkish string catalog resolves display language once per launch. Native navigation controls use the selected language for text rendering; machine-readable protocol and history exports retain their invariant identifiers and values. Satoshi covers Turkish-specific letters. The application and tray use separate icon sizes generated from the Kesila mark supplied with the onboarding reference.

Troubleshooting uses structured connection reasons and native HWND checks. The report contains taskbar counts and flags only, without handles, display identifiers, or file paths. Rejected and unavailable quota reads provide sign-in guidance. The application does not infer authentication state from a generic RPC rejection. [Security model](SECURITY.md)

## Release updates

v0.9.0 adds Settings storage inventory and cleanup. Inspection is on demand, and staged updates are eligible for cleanup after 30 days when unused. Deleting older recognized upgrade backups requires explicit confirmation and keeps the latest two. Setup retires only inventoried payload files after successful activation and protects the active and prior recovery slots. Logs rotate locally with one previous segment.

`Kesila.Updates` is independent of WinUI, provider lifecycle, and SQLite. The release build may supply public feed URLs and an RSA public key. The client verifies a detached signature over the exact UTF-8 manifest bytes before accepting versions, channels, artifact identity, size, SHA-256, or release notes. It accepts direct HTTPS URLs and rejects redirects. The client stages each download separately and verifies the signed name, byte count, and digest again before launching the installer at the user's request. The verified file stays open against writes and deletion through process creation.

`UpdateSession` binds update state to Settings. Manual checks and opt-in daily checks share the configured channel. A single due-time timer is used only with trusted configuration. The app keeps the quota flyout quiet and uses Settings for progress, release notes and install decisions. Without production trust, Settings offers manual distribution. Installed releases activate a newly copied, versioned payload only after the backup and extraction steps. The previous registration and payload are available for rollback during activation. The monitor and installer reject newer incompatible database formats. [Distribution and signing procedure](DISTRIBUTION.md)

## Provider architecture

`ProviderRegistration` pairs a static descriptor with a factory for `IQuotaProvider`. Descriptors define stable provider IDs, quota windows with independent durations, display names, and capabilities. Snapshots distinguish a provider's status, last successful update, source, and known coverage. A sparse update can carry previous values while confirming only the windows listed in its coverage.

`ProviderHost` starts a factory only when its provider is enabled. Each active provider has its own cancellation token, task, generation, and bounded command signal. A pending reconnect takes precedence over refresh. The host copies each published snapshot before the history worker or UI can consume it. After retirement, queued UI updates and alerts are rejected by generation. Re-enabling waits for both the old poller and its commands to exit. A failed worker leaves other providers running, and Reconnect can create a replacement. Authentication stays in each provider's documented integration.

`CodexProvider` adapts the existing discovery, process, and JSON-RPC implementation. The app uses the preferred enabled provider for taskbar meters, falling back to the first enabled provider when needed. With multiple providers enabled, the flyout menu selects one provider or a combined overview. The overview lists each provider's windows and reset timestamps individually. The chart reads one provider and quota window at a time. Settings expose provider enablement, applicable connection controls, and export filtering. Only Codex registers in the release build. The two-provider UI fixture requires a separate build and uses simulated values in demo mode.

The settings window opens from the flyout menu and is released on close. It renders one WinUI page at a time and has no background timer. Appearance preferences update the Acrylic windows and indicator accent. The indicator uses the actual Windows taskbar theme. Windows high contrast takes priority over custom colors, and application animations require both the user setting and Windows animation support. The Desktop Acrylic controller applies a contrast-bounded custom tint and opacity when supported, with a solid fallback.

## Codex discovery and reconnection

On the reference machine v0.2.0 could find Codex in the development shell because that shell had the packaged executable on PATH. The Explorer-started process reported `codex_cli_missing`. Its fallback scanned `WindowsApps` and could construct a second `resources` segment when a running process was already the bundled CLI. v0.3.0 queries the current user's registered OpenAI Codex package family with `GetPackagesByPackageFamily` and resolves its installation path with `GetPackagePathByFullName`. It uses known Desktop layouts, App Paths, running Desktop, PATH, and npm as further discovery sources.

An explicit executable chosen in Settings takes first priority, followed by `CODEX_MONITOR_CLI`. Discovery checks for the actual executable each time it connects and continues to the next candidate if Windows cannot start one. Choosing an executable or clearing the preference wakes the reconnection loop immediately. A missing process or a lost connection is retried with a bounded backoff. The settings page shows the latest successful update and a human-readable discovery source.

## Quota connection

The monitor launches a local `codex app-server` and delegates authentication to Codex. A newline-delimited JSON-RPC session sends `initialize`, `initialized`, and `account/rateLimits/read` and listens for `account/rateLimits/updated`. The client applies valid sparse updates and reconciles every two minutes by default, with a live-adjustable interval of 60–180 seconds. It uses the `codex` rate-limit bucket and matches windows by their 300- and 10,080-minute durations. Disconnection retains the latest values with a stale state. Missing windows display a dash. Countdown math uses the timestamps from Codex and runs once per second while the flyout is visible.

The handshake identifies the running executable version. The reader bounds frame size and JSON depth. Invalid text in protocol routing fields is ignored so a later valid frame can update quotas without forcing a reconnect.

The App Server may deliver notifications only for changes seen by its own session. A separate Codex Desktop session's activity can appear on the next reconciliation. The monitor discards child stderr and never logs JSON-RPC bodies, file paths, quotas, or credentials.

## Claude Code feasibility

Anthropic documents interactive `/usage` and the account Usage page for inspecting subscription limits. `claude auth status` provides programmatic sign-in status and authentication method. The documented status line can receive quota percentages and reset timestamps for eligible plans after the session's first model response. Individual windows can be absent or expire between responses. These surfaces support manual inspection or a session-bound display. A standalone monitor needs a documented quota read that works independently of model activity. [Claude Code usage reference](https://support.claude.com/en/articles/14553413-claude-code-cheatsheet), [CLI reference](https://code.claude.com/docs/en/cli-reference), [status-line contract](https://code.claude.com/docs/en/statusline#rate-limit-usage)

Anthropic's Claude Code Analytics API uses organization-level administrative credentials for daily usage and productivity metrics. Anthropic directs third-party integrations to API-key access or supported linked billing. Its Claude Code policy disallows collecting Claude.ai credentials or rerouting third-party requests through consumer subscription credentials. The release leaves Claude Code unregistered pending an applicable documented read-only quota interface. The reference Windows desktop had no Claude Code CLI on PATH or in the standard executable locations checked, so this evaluation used the published interfaces. [Claude Code Analytics API](https://platform.claude.com/docs/en/manage-claude/claude-code-analytics-api), [Anthropic authentication guidance](https://support.claude.com/en/articles/13189465-log-in-to-your-claude-account), [Claude Code legal and compliance](https://code.claude.com/docs/en/legal-and-compliance)

## SQLite history and notifications

Provider snapshots send explicit window coverage to the history worker. Full reads can cover an officially absent window. A sparse update confirms only the windows named in its coverage. SQLite uses the Windows system `winsqlite3.dll` through a narrow native interop layer. The independent worker serializes writes, reads, retention, and notification decisions using bound parameters and transactions. The app can continue displaying live quotas if the local database is unavailable.

SQLite schema version 1 keys observations and alert records by provider and window. One transaction copies the legacy two-window rows and deduplication ledger to the `codex` provider, then updates the schema version. A failed migration rolls back. CSV and JSON can be filtered by provider and include both IDs. Diagnostics schema 3 groups connection status, structured issue, allowlisted source, and update time by provider and adds taskbar counts and tray flags.

A window’s exact percentage and official deadline produce a row when either changes. An identical sample confirms freshness in memory. Missing, disconnected, and over-six-minute gaps terminate continuous intervals. A new process conservatively starts a new interval because intervening coverage was unavailable. Rollover markers require continuous observations, a recently passed official deadline, a future deadline within the quota duration, and an increase in remaining quota. The timestamp is when the rollover was observed. The history queue orders retention changes with observations. It prunes on startup, after a settings change, and during routine maintenance. The alert ledger retains active window keys even when observation retention is shorter than a window.

Analytics derive rate and change from supported contiguous observations. Rate needs at least three observations over at least 10 minutes for the five-hour quota or 30 minutes for the weekly quota. The rate windows are one and twelve hours respectively. A forecast is available only if the estimated exhaustion comes before a known official reset. High pace requires at least three qualifying earlier decline intervals and a rate at least double their median and at least one percentage point per hour above it.

Alerts fire on downward threshold crossings within a continuously observed official deadline, or on a corroborated reset when enabled. SQLite deduplicates each numeric threshold, exhaustion, and reset against the quota window and deadline across app restarts. If several enabled thresholds cross in one update, they share a single notification. Shell notification state and quiet-time flags are checked before dispatch. Suppressed notifications are discarded rather than replayed. History export and confirmed clear run on the same worker. Clearing observations retains the deduplication ledger. The separate diagnostics export includes allowlisted event codes, timestamps, errors, and connection metadata. Executable paths, quota percentages, account data, and raw protocol messages stay out of it.

## Flyout and distribution

The flyout is a non-topmost WinUI window. It anchors to the selected taskbar indicator or notification icon and clamps to the anchor monitor's work area. The system Desktop Acrylic controller requests the Thin material. Windows determines whether to use blur or fall back. The app clears the WinUI presenter’s remaining dialog-frame style and requests rounded, borderless DWM chrome. The default panel stays 352×292 effective pixels. The optional History view is created on first use and adds 240 effective pixels of height without a scrollbar. It stays on the anchor monitor and declines to expand when the work area is too short. The chart is a native WinUI step plot with separate marks for resets, pointer and keyboard inspection, and explicit gap handling. Expansion and collapse use a short-lived window resize timer. The countdown and resize timers stop on dismissal, and the hidden flyout receives no repeat rendering. The compact indicator and tray tooltip render only when quotas or connection state change. Deskband11Lib retains its layout guard with a one-second periodic refresh.

The self-contained ZIP is unpackaged. `EnableMsixTooling` participates in the resource build while `WindowsPackageType=None` retains unpackaged execution. The standard XAML application dictionary and published PRI load WinUI control templates.

## References

- [Deskband11Lib v1.6.1](https://github.com/airtaxi/Deskband11Lib/tree/v1.6.1)
- [WinUIEx transparent backdrop](https://github.com/dotMorten/WinUIEx/blob/main/src/WinUIEx/TransparentTintBackdrop.cs)
- [Windows registered package query](https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getpackagesbypackagefamily)
- [OpenAI Codex App Server protocol](https://github.com/openai/codex/blob/main/codex-rs/app-server/README.md)
- [Windows Desktop Acrylic controller](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.composition.systembackdrops.desktopacryliccontroller)
- [WinUI dialog-frame issue](https://github.com/microsoft/microsoft-ui-xaml/issues/9978)
- [Windows system SQLite](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/custom-versions)
- [Windows notification state](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shqueryusernotificationstate)
