# Windows idle performance

## Matched v0.4.0 and v0.5.2 runs

Measured December 5, 2026 on Windows 11 26H2 x64, build 26300, with a Ryzen 5 7600. Both stock ZIP releases ran sequentially on the same desktop, using the same installed, signed-in Codex App Server. Each hosted one 100% DPI primary taskbar widget and ran with the flyout and Settings closed. The comparison excludes the first 60 seconds of each run. The scored windows were 1,803.56 seconds for v0.4.0 and 1,803.71 seconds for v0.5.2, with 181 paired samples and 15 two-minute reconciliations apiece. The monitor made quota reads through the App Server.

| Process | Release | CPU, % of one logical core | Working set median and range, MiB | Private commit median, MiB |
| --- | --- | ---: | ---: | ---: |
| Monitor | 0.4.0 | 0.6939 | 216.91 (177.99–229.58) | 145.77 |
| Monitor | 0.5.2 | 0.7233 | 217.86 (179.60–230.31) | 144.70 |
| App Server | 0.4.0 | 0.0121 | 120.16 (118.30–121.13) | 25.12 |
| App Server | 0.5.2 | 0.0208 | 120.50 (118.11–121.99) | 25.35 |

The monitor's median working set differed by 0.95 MiB and the App Server's by 0.34 MiB. The earlier 394.6 MiB App Server reading came from a short v0.5.0 sample and did not recur here. These runs establish comparable idle residency on the reference machine. The earlier spike's cause remains unknown.

### Resident memory composition

