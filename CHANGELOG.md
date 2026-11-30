# Changelog

## 1.7.3

- **Diagnostic: reliability.** A crash that writes two events is counted once; harmless DCOM errors no longer inflate the error count and the real sources are listed; the error log is read per log (3000 each); only real disk faults count (a pulled USB drive does not); the time since the last restart ignores Windows Fast Startup; the processor load leaves out PulseCheck's own work and is read over 4 seconds.
- **Third-party security products.** An active Norton, McAfee or other antivirus/firewall no longer makes Defender or the Windows firewall show as a failure.
- **Precision.** Free disk space is judged on the percentage and the amount in GB; pending Windows updates are listed; startup programs are named; devices in error show their code; the quick speed estimate is labelled as such.
- **Completeness.** Ignore a finding (and show it again), score trend over the last analyses, a plain-words reason under each warning, and the tests limited without administrator are listed.
- 258 tests.

## 1.7.2

- **Cleanup log.** After a cleanup, a text file lists every deleted file with its size (button "See what was deleted"); the last 10 are kept. Each category is also noted in the changes log.
- **Go Premium screen** above Settings: the offer (4.99 EUR per month, 30-day free trial, no commitment), what Premium adds (Improvements and Speedtest tabs) and what stays free. The button reads "Coming soon" until the subscription exists.
- **Speedtest explained in plain words:** a mark out of 10, a verdict, and for each use (browsing, 4K, online gaming, group video calls) the minimum it asks for against what you have, with a tip when something is tight and the last five tests as bars. The tab opens on your last test. Latency and jitter are now "Responsiveness (ping)" and "Stability (jitter)".
- **Top bar simplified.** Analyze, Report and Copy moved into the Diagnostic card under the score; the top right keeps an administrator pill (green when administrator, amber and clickable in limited mode), Languages and the theme. The speed test option and the screen test moved to Settings.
- 235 tests.

## 1.7.1

- **Side menu** instead of the top tabs, with an icon per entry; the language choice is a single "Languages" button at the top right.
- **Cleanup tab.** Removes temporary files, thumbnail cache, old error reports and (admin) Windows temp and update caches, after a confirmation. Pictures, videos, documents, archives and programs in a Temp folder are never deleted, the Recycle Bin is only emptied if ticked, and every category has an age limit.
- **Drivers tab.** Searches Windows Update for driver updates and installs the ones you choose (administrator mode); only drivers published by Microsoft.
- **Fix everything button** in the Diagnostic: one confirmation, then every fix that needs no choice (power plan, refresh rate, proxy, game capture, Game Mode, temporary files); each remains undoable.
- **PDF report** in addition to HTML.
- **Solutions renamed Improvements** (four languages). The Improvements and Speedtest tabs are the premium ones once the subscription exists; the rest stays free.
- Report fixes: memory at base speed is no longer shown as fine, readable socket name (LGA1200...), platform examples translated, streaming apps no longer flagged as preinstalled software, and a suggestion to move files to another drive when C: is full.
- 215 tests.

## 1.7.0

- **Speedtest tab.** Measures latency, jitter, download and upload speed over several connections to Cloudflare's public servers, with a live gauge, what your connection allows (HD, 4K, video calls, online gaming) and the last five tests. Jitter ignores isolated spikes.
- **Settings tab.** Launch PulseCheck when Windows starts (it appears in Task Manager, Startup tab, and in Windows Settings > Apps > Startup), always run as administrator for fuller results (manual launches only, never at sign-in), the PulseCheck icon on the Desktop (offered at first launch), and the theme.
- **The automatic check now uses the Startup entry** instead of a scheduled task at sign-in (the weekly Sunday check stays a scheduled task). Versions 1.5 and 1.6 are migrated; a copy never takes over the tasks of another copy.
- **Solutions: the best investment.** The tab now opens on the part to upgrade first for your usage and why, then the four parts (graphics card, processor, memory, storage) at a glance: good enough or to upgrade.
- **New tagline:** "Complete PC and network check-up, with advice tailored to you" (four languages, site, Store).
- **Trial and subscription code (30 days free, then 4.99 EUR per month), switched off.** It stays off until the subscription exists in Partner Center, so nobody is locked out before they can subscribe.
- Store package: StartupTask declared (off until turned on in the app), Windows Runtime APIs (target framework net8.0-windows10.0.19041.0).
- 177 tests.
## 1.6.1

- **The automatic check has its own tab**, next to Solutions, with a small "NEW" badge (it turns into a green "ON" badge once enabled). The tab holds the activation card (turn on, change frequency, turn off) and the list of the five latest checks, each with a button that opens its report. The Diagnostic tab now keeps the score ring and the area tiles.
- Capture modes used for the documentation no longer show a window on screen.
## 1.6.0

