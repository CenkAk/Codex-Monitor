<img src="src/Kesila.Monitor/Assets/Branding/Kesila.png" width="64" height="64" align="left" alt="Kesila application icon">

# Kesila Codex Monitor

**Your Codex limits, always in sight.** A native Windows 11 taskbar monitor by Kesila Studio.

[![Windows build](https://github.com/CenkAk/Codex-Monitor/actions/workflows/windows-release.yml/badge.svg?branch=master)](https://github.com/CenkAk/Codex-Monitor/actions/workflows/windows-release.yml) [![Latest public release](https://img.shields.io/github/v/release/CenkAk/Codex-Monitor)](https://github.com/CenkAk/Codex-Monitor/releases)

See your live 5-hour and weekly Codex quotas, progress bars and reset times from the taskbar. The desktop Acrylic flyout opens on demand, with an expandable view of usage history. Codex is the sole live provider.

## Install on Windows

Kesila Codex Monitor targets **Windows 11 x64, version 24H2 or newer**. Check the tested configurations in [Compatibility](COMPATIBILITY.md).

- **Setup.** Download the Windows x64 installer from [GitHub Releases](https://github.com/CenkAk/Codex-Monitor/releases) when an approved build is published. Setup installs for your Windows account and adds a Start menu shortcut. No administrator account is required.
- **Portable.** Extract the Windows x64 ZIP to a permanent folder, keep the files together, and open `KesilaCodexMonitor.exe` from File Explorer. Both packages bundle the required app runtime. Close an existing monitor before launching a portable copy.

Until a build is listed on the Releases page, use the build instructions below or obtain a candidate from Kesila Studio. See [Distribution](DISTRIBUTION.md) for checksums, package verification, updates and installer behavior.

The current engineering build is **v1.0.0-rc.1**. See the [release checklist](RELEASE_CHECKLIST.md) for production readiness.

The monitor looks for Codex Desktop or a supported CLI installation and reads quotas through the Codex App Server using your existing sign-in. Open the flyout from the taskbar or notification-area icon. Click outside or press Esc to close it. Open **Settings** from the flyout’s ellipsis menu.

<img src="docs/screenshots/quota-flyout-demo.png" width="352" alt="Compact Acrylic flyout with simulated five-hour and weekly quotas"> <img src="docs/screenshots/settings-demo.png" width="540" alt="Settings with display language, startup and optional setup controls">

*Application screenshots captured in demo mode.*

## What you can do

- **See quotas on your displays.** Show the widget on one taskbar or all active taskbars, where Explorer has a suitable gap. The notification-area icon provides access when a taskbar cannot host the widget.
- **Explore local usage history.** Expand **History** for 5-hour, 24-hour, 7-day and 30-day views, or export observations as CSV or JSON. Charts distinguish gaps and observed resets. Recent pace and time to exhaustion are estimates based on quota percentage changes.
- **Personalize the experience.** Choose the display, widget size and layout, accent, theme, Acrylic and motion. Settings and optional first-run setup are available in English and Turkish. Pick a language under **Settings → General**, then restart the monitor.
- **Set alerts and startup.** Configure Windows notifications for remaining quotas, exhaustion or observed resets. Enable **Start with Windows** under **Settings → General**.

## Privacy and help

The monitor has no telemetry and makes no extra model requests to track quotas. Codex handles sign-in. History lives in a local SQLite database with a configurable retention period. Authentication credentials, prompts and conversation contents stay outside the monitor’s data and logs. Review the [privacy policy](PRIVACY.md) for storage and diagnostic exports.

If quotas are missing, check that Codex is signed in, then open **Settings → Connection** to run diagnostics, reconnect or select a trusted Codex executable. If the taskbar is crowded, use the notification-area icon. See the [user guide](USER_GUIDE.md) for startup, history, notification and connection troubleshooting.

## Build from source

Use PowerShell 7 on Windows x64, the .NET SDK pinned in `global.json` and the pinned Inno Setup compiler. The build fetches and verifies the official Satoshi Variable font.

```powershell
$compiler = ./build/Get-InnoSetup.ps1 -Destination '.validation/inno'
./build/Build-Release.ps1 -CompilerPath $compiler
```

See [Contributing](CONTRIBUTING.md) for test commands and [Architecture](ARCHITECTURE.md) for design details. See [Third-party notices](THIRD_PARTY_NOTICES.md) for runtime and asset terms. Report vulnerabilities through the private process in [Security](SECURITY.md). Use demo mode for public screenshots and reports.

Kesila Codex Monitor is an independent Kesila Studio application and has no affiliation with OpenAI or Anthropic.
