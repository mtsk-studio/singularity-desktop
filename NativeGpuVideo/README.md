# Native graphics

The desktop application compiles the production scene, effects and cinematic sources from this folder. Its published build uses Direct3D 11 and Media Foundation by default. WebView2 provides compatibility recovery. The standalone executable here is the rendering test harness.

## Checks

Run from the repository root in PowerShell 7.

```powershell
./NativeGpuVideo/Verify-NativeRenderer.ps1 -ShadersOnly
git diff --exit-code -- NativeGpuVideo/Shaders
./NativeGpuVideo/Verify-NativeRenderer.ps1
```

The first command recompiles all 22 shader outputs with the Windows SDK x64 compiler. Review any changes against their HLSL source. The full run compares star pixels, space assets, rock checkpoints and icon trajectories with JavaScript references. It exercises gravity, bloom, matter, Classic restoration, Shutdown visuals, tiled rendering and both video views. It never requests system shutdown.

The tiled checks produce individual frames downsampled to 720 × 720. They do not measure real-time 8K or 16K playback. See [validation](../docs/VALIDATION.md) for process memory and app testing.
