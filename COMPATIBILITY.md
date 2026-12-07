# Windows compatibility

Kesila Codex Monitor targets Windows 11 x64, build 26100 (24H2) or newer. The installer and portable ZIP are self-contained. Windows on ARM, Windows 10, and 32-bit editions are outside the supported release scope.

Native hosting depends on an Explorer taskbar and enough space for the widget. If hosting is unavailable, open the notification-area icon or start with `--tray-only`. Codex Desktop or a supported CLI installation must already have access to account quotas.

## Evidence by release

| Scenario | Evidence |
| --- | --- |
| Windows startup and delayed secondary display activation | Successful on v0.5.2 according to the user. Delayed activation did not establish physical hot-plug behavior. |
| Installed dual-taskbar hosting | v0.8.0 ran both native widgets for 1,810 measured seconds at 100% DPI. |
| Mixed DPI and Explorer restart | Prior native Windows checks covered a 100%/125% pair and Explorer recovery. See the [changelog](CHANGELOG.md) for the tested versions. |
| Windows shortcuts, contrast, text and motion | v0.8.0 passed Win+D, Alt+Tab, Print Screen, Win+Shift+S, Aquatic contrast, 125% text and reduced motion. |
| English and Turkish onboarding | v0.8.0 completed installed English and portable Turkish checks. |

## Verified on the installed v0.9.0 candidate

The v0.8.0 upgrade on Windows 11 26H2 preserved the startup registration and active history. Windows hosted both indicators at 100% DPI. Setup, rollback and retention tests involving injected failures used an isolated fixture and separate registry and filesystem paths.

| Scenario | v0.9.0 result |
| --- | --- |
| Startup | The Run registration followed the upgraded executable. The v0.5.2 sign-in startup result is historical and user-reported. |
| Dual taskbars | Two native hosts in each of 473 samples of the 125-minute capture after warm-up. |
| Mixed DPI | Both hosts remained available during and after a 100%/125% scale check. |
| Windows shell shortcuts | Win+D, Alt+Tab, Print Screen and Win+Shift+S passed with the native hosts. |
| Auto-hide | Enabled via Explorer and restored to its prior state, with hosting recovered. |
| Explorer restart | Verified on the installed release with one active taskbar. The same monitor process reattached after the shell restarted. |
| Turkish layout and tray fallback | Verified in the extracted ZIP using Turkish demo onboarding and tray-only mode. |
| Larger text | The 5-hour and weekly labels and the actual menu button were visible at 125% text size. |
| Fullscreen | The disposable fullscreen fixture was inconclusive. |
| Contrast themes | v0.8.0 Aquatic validation is recorded. The v0.9.0 retest could not establish a reversible starting theme. |
| Reduced motion | v0.8.0 passed. The v0.9.0 retest could not obtain the foreground state needed to measure the keyboard-driven resize. |

Full sign-in cycles, physical display disconnection and reconnection, timed sleep/resume, genuinely crowded taskbars, a Narrator walkthrough, and hardware outside the reference setup require separate verification. [User guide](USER_GUIDE.md) · [Release checks](RELEASE_CHECKLIST.md)
