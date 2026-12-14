# Validation and performance

## Version 1.2.0

The release build uses application source from commit `591f932`. The local GPU suite passed both 360-frame playback runs with pause and resume. Peak private resident samples were 90.2 and 99.5 MiB in those runs. The JavaScript suite passed all 18 tests. See [GitHub Releases](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.0) for the public installer and checksum.

The detailed test history below includes earlier development builds that still carried version 1.1.0. The offline VM exercised the production setup logic before the version bump. Its hash identifies that test build only. Local test logs and generated installers are disposable and excluded from the repository.

## Reproducing the checks

Run from the repository root in PowerShell 7. See [technical prerequisites](TECHNICAL.md).

```powershell
./Release/Test-Local.ps1
./Release/Test-Local.ps1 -Gpu
dotnet run --project RegressionTests/NativeRegression -c Release -- --desktop-benchmark
./Release/Build-Local.ps1
```

The first command checks metadata, media hashes, JavaScript and managed regressions. The GPU suite recompiles 22 shader files and exercises native output. The last command rebuilds the generated publish directory and compiles an unsigned local installer.

## Local measurements

Intel UHD Graphics, Direct3D feature level 11.1, 1920 × 1080 output. Standalone tests used 1440 × 1440 sources and checked pause and resume over 360 frames per view.

| Renderer | Previous private resident mean | Development private resident mean |
| --- | ---: | ---: |
| Edge video | 137.6 MiB | 137.6 MiB |
| Top video | 141.8 MiB | 142.5 MiB |

These short runs establish a similar memory range. They do not establish a statistically significant improvement. Some runs overlapped package compilation. The separately measured tiled frames are correctness checks.

The desktop benchmark creates the production settings form in audit mode and a native video host offscreen. It verifies a live frame and the active, paused and resumed timer intervals. It excludes Explorer attachment, active user integrations, other monitors and fallback browser processes.

Two development runs using the same final source gave the following means over ten half-second samples per stage. They show run-to-run variability. The first overlapped installer work.

| Offscreen scenario | Private resident mean, first run | Private resident mean, repeat | Repeat CPU, one logical core |
| --- | ---: | ---: | ---: |
| Playing | 146.6 MiB | 112.3 MiB | 13.6% |
| Paused | 147.2 MiB | 121.0 MiB | 2.5% |
| Resumed | 149.0 MiB | 119.9 MiB | 14.6% |

For installed-app samples, start a stable session and run the command below. Provide the main process ID if more than one instance or helper is present.

```powershell
./Release/Measure-Desktop.ps1 -Seconds 300 -Interval 2 -Csv "$env:TEMP/Singularity-samples.csv"
```

Compare identical GPU, monitor, resolution, refresh rate, renderer and settings after warm-up. Record active desktop, fully covered desktop, repeated effects and three minutes after restoration. Sum private resident bytes across the process tree. Summed working sets may double-count shared pages. CPU is expressed as a percentage of one logical processor. Keep GPU usage and frame-time samples separate.

## Installer lifecycle

Use a trusted previous 1.0.0 setup executable and a matching local installer and publish folder. Omit the Previous argument for a clean candidate test without an upgrade. The following command creates an isolated Windows Sandbox configuration. It does not install on the host.

```powershell
$fixture = ./RegressionTests/Sandbox/New-TestSandbox.ps1 -Previous $previousInstaller
Start-Process -FilePath WindowsSandbox.exe -ArgumentList ('"' + $fixture + '"') -WindowStyle Hidden
```

Only the package directory is mapped read-only and a new results directory writable. The guest may need network access for WebView2. Review `results/status.txt` and setup logs beside the generated configuration. The fixture tests startup disabled, upgrade with a custom star count, file hashes, uninstall and reinstall. The extended fixture requests current-user mode explicitly, then checks a switch to all-users mode with settings retained, the machine registration and an uninstall after a hidden launch. It also checks for a remaining process and pending recovery journals. To test pristine installation of the new version, use a separate clean image.

### Development run on December 13, 2026