Six snapshots per process and release used `QueryWorkingSet` to classify resident pages and `VirtualQueryEx` to identify their regions. Working set includes resident private and shareable memory. Private commit includes private allocations outside the working set. Named file-backed shareable pages are a subset of the shareable column. The native snapshots and the ten-second process samples were taken at different times. [Windows working set](https://learn.microsoft.com/windows/win32/memory/working-set), [VirtualQueryEx and copy-on-write pages](https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-virtualqueryex)

| Process | Release | Private resident, MiB | Shareable resident, MiB | Named file-backed shareable, MiB |
| --- | --- | ---: | ---: | ---: |
| Monitor | 0.4.0 | 114.94 | 104.06 | 85.20 |
| Monitor | 0.5.2 | 113.30 | 105.38 | 85.78 |
| App Server | 0.4.0 | 17.55 | 101.88 | 101.54 |
| App Server | 0.5.2 | 17.34 | 102.21 | 101.94 |

The Codex executable image accounted for about 89 MiB of the App Server's named resident mappings in both runs. Its private resident and private commit medians stayed close across releases. Process-wide I/O operation counters include non-file activity and cannot assign the observed operation counts to SQLite or physical disk writes.

### Idle activity and limits

Taskbar hosting uses a one-second Deskband11Lib layout refresh per hosted HWND. Layout animation and high-refresh mode are disabled. The refresh protects the available space around Explorer controls. The flyout countdown runs only while the flyout is open, and its resize timer stops on dismissal. Settings unsubscribes and releases its HWND on close, with no application polling timer attached to the settings window. [Deskband11Lib layout options](https://github.com/airtaxi/Deskband11Lib)

The stock runs used matching taskbar placement, layout, and reconciliation. The legacy alert preferences caused one v0.4.0 toast dispatch during real quota activity, while the temporary default v0.5.2 settings left alerts off. Excluding the single 10.016-second dispatch interval changes the v0.4.0 monitor CPU from 0.6939% to 0.6908% and App Server CPU from 0.0121% to 0.0113%. The main table retains both continuous samples. Other desktop activity was uncontrolled. CPU totals identify process cost, and individual thread or timer attribution would require a separate trace.

Evidence is retained in `.validation/perf-p0-v040-matched.csv`, `.validation/perf-p0-v052-matched.csv`, their paired resident and window-state samples, and `.validation/perf-p0-comparison.json`.

## v0.6.0 desktop diagnostic

Three 25-second demo intervals isolated the desktop from App Server work. The tray-only measurement used a fresh process. The two native-taskbar measurements used the same process, first with Settings open and then after its HWND was gone.

| Mode | CPU, % of one logical core | Working set, MiB | Private commit, MiB |
| --- | ---: | ---: | ---: |
| Tray only, Settings never opened | 0.00 | 148.4 | 93.8 |
| Primary taskbar, Settings open | 0.75 | 184.1 | 141.6 |
| Primary taskbar, Settings closed | 0.56 | 185.5 | 142.8 |

The short samples indicate idle work associated with the native hosting path. They cannot isolate the layout timer from other WinUI and Explorer interactions. Closing Settings removed its HWND while process memory stayed near the warm reading throughout the sample. That observation establishes window lifetime and short-term retained memory. Allocation retention over repeated opening and closing would need a longer allocation trace. See `.validation/perf-v060-desktop-idle.json` for the samples.

## v0.7.0 release baseline with two indicators

On December 5, 2026, stock v0.6.0 ran both native taskbar indicators at 100% scaling on the Windows 11 26H2 reference machine. The warm process matched the stock portable ZIP and used the signed-in packaged Codex App Server. The scored interval was 1,803.975 seconds with 181 paired process samples and six native memory snapshots per process. Both indicators were verified at the start and midpoint. Settings remained closed, and the monitor log recorded one approximately one-second flyout interaction between the sampled window states. The totals include that interaction.

| Process | CPU, % of one logical core | Working set median and range, MiB | Private resident, MiB | Private commit, MiB | Shareable resident, MiB | Named file-backed shareable, MiB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Monitor | 0.8835% | 307.50 (302.78–310.09) | 176.08 | 243.43 | 131.41 | 107.14 |
| App Server | 0.0303% | 128.60 (125.43–129.12) | 22.36 | 28.77 | 105.13 | 104.80 |

The log recorded 13 reconciliation passes that changed observations, spaced about 121 seconds apart, and no dispatched alerts. Stock v0.6.0 did not emit completion events for unchanged passes, so the log gives a lower bound for reconciliation activity.

A separate 360.569-second sample used Windows per-thread CPU counters. The thread owning both widget HWNDs used 0.094 CPU seconds, or about 3.35% of the monitor’s sampled CPU time. Most sampled CPU time fell on workers whose entry modules included CoreCLR and UIAutomationCore. Thread entry modules and counters cannot attribute that activity to a specific layout timer or call stack. Windows denied the WPR CPU capture profile, so stack attribution remains open. No scheduling change was made based on the counter data.

The local v0.7.0 build has no configured update feed. Its update service creates no scheduled check timer in that configuration. Production-feed checks use an opt-in one-shot daily timer. A 30-minute production-feed comparison remains open. The source samples are under `.validation/perf-p5-v060-*`.

## Installed v0.8.0 with two indicators

This run captured the installed release on Windows 11 26H2 with two native taskbar indicators at 100% scaling and the signed-in Codex App Server. After a one-minute lead-in, 182 paired observations spanned 1,810 seconds. Both native child windows had the expected parents and were visible in every sample. The flyout, Settings, and onboarding were closed in every sample.

The monitor log recorded four reconciliations that changed observations. The normal release omits completion events for unchanged reads, so four is a lower bound on scheduled activity.

| Process and release | CPU, % of one logical core | Working set median and range, MiB | Private resident, MiB | Private commit, MiB |
| --- | ---: | ---: | ---: | ---: |
| Monitor v0.6.0 | 0.8835% | 307.50 (302.78–310.09) | 176.08 | 243.43 |
| Monitor v0.8.0 | 0.9530% | 271.81 (237.92–287.06) | 144.79 | 207.20 |
| App Server with v0.6.0 | 0.0303% | 128.60 (125.43–129.12) | 22.36 | 28.77 |
| App Server with v0.8.0 | 0.0173% | 116.06 (113.32–118.12) | 17.09 | 24.57 |

Private resident values use six working-set page snapshots per process and release to compare the same measurement. In v0.8.0, the monitor’s median shareable resident set was 132.28 MiB, of which 109.12 MiB was named file-backed. The corresponding App Server values were 98.43 MiB and 98.09 MiB.

The installed release showed a lower working set and private commit, with monitor CPU 0.0695 percentage points higher. The v0.6.0 baseline used a much longer-lived portable process. Process age and ordinary desktop activity limit attribution of the differences. The local release has no configured production update feed. No layout or shell changes were made for this comparison. The profile and summary are under `.validation/perf-v080-installed*`.

Separate Windows checks reopened onboarding and closed it, then completed three flyout and Settings open-and-close cycles. The windows released their HWNDs. Settings and onboarding add no periodic timers, and the flyout suspends its countdown and resize work when dismissed. The idle sample measured the combined application and App Server rather than attributing CPU to individual windows or classes.

## Installed v0.9.0 release candidate soak

The soak started after the actual upgrade on Windows 11 26H2 with both native indicators at 100% DPI and one live Codex App Server. Samples record CPU time, working set, resident private memory from Windows process counters, private commit, handles, threads, child process IDs, taskbar visibility and SQLite file sizes. The sampler measures the monitor and its child and does not read quota values.

The capture ran for 125 minutes and 4 seconds. After the one-minute warm-up, 473 samples spanning 7,438.89 seconds reported two native hosts. Three samples caught an open monitor window during interaction tests. A Settings reconnect replaced the App Server during the lead-in. The replacement process and the monitor then kept their PIDs throughout the reported interval. The log recorded three scheduled quota reconciliations that changed observations. Database file size stayed at 80 KiB, with four distinct write timestamps and no measured size growth. The release does not log unchanged reconciliation passes.

| Process | CPU, % of one logical core | Working set, MiB | Resident private, MiB | Private commit, MiB | Handles | Threads |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Monitor, full measured interval | 0.8864% | 280.46 | 148.30 | 217.50 | 2,300 | 48 |
| App Server, full measured interval | 0.0275% | 115.12 | 16.31 | 22.71 | 419 | 24 |
| v0.8.0 monitor, dual-taskbar idle baseline | 0.9530% | 271.81 | 144.79 | 207.20 | — | — |
| v0.9.0 monitor, 1,813-second closed-window interval | 0.9747% | 273.75 | 141.98 | 211.00 | 2,303.5 | 48 |
| v0.8.0 App Server, dual-taskbar idle baseline | 0.0173% | 116.06 | 17.09 | 24.57 | — | — |
| v0.9.0 App Server, 1,813-second closed-window interval | 0.0353% | 115.14 | 16.34 | 23.33 | 426.5 | 26 |

Memory and counts in the table are medians. The comparison uses two taskbars and closed app windows. The v0.8.0 private resident figures come from working-set page snapshots, while v0.9.0 uses the Windows private working-set counter. Small differences are not conclusive across these methods and runs.

Monitor median private commit rose from 207.77 MiB in the first half-hour to 220.41 MiB in the last. It fell from 225.49 to 220.77 MiB within the last half-hour. Over those same windows median handles moved from 2,300.5 to 2,298, with median threads holding at 48. These samples show memory growth after launch and stable late resource counts over this run. A longer trace is needed to distinguish allocator retention from a slow leak. Sleep and wake were not induced, and no aggressive trimming or shell configuration change was used to reduce the measured memory. Raw samples and the summary are local under `.validation/perf-v090-soak*`.
