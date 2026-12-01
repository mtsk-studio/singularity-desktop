# Native renderer migration — local development milestone

**Status: experimental; production integration and feature parity are not complete. This is not the v1.1 release.**

## Working native components
- Direct3D 11 GPU video playback through Media Foundation; original 1440x1440 video assets and original alpha masks.
- Native scene compositor: disc transforms, CSS color matrices, lensed and moving stars, original nebula, original rock textures and GPU-instanced debris. Single-channel star textures and cached orbit candidates reduce memory and CPU cost.
- Native debris lifecycle: deterministic orbit, graze, capture, restore, reform and shutdown-scatter calculations.
- Original procedural black-hole HLSL shader and RK2 orbit table.
- Native Devour screenshot-matter shader, original jittered triangle mesh, absorption and scatter/restore passes; full-source copy at the endpoints to avoid triangle seams.
- Reproducible tests: Verify-NativeRenderer.ps1. Full scene launcher: Test-Native-Video.cmd (optional top argument). Space pauses/resumes; Escape closes. Does not invoke Windows shutdown.

## Latest verified measurements
Development PC: Intel UHD Graphics, D3D feature level 11_1, 1920x1080 swap chain, 1440x1440 original video, 10,000 stars and 20 rocks, original nebula.
- Edge scene: private resident 100.2–104.7 MiB, average 102.5 MiB; total working set average 171.1 MiB. First video frame 0.221 s after media initialization.
- Top scene: private resident 102.6–113.1 MiB, average 107.5 MiB; total working set average 176.2 MiB. First video frame 0.307 s.
- Both: 360 presented frames, approximately 60 FPS steady playback, verified nonblack and changing black-hole texture, pause and resume.
- Private physical memory is sampled with K32GetProcessMemoryInfo / PROCESS_MEMORY_COUNTERS_EX2. It is not the same as total process working set or GPU memory.
- Three 1920x1080 starfield reference cases: zero differing pixels and zero alpha difference.
- Six debris-state checkpoints matched the original reference within floating-point tolerance.
- All 16 original 128x128 rock sprites and the original 384x216 nebula: zero mismatched RGBA bytes.
- Four hardware-rendered gravity shader cases passed (edge/top; original/red); not full browser pixel-parity testing.
- Seven hardware-rendered Devour matter checkpoints passed. Both intact and reconstructed endpoints matched all 2,073,600 source pixels; fully absorbed and final shutdown frames contained zero lit pixels.
- Native shader and C# builds: no errors or warnings. Existing application regression suite: 47 native checks + 10 JS tests passed.
- Codex Sol medium source-only sessions contributed the space asset and rock simulation translations; local DCL applied, corrected, compiled and independently tested them.

## Remaining release gates
- Integrate the native scene into the production wallpaper host, including dynamic settings, video speed variants, static and procedural quality modes, explicit GPU adapter selection, adaptive frame pacing, fallback/recovery, multi-monitor and Explorer lifecycle.
- Complete visual parity for bloom above 100%, distant thermal highlights, gravity trails, icon absorption/ejection, event audio and other effect overlays.
- Integrate native cinematic matter with desktop capture, native black-hole and rupture/void effects, rock transfer, audio timing, Classic restore lifecycle and graceful Shutdown Devour callback; test without real power-off first.
- Production full-app RAM/CPU/GPU benchmarks (including covered desktop, Devour, multiple monitors and cold startup), visual comparisons, real shutdown, installer/uninstaller, regression and compatibility testing.
- The target of <=150 MiB refers to the complete production application; isolated renderer measurements do not establish that target.
- Installed WebView2 application and public GitHub release remain unchanged. Do not publish or mark v1.1 complete until the above gates pass.