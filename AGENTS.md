# Singularity Desktop development map

Start with [the runtime layout](docs/TECHNICAL.md#runtime-layout), [build instructions](build/README.md) and [contribution guide](CONTRIBUTING.md). The application targets Windows x64 with .NET 10.

## Find the owner

- The application starts in `SingularityDesktop/Program.cs`. Follow `Desktop/MainForm.cs` into the feature directory for its other partial declarations. Keep new logic in focused classes.
- Follow frame updates from `Rendering/Wallpaper.cs` through `Rendering/AdaptiveWallpaperHost.cs` to `Rendering/Direct3D/` or `Rendering/WebView/`.
- The app project links specific files from `NativeGpuVideo/`. Update the explicit project links when moving shared sources. The native test executable also compiles its own checks. Keep compiled shaders together with their sources in `NativeGpuVideo/Shaders/`.
- `SingularityDesktop/WebWallpaper/` contains runtime assets shared with the browser renderer. Check `build/asset-provenance.json` and the project content list before moving or editing assets.
- Setup starts at `Installer/Singularity.iss`. Its progress UI is in `Installer/UpdateProgress.iss`. Startup executables live in `StartupLauncher/` and package metadata lives in `Distribution/`.

## Check a change

- Keep source and other tracked text files below 500 lines. Run `./build/Test-SourceLayout.ps1` after staging new files.
- Run `dotnet test Tests/Tests.csproj -c Release -r win-x64 --nologo -warnaserror` and `./build/Test-Distribution.ps1`. Use temporary fixtures and simulated HTTP responses in tests.
- Use `Validation/NativeRegression/` for direct renderer checks. Use the manual installed Windows workflow for Explorer drags, setup and removal on disposable hosted machines.
- Keep the recovery record until restoration is verified. Preserve file identity, publisher, checksum and release checks. Keep private keys, profiles and generated output out of git.
- Record the exact revision, environment and checks performed. See `build/Verify-PublicRelease.ps1` for the separate public release requirements.
