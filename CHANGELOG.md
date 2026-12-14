# Changelog

## [1.2.1](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.1) — 2026-12-14

- Real-time GPU rendering starts at 1080p or the requested tier if lower. Each display tests progressively higher resolutions up to the selected ceiling. The native renderer checks completed disc frames, GPU timings and memory headroom before attempting large targets. It steps down when frames stall or remain slow and uses video if 720p cannot keep up.
- Studio shows the resulting GPU quality and the square disc resolution. The dropdown keeps a single committed choice while the pointer moves. Canceling leaves the existing choice intact.
- Battery saver now applies only while unplugged and at 20% charge or below, or when Windows reports a low or critical battery while unplugged. The existing checkbox remains an opt-out.
- Added **Emerald Aurora** to Studio presets with a green disc, violet and green dust, and orbiting stars. The original color option and saved profiles remain available.
- A red dot on the tray icon and a version tooltip indicate a newer stable release. Startup checks no longer wait indefinitely for the wallpaper. Automatic checks now run hourly instead of every 12 hours. Failed checks retry after 30 minutes. Downloads still require a user action.

## [1.2.0](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.0) — 2026-12-14

See the [release notes](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.0) for installation and upgrade instructions.

### User-facing changes

- Disabled startup skips the service installation prompt. Silent updates preserve the existing Run preference unless an explicit startup override is supplied. If service setup is declined or fails, setup continues with the per-user logon fallback.
- Uninstall removes the current user’s registration. Interactive uninstall asks separately before removing the machine-wide launcher for all accounts, defaulting to keeping it. Silent uninstall retains the shared service.
- Desktop deactivation no longer waits for Wallpaper Engine control commands. Scans are serialized and settle from 750 ms to five seconds after the first 20 seconds. Exit allows up to three seconds for the queue to finish.
- The settings log displays the latest 64 KiB when opened. The full activity file remains available. Hiding a sidebar with capture disabled reduces idle polling. Disabling the wallpaper reduces the maintenance timer to four ticks per second.
- New update downloads use an application-owned cache. Failed downloads are cleaned immediately where possible. A later updater startup removes stale installer files after 24 hours. Cleanup skips links, unrelated directory names and unrelated files. Normal startup leaves system Temp alone. A confirmed data purge separately checks legacy download directories.
- Icon recovery records are flushed before replacing the journal. Settings saves now reuse serializer options and write UTF-8 bytes directly. Existing profile format, personal presets and previous recovery copies remain supported.

### Update, setup and removal

- Refresh GitHub release metadata immediately before every download and retry. Require both asset digests, validate the checksum file size and SHA-256, match the installer checksum, check the actual byte count and embedded version, and fetch the release again before accepting it. Discard incomplete or changed downloads. Recheck the installer under a read lock through launch. An unavailable digest blocks installation.
- Add a choice between a current-account installation under LocalAppData\Programs and an elevated 64-bit Program Files installation. Pass the registered scope to upgrades and keep user data and startup choices separate. A conflicting installation blocks setup. Change scope by uninstalling, keeping settings and installing again.
- Add **Uninstall Singularity** alongside the existing tray commands. Verify the registered installation path, uninstaller name and companion data file before launch. A declined tray prompt leaves the application open.
- Windows Installed Apps, the tray and the Start menu use the same uninstaller. Ask about data and shared service removal before shutdown. Verify the running executable, signal the app even when hidden and wait up to three minutes without killing it. End effects, recover icons and audio, and release wallpaper and Recycle Bin ownership. A failed shutdown, outstanding journal or failed recovery preflight stops file removal.
- Remove matching startup registrations and let Inno Setup remove its tracked files, shortcuts and registry entry. Optionally remove the shared launcher with administrator approval. Windows may finish removing the running launcher and its empty folder at reboot.
- Require separate confirmation for deleting account data. Check settings, personal presets, logs, graphics recovery files, application browser caches, generated icons, background previews and update folders. Legacy Temp cleanup recognizes empty application GUID folders and the pinned 1.1.0 installer. Stop on unexpected files, linked paths or locked files. Leave developer rollback backups and shared runtimes alone. Silent uninstall keeps data and the shared service.
- For all-users removal, stop if another account still has application data or a helper is active. The new **Remove my Singularity data** Start menu action lets other users confirm cleanup in their own sessions. This requires coordination across accounts. No unattended purge of other profiles is provided.

### Native rendering and resource management

- The native host reduces its timer from 8 ms to 125 ms when a paused or static frame is settled. New state restores fast updates. Display ownership checks continue while paused.
- The adaptive coordinator shares its parsed state with the native host. The WebView2 fallback receives the original JSON. Native fallback comparisons use scene records without events or transient gravity and frame-rate values. This avoids serializing a separate comparison string per update.
- Replaced palette and disc-style lookup arrays with constant switch expressions. Empty mouse queues share an empty result. Idle gravity work skips cursor and display calculations until an interaction or its final reset.
- Added explicit disposal for the sidebar logo, custom tray icon, context menu and form timers. Retained native startup marker filenames for compatibility.