The unsigned candidate compiled with its embedded 1.1.0 development version. The generated SHA-256 matched the file. This local build is distinct from the published installer. The JavaScript suite passed 17 tests, the managed suite passed 66 assertions and the GPU verifier completed both video paths. All 22 rebuilt shader outputs matched the repository. The distribution check verified 47 media hashes.

Windows Sandbox started with an isolated test account. Device Guard blocked the locally compiled prior 1.0.0 setup. A separate direct attempt with the new candidate was also blocked by Application Control before setup. Neither installation completed. Upgrade, settings preservation through setup, uninstall and reinstall therefore remain unverified. The fixture captures launcher messages in `results/console.txt` even when setup cannot open its own log. Keep the policy enabled and repeat with a trusted build on a suitable test image.

The strict public-release gate rejected this development candidate as expected. Published package pins are unchanged, the candidate and helpers are unsigned, 14 audio ledger entries require review and historical acceptance evidence does not qualify this build.

### Development run on December 14, 2026

- The local test runner passed **101 managed assertions and 17 JavaScript tests**. All 47 media hashes matched. The 14 pending audio reviews remain open.
- Download fixtures used an injected HTTP handler. A changed checksum, truncated payload, modified installer, replaced release and mismatched product version each failed safely. A subsequent stable retry staged a versioned test assembly byte-for-byte and cleaned it up. The fixture never launches the staged file.
- Lifecycle fixtures exercised uninstaller command validation and tray cancellation before launch. Isolated profile tests covered settings, presets, current and legacy browser caches, desktop artwork, update folders, rollback backups, locked files, unrecognized entries and pending recovery records. These tests do not invoke the host's uninstaller or remove its data.
- The unsigned development installer retained version 1.1.0. Its 265,617,758-byte output matched the generated SHA-256 `7B7EBD90103792F3F2AA38BED4BBEC33320A04EC919FCF19E2E3191EDC91E437`. This hash is only for this local run.
- The offscreen desktop benchmark measured **108.7 / 115.8 / 112.3 MiB** mean private resident memory during playback, pause and resume. Poll intervals were 8 / 125 / 8 ms. CPU as a percentage of one logical core was 10.2 / 0.3 / 7.0. The installer build process overlapped the benchmark. These short samples exclude a live Explorer session and browser fallback.
- Chromium exercised perspective, palette, independent display settings, presets, simulated capture and effects, settings navigation, cancellation, activation, docking, hiding, restoring and resetting in the separate HTML design. Screenshots were reviewed at 1280 x 850 and 390 x 780. The preview made no HTTP requests and performed no Windows operations.
- The extended sandbox script's embedded PowerShell parsed successfully. The interactive Windows matrix below remains pending. The earlier application control block still applies to the test plan.

### Renderer follow-up on December 14, 2026

This intermediate build predates the silent canvas recovery fix. The 265,609,728-byte unsigned installer retains the internal 1.1.0 version. Its SHA-256 matched `E3CE955B3F4508DF8F7981F5151D2E614CC71F9AC7F2729593C6DDD31A5394BE`. Never substitute this hash for the public 1.1.0 package.

The full test run passed 106 managed assertions and 17 JavaScript tests. All 22 shader binaries were identical after recompiling. Direct3D readback verified independent stars, rocks and dust and unchanged distant stars after pause, hide, environment-only and zero-star transitions. At a fixed phase the brighter-to-dimmer half ratio of integrated disc luminance was 2.042 in Edge and 1.014 in Top. Both views had an opaque black core and transparent exterior. The 2160, 4320 and 8640 square tiled checks produced complete frames. Those are single-frame checks.

With Python Playwright and hardware-accelerated Chromium installed, run `python RegressionTests/browser_environment.py` from the repository root. Set `CHROMIUM_PATH` to a local Chromium executable if using an alternate installation. This fixture clears the distant, nebula and debris canvases while leaving orbital stars running, then sends a restoration event. On Intel UHD Graphics, all 25,240 distant-star pixels, 451,632 nebula pixels and 1,991 debris pixels returned. A pause/resume test also restored stars. Two hardware WebGL frames completed across a view and quality change. This reproduces the symptom by injecting a fault. The original user's desktop trigger is unconfirmed. Repeat after sleep, GPU reset, fullscreen switching, Explorer restart and Devour on the installed build.

