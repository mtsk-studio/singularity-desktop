<p align="center">
  <img src="docs/media/app-icon-tilted.png" width="224" alt="Official Singularity application icon">
</p>

<h1 align="center">Singularity</h1>

<p align="center">
  <a href="https://github.com/mtsk-studio/singularity-desktop/releases/latest"><img src="docs/media/singularity-banner-animated.webp" alt="Singularity  -  Interactive Desktop. Bring the gravity of a black hole to your Windows desktop." width="100%"></a>
</p>

<p align="center">
  <a href="#install"><b>Install</b></a> ·
  <a href="#features">Features</a> ·
  <a href="#updates">Updates</a> ·
  <a href="#uninstall">Uninstall</a> ·
  <a href="#development">Development</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

<p align="center">
  <a href="https://github.com/mtsk-studio/singularity-desktop/actions/workflows/build.yml"><img alt="Windows build" src="https://github.com/mtsk-studio/singularity-desktop/actions/workflows/build.yml/badge.svg"></a>
  <a href="https://github.com/mtsk-studio/singularity-desktop/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/mtsk-studio/singularity-desktop?style=flat-square&color=b98b43"></a>
  <a href="https://github.com/mtsk-studio/singularity-desktop/releases"><img alt="Total installer downloads" src="https://img.shields.io/github/downloads/mtsk-studio/singularity-desktop/Singularity-Setup.exe?label=installer%20downloads&displayAssetName=false&style=flat-square&color=b98b43"></a>
  <img alt="Windows 10 and 11 x64" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-b98b43?style=flat-square">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/License-MIT-b98b43?style=flat-square"></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-b98b43?style=flat-square">
</p>

**Singularity** brings an interactive black hole to your Windows desktop. Customize the wallpaper for each display and add gravity effects to icons and windows. All effects run locally.

## Install

For **Windows 10 and 11 (x64)**, download and run **Singularity-Setup.exe** from the [latest release](https://github.com/mtsk-studio/singularity-desktop/releases/latest).

The installer is unsigned. Windows may display a security warning.

### Install with npx

Requires Node.js 20 or later.

```powershell
npx singularity-desktop
```

## Features

| Edge view | Top view |
| :---: | :---: |
| ![Black hole and accretion disc seen from the side](docs/media/edge-preview.jpg) | ![Accretion disc seen from above](docs/media/top-preview.jpg) |

- **Studio** — Choose a preset or adjust the disc, stars, nebulae, and debris. Save your own presets.
- **Desktop gravity** — Draw icons into orbit or scatter them across the desktop. Optional Recycle Bin capture moves files to the Recycle Bin.
- **Window effects** — Animate windows as they close and adjust the speed and sound.
- **Classic Devour** — Enable Devour and press <kbd>Ctrl</kbd> + <kbd>D</kbd> to pull the desktop into the black hole. Press the shortcut again or <kbd>Esc</kbd> to restore it.

### Icon capture

Capture needs free icon placement. Right-click an empty area of the desktop and open **View** to check **Auto arrange icons** and **Align icons to grid**. Both must be off for capture. Singularity leaves these settings unchanged. Re-enabling alignment in Explorer can rearrange icons.

### Performance and graphics

Choose a static wallpaper, video playback, or real-time GPU rendering. In real-time mode, **GPU quality** sets the maximum resolution. Singularity adjusts the resolution for each display to keep motion smooth.

**Battery saver** only applies when unplugged. If enabled, it activates at 20% charge or below, or when Windows reports a low or critical battery.

## Updates

Singularity checks for updates at startup and every hour. A red dot on the tray icon indicates an available update. Open Settings to install it or select **Check for updates** to check manually.

## Uninstall

Right-click the tray icon and select **Uninstall Singularity**, or remove Singularity from **Windows Settings → Apps**. Singularity restores the desktop, icons, and audio before removal.

You can keep or delete your settings and presets. Removing the shared startup service is a separate option.

## Development

- [Build from source](build/README.md)
- [Technical guide](docs/TECHNICAL.md)
- [Windows test results and coverage](docs/VALIDATION.md)
- [Contributing](CONTRIBUTING.md)
- [Report a security issue](SECURITY.md)

## License

[MTSK Studio](https://github.com/mtsk-studio) licenses the original code and artwork under the [MIT License](LICENSE). Third-party components and recordings are covered by their own licenses. See [third-party notices](THIRD-PARTY-NOTICES.md) and [audio credits](SingularityDesktop/WebWallpaper/audio/CREDITS.txt).