### Source and build changes

- Split the former Program.cs into process startup, configuration, scene and wallpaper management, reusable controls and partial MainForm files for the sidebar, tray, Studio, timers, Devour, display lifecycle, gestures, icon capture, recovery and closing. The main settings construction still shares form state.
- Renamed the native coordinator to AdaptiveWallpaperHost. Expanded the project file to list linked native sources and shader payloads individually.
- Setup stores already encoded MP4 files directly. The remaining application payload keeps LZMA2 compression. Local test packages were approximately 1.5 MB larger after the packaging and runtime changes. Service binaries and the Microsoft bootstrapper still use the existing verification path.
- Windows CI now runs on pull requests, checks media and distribution metadata, recompiles shaders and rejects bytecode drift. Automated publication and same-tag asset replacement were removed.
- Retained npm and pending WinGet distribution only. The repository includes package metadata for 1.2.0. The published npm wrapper still targets 1.1.0. Reconciled both installer artwork hashes with the current files. The strict release gate now checks the frame archive, service and helper signatures, and final package pins.
- Added npm wrapper tests for metadata, redirects, payload integrity and cleanup, isolated cache, sidebar and render-budget regressions, a combined local test runner, native host benchmark, running-process sampler and Windows Sandbox lifecycle fixture.

### Rendering and environment follow-up

- Retain the desktop interface and control layout.
- Refresh native star, nebula and debris textures at desktop reattachment and resume. Repaint background canvases after context restoration, visibility changes, long frame gaps, pause or Devour. Discard stale worker results on recovery and size changes. The orbit layer keeps the same underlying star distribution. Disabling stars explicitly still works.
- Seed visible debris immediately after enabling an empty field. Some fragments still drift in from outside the display. Previously an all-offscreen field could stay empty on pause.
- Fix built-in profiles inheriting an empty sky from Event Horizon. Glacial Void gets cool dust and Crimson Nebula gets red dust. Violet Debris Belt blends violet into green. Add Emerald aurora to the existing color list for a green disc and a reversed purple-green background gradient. Existing saved profiles keep their settings.
- Update the real-time Edge and Top shaders in Direct3D and WebGL. Add a tapered inner disc, differential orbital motion, hot and cool material, angle-dependent brightness and a narrower photon ring. Top points directly down the axis. The two lensed images share the same moving material. Prerecorded footage is unchanged.
- Skip repeated orbital uploads at zero speed and skip the nebula sample when dust is disabled. Delay allocating the debris atlas until needed, pool its staging array and release redundant browser star buffers. Retain only the active WebGL orbit texture and drop CPU copies after upload. Bound the shader animation clock and avoid repeating direct GPU passes for stationary discs with identical settings.
- Exclude transient input, audio and motion-only changes from the native static wallpaper cache key. Wait for gravity to settle before saving and invalidate old startup images through a versioned cache key.
- Add hardware checks for view-dependent disc brightness and independent layers, a Chromium loss/recovery fixture, procedural Edge and Top benchmark modes and a standalone preview frame exporter. See [validation](docs/VALIDATION.md) for the measured results and limits.

### Final testing follow-up

- Fixed a remaining WebView2 background loss case. If a static canvas was cleared while animation continued and Windows sent no restore notification, the prior recovery hooks never ran. The renderer now remembers a visible star from the completed CPU or worker raster. At most once every five seconds during eligible playback it checks that pixel on a one-pixel scratch canvas. If the star is missing, the renderer repaints the background and refreshes the nebula and rock assets. This only reads the app's own generated stars. Battery-restricted, paused, static, hidden, environment-only and intentionally starless scenes skip the check.
- Added coverage for silent canvas loss and 16 repeated transitions across views, sizes, pause, zero stars and independent layer restoration. Added an optional public update download test that verifies and discards the real installer without executing it.
- Added process-specific 3D and video-decode sampling, private resident memory peaks and a battery-policy transition test. GPU sampling waits for a live device. A missing counter is never counted as a valid idle sample.
- Added a clean candidate path to the Windows Sandbox fixture. A blocked or unavailable prior installer no longer prevents a separate clean-install attempt.

### Installer and memory follow-up

