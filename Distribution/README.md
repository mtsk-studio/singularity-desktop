# Windows distribution

The [npm wrapper for 1.2.1](https://www.npmjs.com/package/singularity-desktop/v/1.2.1) installs [Singularity Desktop v1.2.1](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.1). Run `npx singularity-desktop` on Windows x64 with Node.js 20 or later. The wrapper downloads the versioned GitHub installer, validates the byte count and SHA-256, then opens the wizard. It has no postinstall script.

The [initial WinGet submission](https://github.com/microsoft/winget-pkgs/pull/494385) for **MTSKStudio.SingularityDesktop** targets 1.1.0 and awaits moderator approval. The 1.2.1 manifests under `winget/` are candidates. Do not advertise a WinGet installation command until acceptance is confirmed.

## Updating package metadata

1. Assign a new application version and prepare the final installer. Preserve all previously published versioned binaries.
2. Update the npm package version, wrapper URL, displayed version, size and hash. Add a matching WinGet manifest directory.
3. Run `./build/Test-Distribution.ps1 -Installer ./dist/Singularity-Setup.exe` and verify the package lifecycle on clean Windows accounts.
4. Review the [packaging instructions](../build/README.md) before any separate publication action.

The default verification command without an installer checks local metadata and media hashes. It does not contact a registry or publish a package.
