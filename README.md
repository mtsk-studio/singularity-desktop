<p align="center">
  <img src="docs/media/app-icon-tilted.png" width="224" alt="Official Singularity application icon">
</p>

<h1 align="center">Singularity</h1>

<p align="center">
  <a href="https://github.com/mtsk-studio/singularity-desktop/releases/latest"><img src="docs/media/singularity-banner-animated.webp" alt="Singularity  -  Interactive Desktop. Bring the gravity of a black hole to your Windows desktop." width="100%"></a>
</p>

<p align="center"><b>More than a wallpaper. A desktop with gravity.</b><br>
Transform Windows into an interactive cosmic environment with cinematic black-hole effects, local processing and a customizable rendering studio.</p>

<p align="center">
  <a href="https://github.com/mtsk-studio/singularity-desktop/releases/latest"><b>Download</b></a>  |
  <a href="#features">Features</a>  |
  <a href="#install">Install</a>  |
  <a href="#performance">Performance</a>  |
  <a href="#development">Development</a> | <a href="#contributing">Contributing</a>
</p>

<p align="center">
  <a href="https://github.com/mtsk-studio/singularity-desktop/actions/workflows/build.yml"><img alt="Windows build" src="https://github.com/mtsk-studio/singularity-desktop/actions/workflows/build.yml/badge.svg"></a>
  <a href="https://github.com/mtsk-studio/singularity-desktop/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/mtsk-studio/singularity-desktop?style=flat-square&color=b98b43"></a>
  <a href="https://github.com/mtsk-studio/singularity-desktop/releases"><img alt="Total installer downloads" src="https://img.shields.io/github/downloads/mtsk-studio/singularity-desktop/Singularity-Setup.exe?label=installer%20downloads&displayAssetName=false&style=flat-square&color=b98b43"></a>
  <img alt="Windows 10 and 11 x64" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-b98b43?style=flat-square">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/License-MIT-b98b43?style=flat-square"></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-b98b43?style=flat-square">
</p>

---

## What's new in [v1.2.1](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.1)

- **Smoother real-time rendering.** Choose a maximum GPU quality. Singularity tests progressively larger targets and shows the quality your display can sustain. Moving the pointer through the list keeps your selection intact.
- **Low-battery mode.** When enabled, battery saver activates only while unplugged at 20% charge or below, or when Windows reports low or critical battery while unplugged.
- **Emerald Aurora.** Open Studio > Presets for a green disc, violet and green dust, and orbiting stars.
- **Hourly update checks.** A red dot on the tray icon signals a newer stable release. Hover over the icon to see the version.