- **New look.** The Diagnostic tab opens on a big score ring with a verdict (excellent, good, needs attention, poor) and one tile per area (system and storage, security, network, new-PC checks), each showing "all good" or how many items to check. Dark is now the default theme (your choice with the theme button is remembered), with a refined dark palette, rounded cards and a slimmer scroll bar.
- **New logo: the score ring with a pulse line.** Redrawn for every size: the pulse line from 44 px up, a ring with a centre dot at 16, 24 and 32 px where a line cannot be read. The app header uses a 256 px image instead of stretching a small icon. Store package: high-DPI variants (100 to 400 %) of every logo, and "unplated" taskbar and app-list icons so Windows does not paint a coloured plate behind the corners. The drawing script is `packaging/make-logo.ps1`.
- 141 tests.
## 1.5.0

- **New: automatic check.** PulseCheck can now check the PC by itself, in the background, without opening a window: after each startup, once a day, or once a week (your choice). Each check is read-only, saves an HTML report in `Documents\PulseCheck\Rapports` (the 20 latest are kept) and shows a notification with the score; clicking it opens the report.
- It is offered once at first launch in a clear window with three frequency cards, and stays pinned at the top of the Diagnostic tab (turn off, change frequency, open the latest report). It is off until you turn it on, needs no administrator rights, and uses two Windows scheduled tasks for your account that you can see in the Task Scheduler.
- The tasks repair themselves if the app is moved or updated. In the Microsoft Store package they start the app through its `pulsecheck.exe` execution alias (declared in the manifest).
- Background errors never show a window; they go to the local `error.log`.
- Four languages. 14 new tests (141 in total), including a validation of both task definitions by the real Windows Task Scheduler (nothing registered by the tests).
## 1.4.1

- The Solutions tab no longer says "PulseCheck changes nothing for you", which was out of date since the Fix buttons. It now says nothing is changed unless you press Fix and confirm (four languages).
- **Fixed: "Remove preinstalled Store apps" offered things it cannot remove.** It listed leftovers and classic programs that registered an identity from their own folder (for example Norton in Program Files), and then failed with only the program's name. It now offers only real Store packages, the scan warning uses the same list, and a failure shows the reason. Found by testing the packaged app.
- Microsoft Store package: the build script reads the version from the project and the manifest turns off registry/file write virtualization, so the fixes act on the real Windows settings. Not published on the Store yet.

## 1.4.0

Hardening release. No new feature: it fixes what a review and a bug hunt found.

- **Safer temporary-file cleanup.** It now refuses any folder that is not clearly a temp folder (a drive root, Documents, the user profile or a system folder), never follows a folder junction or symbolic link out of the temp folder, and its preview stops counting after 20,000 files or 3 seconds instead of freezing the window.
- **No more silent crashes.** An unexpected error now shows a clear message, keeps the app running and saves technical details in a local `error.log`. Nothing is sent.
- **Faster scans when the connection is down.** A host that does not answer the first three pings is declared unreachable at once, and the DNS lookup has a 5-second limit. Before, an offline scan could look stuck for over a minute.
- **Type-safe registry reads** for Secure Boot, the proxy switch and game capture, so an unexpected value no longer aborts a whole check.
- **Website:** a "Windows or my browser blocks the download" answer in four languages, shorter search descriptions, an updated privacy policy.
- **Tests:** 102 automated tests, including 5,000 random PCs thrown at the advisor, real apply/undo of every fix against a scratch registry, junction and path-safety cases, and an offline-ping test. Tests run sequentially because they share global state.

## 1.3.1

- Fixed "The calling thread cannot access this object" when applying the *Remove preinstalled Store apps* and *Startup programs* fixes. The dialog selection is now read on the UI thread before the background work starts.

## 1.3.0

- **One-click fixes** next to warnings, with a confirmation that lists exactly what will change, a local log (`changes.log`) and **Undo** for most of them: game capture, Game Mode, proxy, power plan, refresh rate, startup programs, restart, temporary files, preinstalled Store apps.
- Where PulseCheck cannot fix something safely (antivirus, firewall, drivers, BIOS), the button opens the right Windows page instead.

## 1.2.0

- **Solutions tab:** quick wins, settings for your hardware, and upgrades explained "A + B", for four usage profiles (gaming, video/3D/photo, work, development).

## 1.1.0

- New design (light and dark themes, score gauge, "needs your attention" list, language switcher), four languages, unit tests, and GitHub Actions builds with a SHA-256 hash and a signed build attestation.

## 1.0.0

- First release: PC and network health check for new computers.