For the offscreen benchmark, append `edge` or `top` to the desktop benchmark command above. The 1920 x 1080 detached host reported a live 1080 x 1080 procedural target with 10,000 stars, motion, dust and rocks. The default video test uses 260 stars with those extra effects off. CPU percentages use one logical core. Each entry gives the playing, paused and resumed means in order.

| Mode | Private resident memory (MiB) | CPU (%) |
| --- | --- | --- |
| Video | 96.8 / 109.1 / 105.6 | 4.9 / 0.0 / 17.4 |
| Procedural Edge | 105.3 / 106.3 / 106.3 | 6.4 / 0.6 / 3.1 |
| Procedural Top | 104.6 / 105.8 / 105.9 | 11.3 / 0.3 / 8.8 |

The separate 360-frame video tests averaged 131.1 MiB for Edge and 141.5 MiB for Top. These are short, different workloads. Neither measures total graphics memory, the complete installed process tree, long-term stability or power use. No percentage improvement is claimed.

## Final local testing on December 14, 2026

### Desktop and power

Run `./Release/Measure-Renderer.ps1` with Windows performance counters available. Each stage uses 28 private resident samples at roughly half-second intervals. The GPU columns report the mean of the busiest matching Windows engine for this process, sampled about once per second after initialization. They measure activity, not VRAM allocation or watts. Each mode ran in a separate detached production host. Other programs remained open. Some runs overlapped compression, tests or browser work.

| Mode | Stage | Mean private MiB | Peak sample MiB | CPU % of one core | GPU 3D % | GPU decode % |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Edge | Playing | 109.0 | 115.1 | 8.1 | 16.21 | 0 |
| Edge | Paused | 115.2 | 115.3 | 0.2 | 0 | 0 |
| Edge | Battery policy | 108.8 | 116.3 | 0.9 | 0 | 0 |
| Edge | Resumed | 121.8 | 121.9 | 8.0 | 16.32 | 0 |
| Top | Playing | 118.5 | 118.5 | 15.7 | 28.35 | 0 |
| Top | Paused | 118.5 | 118.5 | 0.2 | 0 | 0 |
| Top | Battery policy | 112.0 | 119.6 | 1.3 | 0 | 0 |
| Top | Resumed | 125.0 | 125.1 | 13.9 | 24.64 | 0 |
| Video | Playing | 108.5 | 113.1 | 18.9 | 7.52 | 13.91 |
| Video | Paused | 107.4 | 109.2 | 2.3 | 0 | 0 |
| Video | Battery policy | 75.7 | 101.2 | 1.0 | 0 | 0 |
| Video | Resumed | 155.5 | 160.3 | 20.6 | 6.61 | 17.95 |

Both procedural modes used a 1080-square live target and 10,000 stars, dust and debris. Video used 260 stars. The benchmark applied the real policy with a simulated change to battery power, verified the static image and a 125 ms idle timer, then restored AC playback. The separate 360-frame Edge and Top video stress tests completed while other heavy tasks were active, with means of 183.0 and 151.5 MiB and peaks of 195.0 and 176.8 MiB. Those peaks and the resumed video sample exceed the memory target. This warrants a longer controlled trial before making claims about a maximum or a leak.

After installer compression ended, repeating the same video stages during Sandbox startup gave 103.5, 101.9, 72.7 and 106.9 MiB, with a maximum sampled value of 110.7 MiB. The higher post-resume usage did not recur. The workloads differed, so the cause of that variation remains open.

**Physical battery test.** The laptop was unplugged for 64 discharge readings over 244 seconds. Reported capacity fell from 6,658 to 4,621 mWh. The mean reported discharge rate was 28.08 W across the whole laptop (25.65 to 30.36 W). Installer compression, Sandbox and other tests overlapped. There was no controlled app-off baseline. These readings cannot isolate the application's power draw.

