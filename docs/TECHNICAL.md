# Technical guide

## Runtime layout

| Component | Purpose |
| --- | --- |
| `SingularityDesktop/Program.cs` | Process entry, single instance, recovery and maintenance arguments |
| `Configuration/Config.cs` | Preferences, version migration, preview snapshots and last-good recovery |
| `Desktop/MainForm.cs` and `Desktop/Lifecycle/` | Form composition, activation, startup, shutdown, tray and timers |
| `Desktop/Sidebar/`, `Controls/` and `Studio/` | Settings panels, reusable controls, shortcuts, visual presets and per-display editing |
| `Desktop/Capture/` and `Desktop/RecycleBin/` | Gestures, placement, recovery journal and optional Recycle Bin integration |
| `Interop/` | Native Windows and Explorer interfaces, input and icon positioning |
| `Effects/Devour/` and `Effects/WindowClose/` | Desktop and window animations, restoration and audio |
| `Rendering/Scene.cs` and `Rendering/Wallpaper.cs` | Per-display state packets and render budget |
| `Rendering/Direct3D/` and `NativeGpuVideo/` | Direct3D 11, Media Foundation, HLSL and cinematic composition |
| `Rendering/AdaptiveWallpaperHost.cs`, `Rendering/WebView/` and `WebWallpaper/` | Renderer selection, native recovery, WebView2 compatibility and assets |
| `Maintenance/Updates/` | Release checks, download verification and cleanup |

The registered update scope and tray command live in `Maintenance/InstalledCopy.cs`. Recovery preflight, startup ownership and profile cleanup live in `Maintenance/Removal.cs`.

Paths without a repository folder are relative to `SingularityDesktop/`. The partial form files share a single instance. MainForm owns the UI and routes input, while each connected display owns its renderer. Startup marker files are created by the publish script. Direct builds without these markers use WebView2.

## Startup behavior

The optional shared startup service checks the user’s Run registration and Windows approval. The app retains per-user scheduled task and Run fallbacks, starts quietly at sign-in when allowed, and initializes the wallpaper renderer before desktop icon enumeration and creates the Devour host only when enabled. Window-close media decoding runs off the UI thread. The native static fallback remains on the desktop across normal Windows shutdown when startup is enabled; the interactive wallpaper attaches only after a drawable frame and Explorer are available. Windows controls process launch order and may delay startup apps. Singularity does not modify global startup delays, run before sign-in, or prevent user-requested exit. No guaranteed sub-second readiness time is claimed.

## Real-time GPU rendering

In 1.2.1 the native renderer treats GPU quality as the highest tier to try. A 16K selection refers to an 8640-pixel square internal disc target. Each display starts at no more than 1080p. The probe measures the time between completed disc frames, excluding the first completion and one outlier per eight intervals. It targets 75% of the frame cap, bounded between 12 and 24 FPS. Paused, hidden, battery-restricted and interactive effect frames are excluded.

Before moving beyond 1440p, the renderer reads GPU timestamps without blocking and checks the estimated texture footprint against the adapter budget when available. A successful trial can move up one tier. A failed trial returns to the previous tier. The renderer reports the selected tier to Studio and continues checking for sustained slowdowns. The general frame limit still controls playback.

The native Direct3D and compatibility WebGL paths use the existing precomputed light paths for a non-rotating Schwarzschild black hole. Both now shade the two disc intersections with the same rotating texture. In units where G, c and M equal one, the model starts the disc at radius 6, approximates angular speed as r^(-3/2) and uses a radial temperature profile with a tapered inner edge. A frequency shift changes the color and brightness of the disc. Top is exactly face-on. Edge has a much brighter approaching side. Blending two short-lived texture patterns keeps differential rotation from stretching fine detail indefinitely.

