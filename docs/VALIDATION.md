# Singularity validation

## Version 1.2.2

The **unsigned** Windows x64 installer comes from [b36f2fd](https://github.com/mtsk-studio/singularity-desktop/commit/b36f2fddeb6fb3b42a6577ec17879fad150b4c93). Only package metadata and documentation changed between the installer build and release tag. The file is 265,618,210 bytes with SHA-256 `EA082D4998E78230CDE9EF1D90D3729A8C09F15DDF0DFC26FE5F7C2261737C59`.

- The [Windows build](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52158475163) passed all 34 tests and verified 47 media hashes.
- [Server 2022](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52158753495) and [Server 2025](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52158748701) verified the same installer hash across six jobs. Clean installation, upgrades from running 1.2.0 and 1.2.1, removal, desktop restoration and reinstallation passed. All four downgrade attempts were refused with exit code 7. Clean and 1.2.1 jobs also tested Explorer drags in both views and Windows audio with a virtual output.
- On Windows 11 the separate 1.2.2 renderer harness passed both views at three video speeds, pause, resume and static rendering on Intel UHD Graphics, NVIDIA Quadro P520 and the software renderer. Both GPUs passed procedural rendering. The manual desktop drag tests below used the earlier build.

**One-time release exception.** The maintainer authorized 1.2.2 despite a failed public release check. The distribution metadata matched the installer, but `Verify-PublicRelease.ps1` returned exit code 2. Trusted timestamped signatures, a publisher pin, the verified signed uninstaller and a complete acceptance record are missing. Exact-installer coverage remains incomplete for crash recovery, mixed-DPI multi-monitor use, the full renderer matrix and compiler licensing. The verifier and requirements for future releases remain unchanged.

## Windows 11 and hosted checks on 2026-12-27 and 2026-12-28

These results apply to [628a639](https://github.com/mtsk-studio/singularity-desktop/commit/628a6390a05478cbf678d49fe7b6491db8d31e3c), an **unreleased** build that still reported 1.2.1. Its unsigned installer had SHA-256 `BDCC554A16B68C2406A8B6EC4801BA3B5E333DE93D0332351D3F4DAF8EA206D7`. A version change or signing produces a different installer that needs separate acceptance.

On Windows 11 x64 build 26300 with Intel UHD Graphics, one 1920 × 1080 display and free icon placement, the installed application rendered behind Explorer. Three comparisons of the unobstructed central area used 3,013 visible sample points with an 850 ms wait between measurements. The measurements confirm motion and do not measure frame rate.

| View | Changed samples | Manual mouse drag in Eject mode |
| --- | --- | --- |
| Top | 2,698 / 2,697 / 2,721 | Absorbed, hidden and ejected after 8 seconds |
| Edge | 529 / 558 / 530 | Absorbed, hidden and ejected after 7 seconds |

Each temporary file returned visibly with its contents intact. The log distinguished the drag from automatic clearance. Both recovery journals cleared. The original wallpaper and five icon positions matched after shutdown. All 3,976 restored profile files matched the backup by SHA-256.

- Replacing the running public 1.2.1 build retained Top View, Eject mode and icon volume. Removal with settings retained and reinstallation passed. The original startup rollback file was preserved.
- Separate capture checks measured nonzero process audio in both views. Hardware checks on Intel UHD Graphics and NVIDIA Quadro P520 passed video, pause, resume, static and procedural rendering. Software rendering passed video and static checks.
- The [Windows build](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52150773116) passed 34 tests and verified 47 media hashes. All six [Server 2022](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52151168223) and [Server 2025](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52151163328) jobs passed on that installer. Each OS covered a clean install, upgrade from 1.2.0 and replacement of 1.2.1. Clean jobs exercised wallpaper startup without preparing Explorer's background layer.

Earlier motion failures below refer to the builds named in each section. See [public release requirements](../build/README.md#signed-builds) for the remaining checks, including mixed-DPI displays and trusted signing.

## Unreleased Windows 11 checks on 2026-12-27

The candidate was built from `ecc1a82` on Windows 11 Pro x64 build 26300 with .NET SDK 10.0.405. Subsequent documentation changes do not change the application binary.

| Check | Observed result |
| --- | --- |
| Release tests | 30 passed, none skipped. The new cases exercise playback notification isolation, repeated timestamps, pause and looping. |
| NativeRegression | Intel UHD Graphics and NVIDIA Quadro P520 each passed Edge and Top at 100%, 50% and 25% video speed, static rendering and procedural rendering. Microsoft Basic Render Driver passed the video and static checks. All three passed pause and resume. |
| Audio | Five icon effects each completed at least 20 buffers on the native Windows output at 8% app volume. Mute produced no additional completed buffers. These counters do not measure speaker loudness or subjective quality. |
| Native renderer suite | Shader compilation, reference assets, 156 icon trajectories, cinematic and effects checks, and tiled rendering through 8640 square passed. Both 1440-square video inputs completed 360 frames with pause and resume on Intel UHD. No shutdown command was issued. |
| Desktop integration | A temporary Windows host loaded the published application DLL with an isolated profile and preview settings. The real settings form attached to Explorer. Edge, Top and Edge again decoded 81, 82 and 82 additional frames in 1.35-second intervals, with changing frame contents. Deactivation, reactivation and close passed. |
| Explorer recovery | With free placement already enabled, a harness invoked the capture routine on a temporary file. Both views parked and ejected it. Closing during a third capture restored it and cleared the journal. A separate process exited after parking another temporary file. Startup in a second process recovered its exact position. This simulated an interruption at the journal boundary. |
| WebView2 | The same published DLL with the compatibility path selected played Edge, Top and Edge again, advanced the active video's frame count, deactivated, reactivated and closed. |

The live checks used temporary data, did not exercise a physical mouse drag, did not enable recycling and did not replace the installed copy. The original settings, pending wallpaper recovery record and installed executable hashes matched after testing. Existing desktop icon positions matched after the capture test. The tests sampled the renderer output, not the user's screen.

The unsigned local installer is 265,628,865 bytes, SHA-256 `7202C6F2F55110FB5DBEDC77A22E8285EC08D6CE8BDDF213A4D8E1B3C6318747`. Windows 11 Sandbox build 26100 blocked it before installation under Application Control. Earlier hosted lifecycle tests below apply only to the indicated revisions. The revised hosted workflow has not run against this candidate. The intermittent Server Edge sampling failure has not been proven resolved.

The public release check returned exit code 2. The existing npm and WinGet pins match the published installer. The new installer differs and lacks trusted timestamped publisher signatures, a verified signed uninstaller, a publisher pin and acceptance evidence for this exact package. Clean installation, upgrade, removal, crash recovery, mixed-DPI displays, renderer acceptance and compiler licensing must be documented for the final package before release.

## 1.2.1 checks on 2026-12-27

Windows x64 build 26300, .NET SDK 10.0.405. The public installer and the local candidate are separate binaries.

### Published release

- Built the application in a clean checkout of tag [v1.2.1](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.1) at `12f6166` with `dotnet build SingularityDesktop/SingularityDesktop.csproj -c Release -r win-x64 --nologo -warnaserror`. The build reported zero warnings and zero errors.
- Downloaded the installer and checksum file from that release. Both SHA-256 values matched GitHub asset metadata. The 265,606,388-byte installer matched the checksum file, with SHA-256 `87712A0CA54B979EE8E7BE4B46E5716D383B7ED1F53302A6393270FB843FF01D`.
- Ran `build/Test-Distribution.ps1 -Installer` against that download using the revised checkout. The embedded product version, size and SHA-256 matched the 1.2.1 package pins. Windows Authenticode reported `NotSigned`. This initial check did not launch setup.

### Revised source

- At `da2db8c`, all 21 Windows x64 Release tests passed (zero skipped). They cover update metadata, checksum and redirect policy, settings migration and recovery, uninstall file safety and parked-icon journals. HTTP responses are simulated and file fixtures use temporary directories.
- All 47 media hashes matched. For the six speed variants of each restoration mix, decoded PCM matched its own master over 0–8.2 seconds for Sound 1 and 3–5 seconds for Sound 2. The 14 files were pending review at that commit.
- Recompiled 22 shaders without a tracked bytecode change. Ran `NativeGpuVideo/Verify-NativeRenderer.ps1 -SkipVideo`. The reference comparisons, 156 icon trajectories, hardware rendering checks, offscreen cinematic checks and 2160, 4320 and 8640 square tiled frames passed. The tiled output was downsampled to 720 square. Video playback benchmarks were skipped.
- `build/Build-Local.ps1` published a self-contained win-x64 build and built both startup binaries. The startup token policy self-test passed. Inno Setup 6.7.3 produced an unsigned 1.2.1 installer (265,644,903 bytes). Checked the packaged license and matched SHA-256 `86E057A19D7F6F4B45CB1A7E3DB8D7EA985BE69DA12C3EC8FFAE0F1B1E4157A4` against the locally generated checksum.
- Parsed the PowerShell scripts and linted the build workflow with actionlint. The verification helper accepted a timestamped Microsoft .NET binary copied to a temporary uninstaller filename and rejected a different expected publisher. A compiler probe confirmed that a failing uninstaller signing callback blocks compilation. These local checks did not perform publisher signing.
- `Verify-PublicRelease.ps1` with the public installer, local payload and no publisher pin or acceptance record returned exit code 2. The initial run flagged audio approval, publisher signatures, the verified uninstaller and acceptance evidence. After maintainer authorization and a check of the credited license listings, the 14 composite audio entries were approved for use in Singularity. No audio bytes changed.

The local checks did not establish compiler license acceptance or public release readiness.

### Follow-up integrity and refactoring checks

- After composite approval, the distribution check verified 47 hashes with zero entries pending. The public release gate still returned exit code 2 for missing signatures, publisher pin and acceptance evidence.
- Compared Git objects against tag `v1.2.1` for all 55 media files and 22 compiled shaders, including documentation artwork. Decoded 28 WAVs, six MP4s and two WebMs with FFmpeg error checking. Loaded all raster image frames and icon sizes, parsed the SVG and decompressed all 144 window-close frames with exact size and end checks.
- After splitting the form and renderer files, the 21 tests and native renderer checks with `-SkipVideo` passed again. The extracted browser scripts reconstructed the original inline logic exactly apart from trailing whitespace.
- A separate local Windows check used an isolated temporary data directory. The offscreen settings form contained 126 controls. All seven groups opened and collapsed, and changing the Edge rotation slider updated the setting and label. A temporary WebView2 host with the production resource restrictions loaded Edge and Top with the extracted functions available and no reported page errors. This did not exercise a live wallpaper or installer.

### Installed application on disposable Windows machines

The [Windows build at `677b0bf`](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52099951808) produced an unsigned 1.2.1 installer with SHA-256 `98B663105A8532EAEFC104EF6B609B70E15B48FE1F4820BD61FBBB17C32C1C9F`. The manual [installed Windows workflow](../.github/workflows/installed-windows.yml) checks the installer checksum and the full source revision in the installed DLL. It uses disposable GitHub-hosted VMs. Keep the hosted-runner guard in place.

The [Windows Server 2025 run](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52103144148) passed all three per-user installation and removal steps. Its separate visible-motion checks failed.

| Scenario | Observed result |
| --- | --- |
| Clean profile | Setup succeeded. Cancelling removal kept the same responsive process. Confirmed removal cleared settings and logs, preserved the test backup and restored a custom wallpaper. |
| Running public 1.2.0 | Setup closed and restarted the app, preserving Top View. A downgrade attempt returned exit 7 and kept the running 1.2.1 app. |
| Running public 1.2.1 | Same-version replacement changed the installed revision from `da32f4c` to `677b0bf` and restored the running app with Top View selected. |

The tests exercised all seven settings sections, view changes, wallpaper deactivation and reactivation, silent removal and reinstallation. They verified 44 installed media hashes and both extracted JavaScript files. After removal, the registered application, program folder and shortcut group were gone. The original image was active according to Windows IDesktopWallpaper. An earlier check found a difference in the raw wallpaper registry path.

On Server 2025 the public builds and revised build all submitted DXGI Present events, but desktop sampling detected no motion within Edge or Top View. The runner used the Microsoft Basic Render Driver. The measurements do not distinguish a capture limitation from a display problem shared by all three builds.

On [Windows Server 2022](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52106456182), all three installation and removal steps passed again. The clean install showed motion in both views. On both upgrade machines, Top View showed motion and Edge View had zero changed samples before and after setup. These results do not establish a regression from the refactor or full graphics parity.

A separate offline Windows 11 Sandbox blocked all three unsigned installers under Application Control before setup began. Windows protections were left in place. Client Windows playback on a physical GPU, sign-in startup, all-users installation, crash recovery, mixed DPI, full renderer coverage and publisher signing remain unverified for this candidate.

### Windows 11 GPU and Explorer follow-up

In a disposable Windows 11 Enterprise 26100 sandbox, Edge loaded the browser renderer from `677b0bf` with a test WebView message interface. All 44 checked files matched the source archive. Hardware WebGL used Intel UHD via ANGLE D3D11. Edge View and Top View both changed pixels, paused and resumed. The MP4 frame counters advanced by 72 and 69 respectively over about 1.15 seconds per view. At 1080 square, the procedural renderer completed 51 and 49 additional frames over about 1.8 seconds per view. Synthetic icon events reached the landing callback and cleared the effect canvas.

All 28 WAV files decoded to nonzero samples. Five icon effects produced a Web Audio signal and muting produced silence. In a second Windows 11 sandbox, WinMM opened and closed a 44.1 kHz stereo PCM device. These checks do not establish installed-app playback, audible output or native WebView2 integration. Application Control blocked launch of the unsigned app and installer. Neither sandbox ran the installed application.

The [Server 2022 diagnostic run](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52110684924) found the same icon hiding failure in public 1.2.1 and the refactored app. The diagnostic build requested (−5000, −5000) and observed (15, 2). In the [grid comparison](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52111155114/job/161134248877) the same file was hidden and ejected after grid alignment was turned off in the clean VM. The VM reported zero wave output devices.

An independent Windows 11 Explorer probe observed both requested off-screen points immediately. With alignment on, both moved to (14, 2) within 500 ms. With alignment off, both stayed exact. Restoring alignment left the test file one grid row below its original position with the same SHA-256. Only the disposable test environments changed Explorer settings.

The [Windows build at `1d3ba68`](https://github.com/mtsk-studio/singularity-desktop/actions/runs/52112060378) passed 27 tests with zero skipped and verified 47 media hashes. The app checks the Explorer layout before capture and verifies the exact parked icon again before completion.

## Historical 1.2.0 validation

These results summarize local checks on the Windows renderer and installer. See the [release](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.0) for the public binary and its SHA-256 checksum.

### Graphics and recovery

The native renderer matched three reference starfields pixel for pixel. Recompiling all 22 shader outputs produced identical bytecode. Checks covered independent star, nebula and debris layers, both disc views, cinematic effects, icon paths and pause and resume.

In the browser fallback, clearing the background canvas while orbital stars continued to move reproduced the missing sky. Recovery restored the distant stars, nebula and debris even without a graphics restoration event. The original Windows trigger remains unknown.

### Memory under load

Two 360-frame playback runs on the versioned build peaked at 90.2 and 99.5 MiB of private resident memory. Separate full-scene stress runs sampled the renderer every 50 ms, including transitions.

| Final workload | Samples | Private resident | Commit | Total working set |
| --- | ---: | ---: | ---: | ---: |
| Delayed frames and three 2.5 second interruptions | 1,701 | 137.31 | 161.04 | 225.34 |
| Concurrent Inno Setup LZMA2/max compression of the non-video payload | 1,593 | 113.29 | 140.70 | 199.69 |

Playback resumed after all three interruptions. Private resident memory excludes shared pages. Commit includes nonresident allocations. The working set also counts shared pages. The 100-150 MiB target applies to normal native playback. Short peaks, multiple displays, drivers and other effects can push usage higher.

### Graphics activity and battery policy

Each mode ran in a separate desktop renderer during development. Edge and Top used a 1080-square live target with 10,000 stars, dust and debris. Video used 260 stars. Each stage included 28 memory samples. GPU values show mean activity on the busiest matching process engine after initialization.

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

The simulated battery transition switched to a static image and a 125 ms idle timer. Both GPU counters fell to zero. The resumed video peak exceeded the memory target. Earlier stress runs under concurrent load reached 195 MiB. These observations do not establish a memory cap or isolate battery drain. A physical discharge measurement included other work and had no app-off baseline.

### Installation and updates

The offline Windows Server 2025 evaluation VM exercised the production installer before the version bump. Its development build still reported 1.1.0. The public 1.2.0 binary has a different checksum.

- Upgrading public 1.0.0 kept the current account's settings. All 367 payload files matched their expected hashes.
- After per-user removal, installation under Program Files retained preferences and registered the startup service. A separate standard account started the app through the service after opting in.
- Repair worked while the wallpaper was active. Canceling removal kept the process, data and service. Confirming removal cleared the installation, account data and service. The guest stalled during restart and required a cold boot to check for leftovers. Shared WebView2 remained installed.
- The 1.1.0 updater detected public 1.2.0 and verified the complete 265,642,553-byte download, SHA-256 checksum and embedded version. The download check stopped before launching setup.

Remaining coverage includes more Windows 10 and 11 client configurations, mixed-DPI displays, alternate administrator credentials, multiple populated accounts during removal and interrupts during active audio or icon recovery. See the [signing requirements](../build/README.md#signed-builds) for separate distribution checks.