**Updating from 1.1.0 or 1.2.0?** Close Studio, finish any desktop effects and select **Check for updates** in the sidebar. Select **Update available - 1.2.1** to install. You can also run the [official installer](https://github.com/mtsk-studio/singularity-desktop/releases/download/v1.2.1/Singularity-Setup.exe) over your existing installation.

See the [full changelog](CHANGELOG.md) and [validation results](docs/VALIDATION.md).

## Two perspectives, one singularity

<table>
<tr><td width="50%"><img src="docs/media/edge-preview.jpg" width="100%" alt="Edge-view bundled black-hole artwork"></td><td width="50%"><img src="docs/media/top-preview.jpg" width="100%" alt="Top-view bundled black-hole artwork"></td></tr>
<tr><td align="center"><b>Edge view</b>  -  cinematic accretion disk</td><td align="center"><b>Top view</b>  -  orbital perspective</td></tr>
</table>

<sub>Actual bundled artwork illustrating the two renderer perspectives.</sub>

## Features

| Experience | What it does |
| :--- | :--- |
| **Live wallpaper** | Edge and top views, palettes, gravitational motion, stars, nebulae and drifting debris. |
| **Devour Classic and Shutdown** | Cinematic desktop absorption and restoration; optional dedicated shutdown shortcut. |
| **Window effects** | Optional cloth-like window-close absorption, grouped effects and independent speed and sound controls. |
| **Desktop gravity** | Visual-only icon capture, orbital ejection, random repositioning and explicitly opt-in Recycle Bin capture. |
| **Singularity Studio** | Tune the appearance, create personal presets and configure supported displays. |
| **Adaptive rendering** | Video, static and real-time GPU modes; hardware-aware quality, battery and fullscreen policies. |

## Install

**[Download Singularity-Setup.exe](https://github.com/mtsk-studio/singularity-desktop/releases/latest/download/Singularity-Setup.exe)**

1. Download the installer and [SHA256SUMS.txt](https://github.com/mtsk-studio/singularity-desktop/releases/latest/download/SHA256SUMS.txt) from the same release. Compare the checksum with the output of `Get-FileHash .\Singularity-Setup.exe -Algorithm SHA256` in PowerShell.
2. Choose the current account (`%LOCALAPPDATA%\Programs`) or all users (`Program Files`, administrator approval required). Choose whether Singularity should start at logon. The optional startup service also requires administrator approval.
3. Launch Singularity and activate the wallpaper. Each Windows account has its own preferences and presets.

Windows 10 (build 19041 or newer) and Windows 11 x64 are targeted, subject to Microsoft runtime support. Tested on Windows 11 x64. The installer includes the .NET runtime and installs Microsoft WebView2 Evergreen if missing. Internet access may be needed for that dependency.

The installer is **unsigned**; Windows may display a security warning or refuse it under stricter policies. Verify the source and checksum; do not disable security protections.

### Install with npx

Requires Node.js 20+ on Windows x64. Run:

```powershell
npx singularity-desktop
```

The npm wrapper downloads the official **v1.2.1** installer from GitHub, verifies its size and SHA-256, then opens the setup wizard. To check the wrapper version without starting setup, run `npx singularity-desktop@latest --version`. [WinGet approval](https://github.com/microsoft/winget-pkgs/pull/494385) is pending.

[View the official npm package](https://www.npmjs.com/package/singularity-desktop)

### Quick controls

| Action | Control |
| :--- | :--- |
| Classic Devour | Enable Devour, then Ctrl+D |
| Restore | Same shortcut or Escape |
| Visual customization | Singularity Studio |
| Window animation | Window effects |
| Startup / performance | Advanced |

Classic Devour is a cinematic effect, not a security lock. Windows Win+L remains available. Recycle capture is opt-in; it moves eligible files to the Recycle Bin.

### Updates

Singularity checks GitHub at startup, once an hour while running and on demand. Failed checks retry after 30 minutes. A red dot on the tray icon indicates a newer stable release. Download and installation still require your approval.

The updater refreshes release details before each download or retry and checks them again after download. If an asset changes or fails verification, the update stops. Retry from the sidebar.

Updates preserve your preferences, startup choice and installation scope. To switch between current-account and all-users installations, uninstall first, keep your personal data and run setup again in the new scope. Normal downgrades are blocked.

### Uninstall

Choose **Uninstall Singularity** from the tray or use **Windows Settings > Apps > Installed apps**. Confirm removal and let Singularity stop its effects and restore the desktop. If recovery fails or files are locked, resolve the issue and retry.

Removing personal data, including presets, and removing the shared startup service are separate choices. Other users can run **Remove my Singularity data** from their own Start menu before a complete all-users cleanup. Shared runtimes stay installed.

## Performance

Singularity adapts to hardware instead of forcing a high-resolution shader on every laptop. Tested on Windows 11 with Intel UHD Graphics and a 2 GB NVIDIA Quadro P520. At maximum appearance settings, both adapters fell back from the requested procedural tier to video when the rendering budget was not met. Native 16K performance is not guaranteed.

| Hardware | Recommended starting point |
| :--- | :--- |
| Low-end or battery-powered laptop | Video or static, modest star count |
| Everyday desktop | Auto rendering, hardware-recommended frame rate |
| Dedicated GPU | Try real-time rendering; allow adaptive fallback |

The design target is 100–150 MiB of private resident memory during normal native playback. Resolution, additional displays, graphics drivers and active effects affect usage. For measured results and the distinction between renderer and whole-app memory, see [performance testing](docs/VALIDATION.md).

See the [technical guide](docs/TECHNICAL.md) for details on how the renderer and recovery system work.

## Privacy and safety

Effects are processed locally. Devour captures the desktop in memory and does not intentionally save or upload screenshots. Windows paging and crash dumps are outside the app's control. Background audio is temporarily muted during Classic Devour and restored on completion or recovery. The window effect does not prevent normal window closing; unsupported captures or bursts beyond the safety budget may skip animation.

See [SECURITY.md](SECURITY.md) for responsible reporting.

## Development

Built with C#, .NET 10, WinForms, Direct3D 11, Media Foundation, HLSL and a small C++ startup service. WebView2 remains an automatic compatibility fallback.

Requirements: Windows x64, .NET 10 SDK, MSVC x64 Build Tools and Windows SDK, WebView2 Evergreen Runtime and Inno Setup 6 (for installer creation).

```powershell
git clone https://github.com/mtsk-studio/singularity-desktop.git
cd singularity-desktop
.\build\Build-Local.ps1 -PublishOnly
```

See the [build instructions](build/README.md) to compile a Windows installer, verify its contents or prepare a signed build. The [changelog](CHANGELOG.md) links to each version on GitHub Releases.

Generated binaries, personal settings and local audit files are excluded from the source repository.

## Contributing

Bug reports, compatibility feedback, documentation improvements and focused code contributions are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening an issue or pull request.

## License & credits

Original project code and creator-owned artwork are available under the [MIT License](LICENSE). Third-party recordings and components retain their separate terms; see [Third-party notices](THIRD-PARTY-NOTICES.md) and [audio credits](SingularityDesktop/WebWallpaper/audio/CREDITS.txt).

The original black-hole artwork was created using a custom simulation. Singularity is independently developed by MTSK Studio.

<p align="center"><a href="https://github.com/mtsk-studio">MTSK Studio</a>  |  <a href="https://www.instagram.com/mtsk.studio/">Instagram</a></p>
