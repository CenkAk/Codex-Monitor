# Codex Windows validation prompt

Continue the existing Kesila Codex Monitor v0.1.0 alpha in this directory. Do not rewrite the project unless necessary. This is a personal Windows 11 utility, not a web app. Read README.md and inspect quota.py, monitor.py and tests first.

1. Verify Python, PySide6, Codex CLI version, CLI path and ChatGPT login status on this Windows machine. Never print auth tokens, read auth.json directly or use undocumented HTTP endpoints. Run the tests, then validate `account/rateLimits/read` with the real CLI using only the read-only JSONL handshake. Do not issue model turns or consume reset credits.
2. Run the demo and live mode separately. Verify 5H/7D remaining percentages against the Codex UI. Missing windows must show a dash; errors must retain and mark stale data.
3. Validate compact taskbar overlay positioning at 100/125/150% scaling, system tray changes, auto-hide, Explorer restart and two-monitor configurations. Test click-to-open, close, Esc, refresh and exit. Avoid Explorer injection, shell patches or administrator requirements. Preserve existing taskbar functions. If the overlay cannot fit, offer above-taskbar mode rather than covering other controls. Support choosing primary/secondary monitor if feasible.
4. Improve the visual design toward neutral Liquid Glass: translucent glass, rounded corners, subtle edge highlights, restrained progress colors, polished open/close animation. Investigate supported Windows 11 DWM backdrop effects; keep a reliable fallback and do not claim true blur if not available. Test the resulting appearance on Windows.
5. Add opt-in start-with-Windows and package as an executable only after live testing. Add tests for protocol failures, timeout and stale state. Do not add telemetry. Document all changes and outstanding limitations. Use version 0.1.1 for the validated build.

Acceptance: real quotas displayed on taskbar, clicking opens a polished panel, no interference with pinned apps or system tray, no duplicate processes, graceful errors. Report actual checks and anything not verified.
