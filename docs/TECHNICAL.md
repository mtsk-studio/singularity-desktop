# Technical guide

## Startup behavior

The app uses the supported per-user Windows Run registration, starts quietly at sign-in when allowed, and initializes the wallpaper renderer before desktop icon enumeration and creates the Devour host only when enabled. Window-close media decoding runs off the UI thread. The native static fallback remains on the desktop across normal Windows shutdown when startup is enabled; the interactive wallpaper attaches only after a drawable frame and Explorer are available. Windows controls process launch order and may delay startup apps. Singularity does not modify global startup delays, run before sign-in, or prevent user-requested exit. No guaranteed sub-second readiness time is claimed.

## Space environment

Enable Realistic space and Space debris / rocks in the sidebar Appearance section. Singularity Studio > Appearance offers density, size, drift and nebula intensity controls. Studio > Presets > Cosmic Debris Field is an optional preset for the active view. The existing star count drives the decorative density; zero stars removes the extra environment. Static and battery modes freeze motion; battery mode reduces the rock count. The original black-hole assets remain unchanged. Moving debris uses the original slow elliptical orbital drift. Occasional gradual eccentricity changes bring individual rocks near the selected application effect radius; entry commits to spiral capture with radial stretching. Replacements enter from outside the screen. Up to 32 rocks (13 on battery). Devour excludes the rock canvas from the desktop screenshot and transfers the rock simulation independently for whole-rock absorption, separate circular restoration and handback. Fullscreen and maximized coverage suppress independent rocks throughout Devour. Over ordinary windows, restored foreground rock pixels may remain stationary in a click-through layer until selection or a window focus/geometry change; the layer never requests activation. The selected application effect radius influences capture eligibility around the visual hole, but the rock horizon remains independent of the movable application-capture center. Static and zero-drift modes freeze motion. The cinematic rupture plays an original offline depth-integrated 48-frame plasma atlas; it is artistic, not a physically accurate black-hole explosion. Both restoration sounds retain their original timing.

## Controls

| Feature | Location or action |
| --- | --- |
| Devour | Devour > Enable Devour; Behavior shortcuts; Ctrl+D / Escape |
| Devour speed | Devour > Animation speed |
| Explosion | Sound > Restoration explosion |
| Window closing | Gravity & Capture > Black hole window closing |
| Window close speed | Gravity & Capture > Window close animation speed |
| Sound | Independent Devour, icon and window-close controls |
| Appearance | Visual customization studio |
| Performance | Advanced > Performance & Graphics |
| Exit / uninstall | Tray > Exit; Windows Installed Apps |

Desktop icon capture requires manual icon arrangement. Recycle mode is opt-in and moves eligible files to the Recycle Bin. Window closing is never intercepted by the animation; protected, unsupported or canceled captures can be skipped. Individual tabs inside a remaining top-level window are not animated.

Devour uses one pre-animation screenshot for absorption and restoration. Background video can advance normally beneath the overlay and display its current frame once restored. Shared-mode background audio is temporarily muted by a recovery helper; exclusive-mode audio or unavailable endpoints may behave differently. Screenshots are processed in memory; no screenshot files are intentionally written. OS paging, caches and crash dumps are controlled by Windows. No live recording or upload is performed.

## Build from source

Requires the .NET 10 SDK, Windows x64, Microsoft WebView2 Evergreen Runtime for testing, and Inno Setup 6 for installer compilation.

```powershell
dotnet publish .\SingularityDesktop\SingularityDesktop.csproj -c Release -r win-x64 --self-contained true -o .\publish
```

Obtain the WebView2 Evergreen Bootstrapper from [Microsoft](https://developer.microsoft.com/microsoft-edge/webview2/), verify its Authenticode signature, and save it as `Installer\MicrosoftEdgeWebview2Setup.exe`. Run `.\Release\Build-Local.ps1` from the project root to publish, include the exact dependency license notices, verify the bootstrapper and compile `dist\Singularity-Setup.exe`. Use `-PublishOnly` for a portable publish directory with runtime and SDK license notices. Check the compiler's license before commercial use. Generated files and bootstrapper are ignored by Git.

- `SingularityDesktop/`: runtime source and required visual/audio assets.
- `Installer/`: installer recipe and original installer artwork.
- `Release/`: release status, asset provenance and signing/verification tools.

Settings and recovery files are stored in the current user's LocalAppData/Singularity/Settings. The native rendering host uses local WebView2 messaging; no localhost HTTP server is started. The renderer blocks external resource requests, popups, downloads and permission grants. Uninstall restores owned Windows integrations where recovery succeeds. Development tests, historical snapshots and local-only build artifacts are archived separately from the publication tree.

