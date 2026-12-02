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

1. Download the installer from the official GitHub release, optionally verifying it against the accompanying SHA256SUMS.txt.
2. Run the installer and choose whether to enable startup with Windows. High-priority service startup is the default; Windows may request administrator approval.
3. Launch Singularity and activate the wallpaper. Enable additional desktop effects only when you want them.

Windows 10 (build 19041 or newer) and Windows 11 x64 are targeted, subject to Microsoft runtime support. Tested on Windows 11 x64. The installer includes the .NET runtime and installs Microsoft WebView2 Evergreen if missing. Internet access may be needed for that dependency.

The installer is **unsigned**; Windows may display a security warning or refuse it under stricter policies. Verify the source and checksum; do not disable security protections.

### Install with npm

Requires Node.js 20+ on Windows x64. Choose either method below.

**Option 1: Run directly with npx (recommended)**

```powershell
npx singularity-desktop
```

**Option 2: Install the CLI globally with npm, then run it**

```powershell
npm install -g singularity-desktop
singularity-desktop
```

Both methods download the official versioned Windows installer, verify its SHA-256 checksum, and open the setup wizard. Installing the npm CLI alone does not install the desktop application. Windows may request administrator approval during setup.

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

Run the newer release installer over an existing public release. Settings and startup choice are preserved; normal downgrades are blocked. The sidebar checks GitHub for stable releases every 12 hours and on demand. When a newer release is available, the update button downloads the official installer, verifies its SHA-256 checksum and version, and runs a silent in-place upgrade. Installation requires a user click; background checks never install automatically.

For the exact previously distributed internal development build 1.4.9 only, the maintainer can explicitly migrate to the first public 1.0.0 release with /MIGRATEDEV=1. The installer checks both the old executable version and its SHA-256 before permitting this one-time exception. Arbitrary downgrades are not allowed.

## Performance

Singularity adapts to hardware instead of forcing a high-resolution shader on every laptop. Tested on Windows 11 with Intel UHD Graphics and a 2 GB NVIDIA Quadro P520. At maximum appearance settings, both adapters fell back from the requested procedural tier to video when the rendering budget was not met. Native 16K performance is not guaranteed.

| Hardware | Recommended starting point |
| :--- | :--- |
| Low-end or battery-powered laptop | Video or static, modest star count |
| Everyday desktop | Auto rendering, hardware-recommended frame rate |
| Dedicated GPU | Try real-time rendering; allow adaptive fallback |

See the [technical guide](docs/TECHNICAL.md) and [release evidence](Release/RELEASE-STATUS.md) for details and testing limitations.

## Privacy and safety

Effects are processed locally. Devour captures the desktop in memory and does not intentionally save or upload screenshots. Windows paging and crash dumps are outside the app's control. Background audio is temporarily muted during Classic Devour and restored on completion or recovery. The window effect does not prevent normal window closing; unsupported captures or bursts beyond the safety budget may skip animation.

See [SECURITY.md](SECURITY.md) for responsible reporting.

## Development

Built with C#, .NET 10, WinForms, Direct3D 11, Media Foundation, HLSL and a small C++ startup service. WebView2 remains an automatic compatibility fallback.

Requirements: Windows x64, .NET 10 SDK, MSVC x64 Build Tools and Windows SDK, WebView2 Evergreen Runtime and Inno Setup 6 (for installer creation).

```powershell
git clone https://github.com/mtsk-studio/singularity-desktop.git
cd singularity-desktop
.\Release\Build-Local.ps1 -PublishOnly
```

For an installer, obtain the official [Microsoft WebView2 Evergreen Bootstrapper](https://developer.microsoft.com/microsoft-edge/webview2/), save it under Installer/MicrosoftEdgeWebview2Setup.exe, and run Release/Build-Local.ps1 with the appropriate Inno Setup compiler path. The build verifies the bootstrapper signature.

Generated binaries, personal settings and local audit files are excluded from the source repository.

## Contributing

Bug reports, compatibility feedback, documentation improvements and focused code contributions are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening an issue or pull request.

## License & credits

Original project code and creator-owned artwork are available under the [MIT License](LICENSE). Third-party recordings and components retain their separate terms; see [Third-party notices](THIRD-PARTY-NOTICES.md) and [audio credits](SingularityDesktop/WebWallpaper/audio/CREDITS.txt).

The original black-hole artwork was created using a custom simulation. Singularity is independently developed by MTSK Studio.

<p align="center"><a href="https://github.com/mtsk-studio">MTSK Studio</a>  |  <a href="https://www.instagram.com/mtsk.studio/">Instagram</a></p>

