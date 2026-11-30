# PulseCheck

**Free, open-source PC and network health check for Windows: a complete check-up with advice tailored to how you use your PC.**
Run it any time something feels slow or the connection drops, after buying a PC (before the return window closes), or just to keep your PC in good shape. Every result is explained in plain words, and fixes only happen when you confirm.

**[Website and download](https://brillant000.github.io/PulseCheck/)** · [Latest release](https://github.com/Brillant000/PulseCheck/releases/latest) · [Privacy](https://brillant000.github.io/PulseCheck/privacy.html)

![PulseCheck main window](docs/shots/app-en-light.png)

## What it checks

| Area | Checks |
|---|---|
| **Hardware** | CPU, memory, graphics, drives, display resolution and refresh rate, BIOS and serial number |
| **Setup and settings** | Windows activation, memory speed and channels (XMP/EXPO), battery wear, preinstalled extras, drive type and health |
| **Health and security** | CPU and memory load, free space, drive health, drivers in error, startup programs, Defender, firewall, Secure Boot, TPM, Windows updates, crashes and disk errors |
| **Network** | Router, ping, packet loss, jitter, Wi-Fi signal, DNS, web access, proxy and VPN, optional speed test, and a verdict on *where* the connection fails (PC, router, provider or DNS) |

### Improvements, not just problems

The **Improvements** tab compares your hardware with your screen and what you use the PC for (gaming, video/3D/photo, work and study, development) and explains what to change, in order of value:

- **Quick wins, free**: refresh rate stuck below the monitor's maximum, memory not at its rated speed (XMP/EXPO), old graphics driver, Game Mode, startup programs, power plan, low disk space. Each comes with the exact menu to open.
- **Settings for your hardware**: graphics presets matched to your card and display, the right upscaler (DLSS, FSR or XeSS) and a sensible frame cap.
- **Upgrades, explained "A + B"**: for example *A: your graphics card is class 4 of 10, B: your 1440p 144 Hz screen needs class 7 → pick a class 7 card*, with a cost range and what to check first (power supply, case, motherboard, RAM type). Laptops are never told to swap a soldered GPU or CPU.

![Improvements tab](docs/shots/sol-en-light.png)

Performance classes (1 to 10) are estimates kept in [`src/Data/hardware.json`](src/Data/hardware.json). PulseCheck has no ads and no affiliate links.

### One-click fixes

Next to a warning you may see **Fix**. It never runs by itself: PulseCheck first shows exactly what it will change, you confirm, and it is recorded in a local log (`%LOCALAPPDATA%\PulseCheck\changes.log`). Most fixes have **Undo**.

| Fix | What it changes | Undo |
|---|---|---|
| Game capture off, Game Mode on | Two or three Windows settings for your account | Yes |
| Proxy off | The Windows proxy switch for your account | Yes |
| Power saver to Balanced | The active power plan | Yes |
| Full refresh rate | The display mode, only to a mode Windows confirms is supported | Yes |
| Startup programs | Switches off the ones you tick, like Task Manager. Nothing is uninstalled | Yes |
| Restart | Restarts in 60 seconds | Cancel during the countdown |
| Clean temporary files | Deletes temp files not used for 3 days. Skips files in use. Photos, videos, documents, archives and programs, downloads and the Recycle Bin are never touched | No |
| Remove preinstalled Store apps | Removes the Store apps you tick, for your account | No (reinstall from the Store) |

![Confirmation before a fix](docs/shots/fix-en-light.png)

The **Fix everything** button of the Diagnostic applies, after a single confirmation, the fixes that need no choice (power plan, refresh rate, proxy, game capture, Game Mode, temporary files); each one stays undoable.

PulseCheck does not change your antivirus, firewall or BIOS and never installs programs. The only thing it can install, when you ask in the Drivers tab, is a driver update that Microsoft publishes through Windows Update. For findings it cannot fix safely, the button opens the right Windows page instead.

Every finding comes with a plain-language fix. You also get a health score out of 100, a "needs your attention" list, a one-click summary to copy, a shareable HTML report and a full-screen dead-pixel test.

English, Français, Español and Deutsch. Light and dark themes follow Windows.

## The other tabs

- **Speedtest:** a mark out of 10 and a verdict in plain words, then for each use (browsing, 4K, online gaming, group video calls) the minimum it asks for against what you have, a tip when something is tight and the last tests. It exchanges random test data with Cloudflare's servers (speed.cloudflare.com) only when you start it.
- **Cleanup:** removes temporary files, thumbnail cache, old error reports and (as administrator) the Windows temp and update caches, after a confirmation. Pictures, videos, documents, archives and programs in a Temp folder are never deleted, the Recycle Bin is only emptied if you tick it, and a text list of every deleted file is kept.
- **Drivers:** looks for the driver updates Windows Update offers for your PC and installs the ones you choose (administrator mode). Only drivers published by Microsoft.
- **Improvements:** the best component to upgrade first for your usage (gaming, video/3D/photo, work, development) and why, with your four main parts compared.
- **Settings:** launch at Windows startup (listed in Task Manager > Startup), always run as administrator, include the quick speed estimate in the analysis, Desktop icon, theme, screen test.
- **PDF and HTML reports**, and a score trend over your last analyses. You can set a finding aside with **Ignore** (it stops counting in the score, and comes back with **Show again**).

The Improvements and Speedtest tabs are planned as a Premium subscription (30-day free trial); everything else stays free and open source.
## Automatic check

PulseCheck can check your PC by itself, in the background, without opening a window: after each startup, once a day or once a week. Each check is read-only, saves an HTML report in `Documents\PulseCheck\Rapports` and shows a notification with the score. It is offered at first launch, off until you turn it on, needs no administrator rights, and can be turned off from the same card. The checks follow PulseCheck's fixed diagnostic rules; nothing is sent anywhere.
## Download and verify

Download `PulseCheck.exe` from the [latest release](https://github.com/Brillant000/PulseCheck/releases/latest). Nothing to install (Windows 10/11, 64-bit, .NET is bundled).

The file is not code-signed yet, so Windows SmartScreen may show "Windows protected your PC": choose **More info, then Run anyway**.
Releases are built by GitHub Actions from this source. To check yours:

```powershell
Get-FileHash .\PulseCheck.exe -Algorithm SHA256      # compare with PulseCheck.exe.sha256
gh attestation verify .\PulseCheck.exe --repo Brillant000/PulseCheck
```

For the most complete results, use **Run as administrator** (the TPM check needs it).

## Privacy

100 % local. No account, no telemetry, nothing uploaded. Scanning is read-only. The only network traffic is the connection test: ping to your router, `1.1.1.1` and `8.8.8.8`; a DNS lookup and an HTTPS connection to `www.microsoft.com`; one small request to `www.msftconnecttest.com`; and, if you tick it, a 10 MB download from `speed.cloudflare.com`.
Details: [privacy policy](https://brillant000.github.io/PulseCheck/privacy.html). To report a vulnerability, see [SECURITY.md](SECURITY.md).

If PulseCheck meets an unexpected error, it shows a message and saves technical details in `%LOCALAPPDATA%\PulseCheck\error.log`. Nothing is sent: check the file before sharing it, as it can contain file paths.

## Known limitations

- **Not code-signed yet**, so Windows SmartScreen or Smart App Control may warn or block it. Check the SHA-256 hash and the build attestation (see above).
- **Tested on few machines.** Behaviour on other laptops, desktops and Windows builds may differ. Please [report problems](https://github.com/Brillant000/PulseCheck/issues).
- **Estimates, not measurements:** graphics and processor classes, battery wear and "preinstalled extras" are indicators. Check the power supply, case and motherboard yourself before buying hardware.
- **Not covered:** administrator-only fixes (firewall, antivirus, services), driver updates, BIOS settings such as XMP/EXPO, and desktops with several displays (only the primary display is used).
- Windows 10 and 11, 64-bit only.

## Build from source

Requires Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test PulseCheck.sln -c Release
cd src; dotnet run -c Release
```

Contributions, translations and new checks are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md).

## Limitations

- Windows only. A few checks need administrator rights.
- Heuristics, not guarantees: battery wear, preinstalled-software detection and similar checks are indicators, not proof. The score is a rough guide.
- Not affiliated with Microsoft. "PC Health Check" is a separate Microsoft product.

## License

[MIT](LICENSE). Provided "as is", without warranty.
