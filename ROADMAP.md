# Roadmap

## v1.0.0 readiness

- Use `v1.0.0-rc.1` to verify the Windows package, live upgrade, and hosted clean build. Keep the application feature set stable while closing the [release gates](RELEASE_CHECKLIST.md).
- Resolve Satoshi binary distribution terms, select the project license and trusted publisher signing path, validate a direct HTTPS update origin, then obtain approval for stable publication.
- Keep Codex as the production provider. The documented Claude Code status line can report quota during an active session, which leaves standalone quota reporting unresolved. [Provider review](ARCHITECTURE.md#claude-code-feasibility)

## v0.9.0 release candidate

- Keep the existing native feature set frozen. Review protocol, installer, storage lifecycle and dependency trust before v1.0.0.
- Validate the v0.8.0 upgrade on Windows and compare sustained runtime behavior with the v0.8.0 baseline.
- Gate production distribution on trusted signing, a direct HTTPS feed and the [release checklist](RELEASE_CHECKLIST.md). Keep Claude Code deferred.

## v0.8.0

- Apply the Kesila Studio identity across Windows install surfaces, the app and the notification area.
- Offer optional first-run setup, English and Turkish, a troubleshooting check, an About page with license information, and user-facing security and privacy guides.
- Harden signed update parsing and delivery checks while keeping production trust and hosting separate. Claude Code remains deferred pending the separately approved experimental scope.
- Validate installed upgrades and publish the Windows x64 artifacts locally. Track accessibility coverage and the dual-taskbar comparison in the release notes and performance report.

## v0.7.0

- Package the existing monitor as a per-user Windows x64 installer and a portable ZIP.
- Provide a Settings page for release channels, signed update checks and explicit installation. Enable production feeds after direct HTTPS hosting and signing are established.
- Generate checksums, dependency notices and a CycloneDX SBOM. Prepare an opt-in private draft-release workflow for a future configured repository.
- Keep Codex as the sole live provider and record Windows installation and native taskbar verification in the changelog.

## v0.6.0

- Separate provider lifecycle from the Codex implementation and retain the Codex-first desktop layout.
- Preserve existing Codex history and alert keys through a provider-aware migration.
- Keep additional providers behind a documented, supported, read-only quota access requirement. Claude Code feasibility is recorded in the architecture notes.
- Track matched stock-build measurements in the performance report and Windows validation in the changelog.

## v0.5.0

- Centralize preferences and expose them in a dedicated WinUI window. Migrate the previous history, startup, and executable preferences.
- Add appearance previews and per-display taskbar controls while retaining the quota flyout and tray fallback.
- Add history and diagnostics exports, confirmed history clearing, and customizable alert thresholds.
- Keep Codex as the sole provider. Track desktop verification separately in the [changelog](CHANGELOG.md).

## Remaining coverage

- Repeat a full sign-out and sign-in from the v0.7.0 installed path. Startup and delayed secondary-display activation were successful on v0.5.2 by user report.
- Exercise physical monitor hot-plug, scale combinations beyond the tested 100%/125% setup, non-bottom taskbars, constrained layouts, and other Windows builds.
- Exercise more Windows accessibility combinations, including large text, system-reduced motion, and contrasting themes.
- Observe actual alerts from live quota crossings and rollovers. Windows delivery of a labeled test alert and durable ledger behavior have separate coverage.
- Capture a CPU stack trace to attribute native hosting activity once Windows tracing permissions are available. Validate ARM64 before distributing an ARM64 build.
