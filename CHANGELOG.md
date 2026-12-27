# Changelog

## [1.2.2](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.2) — 2026-12-27

The Windows installer is **unsigned**. See the [test results and one-time release exception](docs/VALIDATION.md#version-122).

### Fixed

- Restored wallpaper animation on desktops where Explorer had not created a background layer behind the icons.
- When switching from a solid background, Singularity now waits for Windows to confirm the fallback wallpaper before retrying.
- Wallpaper cleanup preserves unrelated PNG files and images needed for restoration.
- Icon capture now detects incompatible Explorer placement settings before moving an icon and verifies its position again before completing the action.
- A failed audio device can reopen on the next icon sound after the device becomes available.
- Switching views isolates delayed media notifications from the previous video. Repeated video timestamps no longer mask a stalled stream.

## [1.2.1](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.1) — 2026-12-14

### Added

- Added **Emerald Aurora**, a Studio preset with a green accretion disc, violet and green dust, and orbiting stars.
- Added a red dot to the system tray icon when a stable update is available. The tooltip shows the new version.

### Changed

- Singularity now checks for updates every hour, up from once every 12 hours.
- **GPU quality** now adjusts to the highest resolution each display can run smoothly within the selected limit. Studio shows the resolution in use.
- **Battery saver** now activates only on battery power at 20% charge or below, or when Windows reports a low or critical battery.

### Fixed

- Fixed a freeze in real-time rendering when the selected resolution exceeded the GPU’s capacity.
- Fixed multiple GPU quality options appearing selected when hovering over the list.
- Fixed a startup issue that could delay update checks while the wallpaper loaded.

## [1.2.0](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.0) — 2026-12-14

### Added

- Added installation options for the current Windows account or all users.
- Added **Uninstall Singularity** to the system tray menu.
- Added separate uninstall options for deleting personal data and removing the shared startup service.
- Added **Remove my Singularity data** to the Start menu for individual accounts on shared PCs.
- Added **Emerald Aurora** as a disc color in Studio.
- Added automatic cleanup of incomplete update downloads.

### Changed

- Refined disc lighting, orbital motion, and the photon ring in the real-time **Edge** and **Top** views.
- Updated the dust colors in **Glacial Void** and **Crimson Nebula** and added a violet-to-green gradient to **Violet Debris Belt**.
- Reduced memory spikes during video playback and GPU usage for paused and static wallpapers.
- Upgrades now preserve the original installation scope and startup preferences.
- Singularity can now be uninstalled while running. It stops active effects and restores the desktop, icons, and audio before removal.
- The updater now verifies the installer version, size, and SHA-256 checksum on every download and retry.

### Fixed

- Fixed a rendering bug that left only the black hole and nearby stars visible.
- Fixed missing stars and dust after switching from **Event Horizon** to another preset.
- Fixed delays when deactivating Singularity alongside Wallpaper Engine.
- Fixed incomplete uninstalls caused by locked application files.
- Fixed update failures caused by outdated installer sizes and checksums.

## [1.1.0](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.1.0)

Introduced native Direct3D playback, adaptive rendering, the startup service and in-app updates. [Full notes](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.1.0)

## [1.0.0](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.0.0)

First public release of Singularity Interactive Desktop. [Full notes](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.0.0)