The two installed 1.1.0 processes recorded zero 3D and video decode activity across 18 samples on battery. Four separate samples spanning the AC transition gave 167.2 MiB mean combined private resident memory, peaking at 191.45 MiB and ending at 105.7 MiB. These are observations of the installed version. The development renderer's battery transition above was simulated.

### Recovery and updater

The earlier local suite passed 106 managed assertions and 18 JavaScript tests. All 47 media hashes matched. The native star comparisons matched all three JavaScript reference images exactly. The native suite also checked independent stars, nebula and rocks, both disc views, the 2160, 4320 and 8640 tiled outputs, paused playback, icon trajectories, cinematic effects and recovery. Recompiling all 22 shader outputs produced identical hashes.

The Chromium fixture restored 16 consecutive injected canvas resets while varying the view, resolution, settings, pause and layer states. A separate fault cleared distant stars, nebula and rocks while the moving layer stayed alive, without sending a restore event. That test timed out after 12 seconds before the fix and passed after it. In the recovery run the distant, nebula and debris pixel counts returned to 25,240, 451,632 and 1,991 respectively while orbital stars kept animating. The exact original desktop trigger is unknown.

Run `dotnet run --project RegressionTests/NativeRegression -c Release -- --verify-public-download` for the optional live staging test. A simulated 1.0.0 client staged the real GitHub v1.1.0 installer (263,995,236 bytes) with fresh metadata, checksum, SHA-256 and embedded version verification, then removed the staged copy without launching it. The test is independent of the mock failure and retry tests. Neither test establishes that Windows Setup completed.

### Local package

The earlier unsigned 1.1.0 development build before the lock checks was 265,609,908 bytes. Its SHA-256 matched the local checksum file, `03430809B9869C29E8CE0B4266B0E7EA5F43146EA278D74C23D56E3974B9DC05`. All 22 compiled shaders and the four changed web renderer files in the publish folder matched their source artifacts. The public installer and package pins remain unchanged.

The earlier upgrade fixture stopped when Device Guard blocked the 1.0.0 installer. A separate clean Windows Sandbox received the earlier candidate with the hash above. Device Guard blocked it before setup began. Code Integrity events 3033 and 3077 recorded a signing policy rejection. Neither test changed the host installation. The two sandbox instances were stopped.  Repeat with a build accepted by a trusted Windows test environment. Recheck the package hash after signing.

## Isolated installer and memory follow-up, December 14

### Rebuilt application

The earlier unsigned local installer was 265,620,471 bytes with development version 1.1.0 and SHA-256 `5868CE62FFCD77CA5279DAC297172140B55F9A9F6B7B8EA2AFEE83FF10F44D77`. PowerShell and Python independently matched the generated checksum. All 367 published file paths were covered by the generated setup checks. All 22 compiled shaders matched the publish folder. The application and service helpers built successfully. This package was not installed over the existing application or executed under the guest policy that rejected the previous builds.

That earlier automated suite passed 106 managed assertions and 18 JavaScript tests, all native image comparisons and both 360-frame playback checks. The separate Edge video stress case averaged 147.7 MiB private resident and peaked at 152.7 MiB. Top averaged 157.9 MiB and peaked at 167.4 MiB. The developer machine was also compiling the installer. Subsequent runs replaced the local build and test logs.

### Per-user integration

Run `./RegressionTests/Test-InstallerLifecycle.ps1` from a non-elevated 64-bit PowerShell 7 session on a Windows development machine with Inno Setup, WebView2 and the .NET SDK. This is an opt-in integration test. It creates a temporary per-user installation, shortcut, uninstall key and test settings under a random SingularityQA identifier. It uses the actual Inno Pascal handlers with isolated names, no [Run] entry or service payload, a test-only application entry point, real configuration serialization and an offscreen native video renderer. No changes to Device Guard or certificate trust are needed. Its test versions do not contain the historical public application code.

The test originally reproduced a partial uninstall. With the main DLL held open, Inno logged sharing error 32, removed the registration and returned exit 0 with the DLL still on disk. The fixture's verified leftover was removed after releasing the lock. Setup now checks access to existing package files after cooperative shutdown and before making destructive changes.

