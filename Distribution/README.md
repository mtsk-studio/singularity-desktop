# Windows distribution

GitHub offers [version 1.2.0](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.0). The npm registry still serves the wrapper for 1.1.0. The 1.2.0 wrapper and WinGet manifests here are prepared for separate publication. Run `npx singularity-desktop` on Windows x64 with Node.js 20 or later. The npm wrapper downloads the versioned GitHub installer, validates the byte count and SHA-256, then opens the wizard. It has no postinstall script.

WinGet submission **MTSKStudio.SingularityDesktop** is pending approval. The manifests under `winget/` are candidates. Do not advertise a WinGet installation command until acceptance is confirmed.

## Updating package metadata

1. Assign a new application version and prepare the final installer. Preserve all previously published versioned binaries.
2. Update the npm package version, wrapper URL, displayed version, size and hash. Add a matching WinGet manifest directory.
3. Run `./Release/Test-Distribution.ps1 -Installer ./dist/Singularity-Setup.exe` and verify the package lifecycle on clean Windows accounts.
4. Review the [release checklist](../Release/RELEASE-STATUS.md) before any separate publication action.

The default verification command without an installer checks local metadata and media hashes. It does not contact a registry or publish a package.