These are visual approximations. The finite camera, two intersections, enhanced photon ring, palette and exposure controls limit physical accuracy. The renderer does not simulate spin, magnetic fields or full radiative transfer. See [NASA's disk visualization](https://science.nasa.gov/svs/black-hole-accretion-disk-visualization/) for the view-dependent effects and [Bruneton's real-time rendering research](https://ebruneton.github.io/black_hole_shader/) for background on precomputed optics.

## Space environment

A single deterministic set of star coordinates supplies the distant field and the moving stars inside the orbital region. The disc uses independent alpha coverage. Nebula and rocks have separate drawing passes. The native compositor reuploads cached environment data on desktop reattachment, reactivation or return from pause. WebView invalidates stale worker responses and repaints lost canvases after restoration, visibility changes, a long pause or return from Devour. Recovery keeps user-selected zero-star scenes dark. During visible animated playback a five-second health check samples the alpha of one previously lit pixel in the application's distant-star canvas. This handles silent loss of the backing store even when rendering never pauses. There is no desktop capture or full-frame pixel readback in this check.

Use the Nebula and Debris controls to set the background. Singularity Studio > Appearance offers density, size, drift and nebula intensity controls. Studio > Presets includes Violet Debris Belt and, starting in 1.2.1, Emerald Aurora for the active view. The existing star count drives the decorative density; zero stars removes the extra environment. Static and battery modes freeze motion; battery mode reduces the rock count. The original black-hole assets remain unchanged. Moving debris uses the original slow elliptical orbital drift. Occasional gradual eccentricity changes bring individual rocks near the selected application effect radius; entry commits to spiral capture with radial stretching. Replacements enter from outside the screen. Up to 32 rocks (13 on battery). Devour excludes the rock canvas from the desktop screenshot and transfers the rock simulation independently for whole-rock absorption, separate circular restoration and handback. Fullscreen and maximized coverage suppress independent rocks throughout Devour. Over ordinary windows, restored foreground rock pixels may remain stationary in a click-through layer until selection or a window focus/geometry change; the layer never requests activation. The selected application effect radius influences capture eligibility around the visual hole, but the rock horizon remains independent of the movable application-capture center. Static and zero-drift modes freeze motion. The cinematic rupture plays an original offline depth-integrated 48-frame plasma atlas; it is artistic, not a physically accurate black-hole explosion. Both restoration sounds retain their original timing.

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
| Exit | Tray > Exit Singularity |
| Uninstall | Windows Installed Apps or the registered uninstaller. You can also use Tray > Uninstall Singularity. |

Desktop icon capture requires manual icon arrangement. Recycle mode is opt-in and moves eligible files to the Recycle Bin. Window closing is never intercepted by the animation; protected, unsupported or canceled captures can be skipped. Individual tabs inside a remaining top-level window are not animated.

Devour uses one pre-animation screenshot for absorption and restoration. Background video can advance normally beneath the overlay and display its current frame once restored. Shared-mode background audio is temporarily muted by a recovery helper; exclusive-mode audio or unavailable endpoints may behave differently. Screenshots are processed in memory; no screenshot files are intentionally written. OS paging, caches and crash dumps are controlled by Windows. No live recording or upload is performed.

## Installation and removal in 1.2.0

Setup uses the Windows install mode dialog. Use `/CURRENTUSER` for the current account under LocalAppData\Programs or `/ALLUSERS` for 64-bit Program Files with elevation. Each account keeps its own preferences and logon choice. The updater reads the registry entry for its own installation directory. To change scope, uninstall, decline personal data deletion, then install in the other scope. There is no automatic migration between accounts.

Tray removal verifies the Inno application ID, install location and uninstaller filename. The uninstaller asks for consent before requesting shutdown. It waits up to three minutes for a cooperating process and runs a recovery and cleanup preflight before removing files. A timeout or recovery error stops removal. Both build scripts use `build/Write-PayloadChecks.ps1` to compile relative package paths into the setup code. The preflight requests delete access without deleting the files. A sharing violation stops replacement or removal before deleting data or the service. It does not traverse unrelated folders. New locks acquired after the check can still block removal. Reconnect missing displays if restoration needs them. Repair a missing uninstaller or recovery executable before retrying.

On an all-users installation, each other affected account must exit the application and use **Remove my Singularity data** from Start before global removal. This deletes that account's data after confirmation. Export presets first. Global removal stops if another account still has application data or an active session. Verify the account named in the deletion prompt, especially when using alternate credentials for elevation. Silent removal retains personal files and the optional shared service.

## Build from source

See the [Windows build instructions](../build/README.md) for prerequisites, installer packaging and verification.

## Data storage and network access

Settings and recovery files are stored in the current user's LocalAppData/Singularity/Settings. The WebView2 compatibility host uses local messaging and starts no localhost HTTP server. It blocks external resource requests, popups, downloads and permission grants. Uninstall restores owned Windows integrations where recovery succeeds.