| Scenario | Result observed in the final fixture run |
| --- | --- |
| Per-user installation | The unique uninstall registration and Start menu shortcut appeared. Startup preference was off. |
| Locked shader during upgrade | Exit 7. The previous executable hash and version were retained. The previous hidden renderer started again. |
| Retry with the shader unlocked | Upgraded from fixture 1.0.0 to 1.1.0. Verified the new app host hash, registration, 4,321 stars and a resumed hidden video frame. |
| Downgrade | Rejected. The newer app host hash remained unchanged. |
| Simulated recovery failure | Nonzero exit. The uninstaller, executable and registration remained available. |
| Locked DLL during removal | Nonzero exit before account cleanup. The retry succeeded once the lock was released. |
| Inactive uninstall, reinstall and hidden uninstall | Settings survived reinstall. A hidden process with active native playback acknowledged removal. The test install directory, shortcut group and uninstall key were gone. Windows reported no reboot required. |

This test cannot verify real Explorer, audio or Recycle Bin restoration, service changes, admin elevation, multi-user installs, interactive prompts or the signed production package. The separate Windows Sandbox fixture remains necessary on a compatible test image.

### Repeated video memory measurements

Run these commands separately with AC connected. The load test starts at most four synthetic CPU workers on half the available logical processors. Worker CPU time is included in the process total. Do not interpret those CPU percentages as renderer usage.

```powershell
dotnet run --project RegressionTests/NativeRegression -c Release -- --desktop-benchmark video --memory-cycles > "$env:TEMP/loaded-video.log"
dotnet run --project RegressionTests/NativeRegression -c Release -- --desktop-benchmark video --memory-cycles --no-load > "$env:TEMP/normal-video.log"
./RegressionTests/Measure-MemoryCycles.ps1 -Log "$env:TEMP/loaded-video.log","$env:TEMP/normal-video.log"
```

The fixture alternates eight static battery and video resume stages, taking 20 samples per stage plus 20 playing samples. Cycles 2 through 6 use the synthetic load when enabled. It reuses the same worker threads so that repeatedly allocating new test threads does not distort handle counts. Each resumed stage requires a decoded video frame. Logged private commit, resident memory and managed heap are different metrics.

The initial baseline peaked at 145.59 MiB private resident. Low latency alone reached 147.55 MiB. Closing the stream and releasing the media device references alone with low latency reached 166.71 MiB. An experimental local URI input reached 151.73 MiB and was discarded. The final version retains byte-stream loading, avoids redundant poster uploads and trims idle Direct3D buffers once after a static frame settles.

In the loaded run with the final changes, 340 samples across eight cycles included 98.15 MiB average during initial playback and 120.91 MiB average after resume. Peak private resident reached 160.95 MiB, peak private commit 180.16 MiB and the managed heap stayed at or below 6.46 MiB. All eight static stages ended between 55.58 and 67.09 MiB. Process handles at the end of each resume ranged from 845 to 875. The last resume ended at 153.36 MiB. Other installer and compiler work overlapped parts of this run.

A second 340-sample run without the synthetic workers still overlapped installer compilation. It took 271 seconds and reached 176.65 MiB private resident, with a managed heap peak of 6.46 MiB. Resumed video averaged 148.54 MiB. The eight static stages ended between 56.27 and 66.14 MiB. Resumed video ended each stage at 164.18, 162.96, 158.79, 144.30, 144.11, 172.90, 168.82 and 147.06 MiB. This does not show steady growth.

After installer compression completed, a separate four-stage video benchmark produced the following results. This was a detached 1920 x 1080 host with a 1440-square source and 260 stars. Each stage used 28 samples. The static battery policy was simulated.

| Stage | Mean private MiB | Peak sample MiB | CPU % of one core |
| --- | ---: | ---: | ---: |
| Playing | 98.9 | 101.9 | 17.2 |
| Paused | 101.4 | 102.0 | 0.4 |
| Static battery policy | 58.8 | 65.9 | 0.5 |
| Resumed | 75.5 | 76.2 | 7.2 |

