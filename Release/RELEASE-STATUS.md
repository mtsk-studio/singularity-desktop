# Release readiness

## Public v1.2.0

[Release notes](v1.2.0-notes.md) · [Changelog](../CHANGELOG.md) · [Validation](../docs/VALIDATION.md)

Like 1.1.0, this Windows x64 build is unsigned. It is distributed through GitHub with a SHA-256 checksum. Both assets are required by the 1.1.0 in-app updater. Preserve the original versioned assets and use a new patch version for any replacement.

The installer uses application source from `591f932`. The subsequent packaging commit records its exact digest, byte count and release documentation. The npm wrapper and candidate WinGet manifests in this repository point to this installer. Publishing either package is a separate action.

The stricter signed-release checks remain open. They require a trusted publisher certificate and timestamps, review of 14 composite audio entries and wider hardware and account acceptance. Historical evidence and the pre-version-bump VM run do not qualify the final binary for those checks.

## Preparing a signed release

1. Complete the [acceptance matrix](../docs/VALIDATION.md), resolve the 14 composite audio entries requiring review and confirm the final artwork inventory.
2. Assign a new version in the application project, finalize the changelog in a versioned notes file and prepare a signed candidate with `Build-SignedCandidate.ps1`. Never replace a released binary under the same tag.
3. Pin npm and candidate WinGet to the final version, byte length and SHA-256. Do not distribute a package against temporary build output.
4. Record the exact installer digest and evidence for each acceptance case in a new acceptance JSON file. Preserve historical results. Run `Verify-PublicRelease.ps1` with that file and the expected publisher certificate thumbprint. Investigate every failure.
5. Obtain release approval separately. CI builds and uploads workflow artifacts only. A push, tag, pull request or workflow rerun cannot publish or replace a GitHub release through this workflow.

The strict check includes package consistency, asset hashes, redistribution evidence, signed binaries, trusted timestamps and acceptance results. The default historical acceptance file does not qualify a new build.

---

## Historical evidence

# Public v1.0.0

The initial public release is based on the tested internal v1.4.9 development build. Public versioning starts at 1.0.0. Runtime features are unchanged. The installer supports an explicit exact-hash migration exception for the previous internal build; normal downgrades remain blocked. The public installer is unsigned. Compatibility and testing limits below remain applicable.

# Release candidate 1.4.9

Status: original source licensed under MIT; 1.4.8 runtime tested on the local laptop, 1.4.9 packages updated licensing. Public signed-release gate remains stricter than local unsigned distribution.

## Completed

- Removed the legacy native localhost HTTP listener, restricted WebView2 external resource access and denied downloads, popups and permission requests.
- Browser process reconstruction with retry; idle event-based audio workers; Devour host created only when enabled; fewer unnecessary icon, hotkey, idle and display-refresh polls; bounded activity log; retained unresolved audio recovery entries.
- Fixed the missing 16K shader step count. Cached exact star-region predicates and released unused canvas backing stores. At 1920x1080 with 10000 stars, sampled orbit raster medians were Edge 13.1 -> 6.1 ms, Top 83.65 -> 24.55 ms with matching output hashes. These are component measurements, not whole-app FPS.
- Local process-tree samples: baseline 26.89 percent of one logical CPU core, 660.3 MiB private bytes, 332.2 MiB summed working set; final warm samples 22.87 and 26.50 percent, 655.6 and 655.4 MiB private, about 1282 MiB working set. Different residency and small samples do not establish a reproducible whole-app RAM or GPU improvement.
- Upgrade 1.4.7 -> 1.4.8 succeeded on this Windows 11 x64 laptop. Installer resumed the wallpaper; 334 payload files matched, original setting values unchanged. Isolated Inno numeric comparator accepted newer and equal versions and rejected older ones. No automatic online updater.
- Build succeeded without warnings/errors. Fresh signed-build staging and expected-signer verification added. Tests and local artifacts archived outside the release repository.

## Outstanding

- Full physical Windows 10/11 hardware, drivers, multi-monitor/mixed DPI, 16K GPU operation, clean-machine install and final uninstall matrix not qualified. Windows support is subject to .NET 10 and WebView2 support; no 32-bit/native ARM64 build qualified.
- Browser reconstruction, both Devour behaviors, renderer, shortcut, capture, audio and isolated owner-crash regression checks passed. The original grouping fixture was inconclusive; the replacement native foreign-window test successfully closed 3, 7 and 10 fixtures, and three repeated compositor tests verified the seven-window cap, single completion and cleanup. Physical disconnected audio endpoint recovery not tested. Experimental WebView suspension was removed when it failed to reliably suspend; no visual quality reduction to claim resource savings.
- MIT is selected and included. Both Pixabay sounds and all three historical Creative Commons sources were verified. Composite-use conditions apply to the two restoration mixes and their tempo variants; raw source recordings are excluded. The strict signed-release gate still requires composite redistribution review, trusted signing and wider compatibility evidence. The local installer is unsigned. No GitHub remote or publication performed.

See acceptance.json, asset-provenance.json and SECURITY.md. The version should remain monotonic for upgrades; do not relabel a newer installed development build as 1.0.0.

## Follow-up local tests (2026-11-30)

Installed v1.4.8 tested under three 5-second samples per scenario after warmup on Windows 11 x64, eight logical CPUs, Intel UHD and Quadro P520 2 GiB, 16 GiB RAM. CPU figures below are percent of total logical CPU capacity; private memory is summed process private bytes, not shared resident memory. Windows GPU Engine and GPU Process Memory counters were filtered to the app process tree. Baseline CPU 3.3-4.9%, private 693-722 MiB; maximum appearance on automatic Intel CPU 10.2-11.2%, private 863-867 MiB, shared GPU 307-330 MiB; maximum appearance on explicit NVIDIA CPU 12.6-15.1%, private 1094-1137 MiB, dedicated GPU 319-351 MiB, shared 119 MiB; CPU mode maximum appearance CPU 29.6-30.6%, private 682-690 MiB, shared GPU 38 MiB. Both GPUs initialized and fell back from requested 16K procedural mode at the 720p smoothness threshold; these are sustained fallback measurements, not 16K shader throughput. CPU mode left display hardware enabled; no 8 GiB physical-memory boot test. Original settings restored. No visual or sound changes in 1.4.9.

Window-close replacement audit used the production capture/queue functions with actual temporary foreign WinForms processes and WM_CLOSE; not a replay of all physical mouse gestures. 3/3 closed and animated in one group; 7/7 closed and captured over two groups; 10/10 closed, seven animated within one group and three intentionally fail-open. Three synthetic ten-window compositor bursts confirmed the cap, one completion and disposal. No unrelated windows closed.

## Public v1.1.0 release candidate

Native Direct3D 11 primary rendering and cinematic backend, automatic quality recovery, high-priority startup service, native installer helper, Studio reset and GitHub updater. Tested on the development Windows 11 laptop; the developer confirmed actual Shutdown Devour and cold boot takeover. Local installer upgrade and service registration/ACL tests passed. The stricter signed-release gate remains unsatisfied: trusted publisher certificate, composite audio review, pristine clean-machine, full uninstall and physical multi-monitor acceptance are outstanding. Unsigned distribution follows the previous public release's disclosed limitations. See v1.1.0-notes.md for the release change summary.