- Fixed partial removal when another process locks a packaged file. A reproduced failure left the main DLL behind and removed the uninstall registration despite a success exit. Both signed and unsigned build scripts now generate a file list from the publish tree. Setup compiles that list into the installer. After graceful shutdown it checks access to existing package files before replacing them, changing the startup service or beginning removal. The check does not delete anything. A later lock can still race this check.
- Added a non-elevated, uniquely named per-user integration fixture. It exercises the production Pascal setup handlers with a test entry point, actual settings serialization, the native renderer offscreen, a private hidden window and test-only shutdown events. It never registers the production application or a real startup service.
- Video rendering uses the low-latency Media Foundation mode. It reuses a valid static preview while waiting for playback, closes the old media stream and releases decoder surfaces and the device manager on teardown. After a static frame settles, the native host asks DXGI to release unused driver buffers once. There is no change to the chosen resolution, UI or star count.
- Added a repeatable loaded video benchmark. It samples private resident and committed memory, managed heap size, cumulative allocations, generation 2 collections and process handle counts. Resume must produce a decoded frame. The highest observed private resident sample in the three final cycle runs was 176.65 MiB during concurrent compilation. Repeating the 340-sample run after compilation peaked at 94.86 MiB. These intermediate runs preceded the video and GPU changes below.

### Heavy-load video and GPU follow-up

- Reduced the distant sparkle batch to 512 vertices. Larger effects retain their own capacity. Reuse matching orbit buffers across short battery transitions, clear the mask when rebuilding it and discard oversized buffers or disabled stars.
- Render the soft glow into two 720-square targets, saving about 11.9 MiB of texture storage for that pass. Keep the original source resolution, disc, mask and blur radius. Reuse glow when only other layers move and refresh it when the video, poster, environment or settings change.
- Pause video decoding when the desktop renderer stops checking in for 225 ms. The render thread resumes playback when it returns. Parking, intentional pause, switching render modes and teardown disarm the guard.
- Added a full-scene stress workload with delayed frame delivery and a separate memory monitor. Added GPU checks for cached and recomputed glow in both views. See the validation notes for private, shared and committed memory measurements.

### Production installer follow-up

- Replaced Windows Forms timer polling for setup and removal with registered waits on the existing named events. Requests post to the UI thread for recovery. A delayed removal notification checks that the uninstaller still holds its removal mutex. The input loop can drain the same pending notification once. Setup and uninstall service synchronous Windows messages while waiting for a normal exit, allowing up to 720 quarter-second waits for slow recovery. The installer now identifies the correct signal in its log.
- Limit the Microsoft Basic Render Driver to a 66 ms timer while rendering to leave CPU time for Explorer and recovery. Hardware rendering keeps its existing cadence. Retry stale Recycle Bin restoration up to six times while the request remains active. Leave the journal and files in place on unresolved recovery.
- All-users setup installs a separate copy of the service removal tool inside the protected application directory, checks its hash before use and removes it with the application. The service executable no longer needs to delete itself in that scope. The service helper reports failures scheduling empty-directory cleanup on restart and never recursively removes the directory.
- Added regression coverage for UI-thread dispatch and disposal. Added an offline Windows VM test for the actual installer, all published file hashes, preference retention, account scope, startup service, live repair, cancellation, complete removal and reboot checks. The process check distinguishes the tray application from the Recycle Bin recovery helper.

### Scope and remaining work

No new artwork, audio substitutions, changed shortcut defaults, new power actions or changes to the visible controls. The soft glow pass uses lower-resolution intermediate textures. WinGet approval is pending. Wallpaper Engine’s pre-existing paused state is still unknown. Service removal remains a user decision, without automatic per-account reference counting.

The current local suite passed 113 managed assertions, 18 JavaScript tests and both native GPU playback runs. Browser recovery tests passed in the earlier local pass. The public 1.1.0 installer passed download and integrity verification without execution. The battery policy settled at zero sampled 3D and decode activity. Full-scene video reached 137.31 MiB of private resident RAM with injected stalls and 113.29 MiB with simultaneous compression in the renderer tests. These sampled values do not establish a memory cap. Whole-laptop discharge was recorded separately.

Windows Sandbox blocked the old installer and an earlier unsigned candidate before setup. The final development build passed the offline Windows Server 2025 VM lifecycle with startup, live repair, cancellation and confirmed removal. After the application and service were removed, the guest required a cold boot for the residue checks. A separate standard-user trial verified opt-in and service parentage. The isolated per-user fixture passed installation, hidden upgrade, downgrade rejection, simulated recovery failure, locked-file protection, uninstall and reinstall. Windows 10/11 client testing, alternate administrator credentials and canceled elevation, uninstall with multiple populated accounts, and recovery during an active audio or icon effect remain open.

See [validation](docs/VALIDATION.md) for measurements and outstanding hardware and release checks.

## [1.1.0](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.1.0)

Introduced native Direct3D playback, adaptive rendering, the startup service and in-app updates. [Full notes](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.1.0)

## [1.0.0](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.0.0)

First public release of Singularity Interactive Desktop. [Full notes](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.0.0)