A final eight-cycle run after compression, without synthetic workers, completed in 100 seconds. The 340 samples peaked at 94.86 MiB. Initial playback averaged 88.53 MiB, static stages averaged 65.86 MiB, and resumed playback averaged 83.70 MiB. The last resume ended at 82.11 MiB. Resumed handle counts stayed between 834 and 846. The following table compares all three runs on the updated development renderer.

| Workload during the test | Mean resumed MiB | Peak across all stages MiB | Final resumed MiB |
| --- | ---: | ---: | ---: |
| Additional CPU workers and concurrent development work | 120.91 | 160.95 | 153.36 |
| Installer compression without additional CPU workers | 148.54 | 176.65 | 147.06 |
| After compilation without additional CPU workers | 83.70 | 94.86 | 82.11 |

The small managed heap and the return to lower static usage point to transient native or graphics allocations. These data do not distinguish a specific driver allocation from media buffering. Run-to-run background load and the change to worker reuse prevent an exact comparison. No hard memory ceiling or lifetime leak-free claim follows from these short runs.

### Full-scene load tests on December 14, 2026

The detached desktop benchmark uses the real Windows Forms application in audit mode with the production Direct3D renderer. It does not attach to Explorer. The video workload uses a 1920 by 1080 output, 1440-square Edge source, 10,000 stars, orbit motion, dust, debris, glow 160 and a 60 fps budget. Each run includes eight simulated battery and AC cycles, with four busy workers in cycles 2 through 6. Battery policy is simulated here. These results do not measure laptop discharge.

The initial 340-sample full-scene peak was 196.70 MiB of private resident memory. Smaller effect buffers, bounded orbit buffer reuse and half-resolution glow lowered a repeat to 117.10 MiB. Concurrent compression and deliberate frame stalls still produced 175.27 and 184.63 MiB respectively. The final code also reuses unchanged glow and pauses the decoder after 225 ms without a render heartbeat. The guard protects against stalls while the timer thread can run. It cannot enforce a process memory limit.

The additional 50 ms sampler runs independently of the UI from live playback through the end of the last cycle, including transitions. Values below are sampled process peaks in MiB. Commit includes nonresident allocations and total working set includes shared pages. The target here is private resident memory. Machine load, drivers, other renderer modes and startup can yield different results.

| Final workload | Samples | Private resident | Commit | Total working set |
| --- | ---: | ---: | ---: | ---: |
| Delayed frames and three 2.5 second interruptions | 1,701 | 137.31 | 161.04 | 225.34 |
| Concurrent Inno Setup LZMA2/max compression of the non-video payload | 1,593 | 113.29 | 140.70 | 199.69 |

The final code peaked at 143.98 MB decimal private RAM in the stall test and 118.79 MB in the compression test. An earlier repeat on the same renderer measured 130.89 and 114.91 MiB, respectively. Playback advanced after all three forced stalls. The compression job finished before the end of the second test.  To repeat the first test, run the following in PowerShell. Omit `--slow-consumer` for normal scheduling.

```powershell
dotnet run --project RegressionTests/NativeRegression -c Release -- --desktop-benchmark video --memory-cycles --full-scene --slow-consumer
```

The Edge and Top base and aurora captures were pixel-identical before and after glow downsampling. At maximum glow, 99% of RGB channel differences were at most one level out of 255. Maximum absolute differences were five levels for Edge and three for Top. The GPU checks cover repeated presentation, glow recomputation, returning to baseline and restoring distant stars after pause, hide and zero stars. Both 360-frame native tests passed pause and resume.

### Production installer in a disposable VM on December 14, 2026

The tested unsigned development package from `Release/Build-Local.ps1` was 265,612,927 bytes, version 1.1.0, SHA-256 `F62D05A4FAC130B9A1D73FEF4F6643A6EAD3074D9AD77F7783C28C4ED26F749C`. This is a local build of the production installer. The version label is unchanged. The source installer was the public 1.0.0 release, SHA-256 `C42DED81268C4EFAFABA035CB261BF90C1D54E1DF46B2F3606236C7A793BE780`. The guest independently rehashed both executables and checked every installed payload file against the published build tree.

The [guest test](../RegressionTests/VM/README.md) used Windows Server 2025 Evaluation Desktop Experience, build 26100, offline in QEMU with no shared folders. The machine installer ran as a guest administrator. No candidate was installed on the development machine. The guest used Microsoft's Basic Render Driver. It could not contact GitHub, as expected for this test. No live network upgrade or signing-reputation claim follows from these results.

| Exercise | Observed result |
| --- | --- |
| Public 1.0.0 to local 1.1.0, current user | Passed with 367 matching hashes, HKCU registration, custom 4,321-star value retained and startup off |
| Silent uninstall keeping preferences | Passed with no running copy, installation, shortcuts, Run entry or startup task remaining |
| All-users installation after per-user removal | Passed with HKLM and Program Files registration, retained setting, startup enabled, 367 matching files and the additional protected removal helper hash |
| Service and boot | Verified SCM auto-start, running state, image path, hash, helper status, correct account Run path, and automatic app startup after reboot |
| Same-version machine repair while running | Verified a new hidden app process, retained settings, all hashes and service status |
| Registered uninstaller with live wallpaper | Canceling data deletion kept the original process, preferences and service. Confirming account deletion and service removal on the next attempt returned success. The service directory was gone before restart. |
| Cold boot following uninstall | Both application roots, registrations, account data, service, service folder, service key, Run entry, task and temporary update installers were absent. The shared WebView2 version was unchanged. |

A separate overlay tested a standard local account. Before opt-in there were no settings or automatic startup entry for that account. After that user opted in and the guest restarted, the surviving startup process belonged to the standard user and its parent was the running service (PID 2588). A fallback launch logged an existing instance and exited. A previous test also observed direct parentage, then failed querying a classic event provider. The test now asserts direct parentage without relying on an event provider manifest. See `account-verified.log` and `account-startup.log` in the same local evidence directory. The account trial used its own disposable disk, so it did not verify removal across multiple populated accounts.

Windows stalled during the last removal-test restart. After the app and service were confirmed absent, the VM was cold-booted to complete the checks. The app was never force-terminated for uninstall. The earlier failing builds exposed a slow shutdown, an unresolved Recycle Bin visibility journal and an empty service directory. The tests also distinguished the independent recovery helper from a duplicate app instance. The current code retries only stale visibility recovery, with a bounded wait. It preserves unresolved records and blocks unsafe removal. The current local suite passed 113 managed assertions, 18 JavaScript tests and the native GPU regression checks.

## Remaining acceptance matrix

| Area | Required evidence |
| --- | --- |
| Installation | Pristine Windows 10 and 11 x64, install with startup on and off, opt out of elevation, repair, downgrade rejection and interrupted upgrade |
| Multiple accounts | Standard and administrator users, independent startup choices, uninstall one account, verify remaining account at next login |
| Update | Download and retry a real newer release from both scopes. Confirm scope, version, checksum, hidden state and preferences. Change an asset during transfer and verify failure before launch. |
| Removal | Use the tray, Installed Apps and the official uninstaller separately with effects active, inactive and hidden. Cancel at each prompt. Test a stalled process, recovery failure, administrator refusal and successful removal. Verify desktop, audio and icon state before removal. |
| Residue | In each scope test keep and delete choices, per-account explicit consent, a locked file and an unrelated file. Inspect settings, caches, logs, Temp installers, startup tasks, Run, uninstall keys, shared service, shortcuts and empty directories after reboot. Confirm unrelated data and shared runtimes survive. |
| Scope changes | Migrate each way with preferences retained. Try elevation with a different administrator account and a second logged-on user. Check path, startup ownership, isolation and prevention of conflicting installations. |
| Recovery | Restart Explorer during simulated icon motion, interrupt Devour and restore audio, cancel effects, sleep and resume |
| Displays | Mixed DPI, unplug a secondary display during playback, move primary, test fallback and restore |
| Rendering | Integrated and discrete adapters, forced WebView2, battery, fullscreen, repeated effects and long idle process-tree samples |
| Release | Review composite audio, compiler terms, trusted signing and timestamps, package URLs and hashes tied to the final candidate |

A passing local test does not qualify a different binary. Record acceptance against the exact final installer SHA-256.
