# Windows distribution

The Windows installer CLI is available on [npm](https://www.npmjs.com/package/singularity-desktop) and [GitHub Packages](https://github.com/users/mtsk-studio/packages/npm/package/singularity-desktop). Run `npx singularity-desktop` on Windows x64 with Node.js 20 or later. The wrapper downloads the versioned GitHub installer, validates the byte count and SHA-256, then opens the wizard. It has no postinstall script.

The [initial WinGet submission](https://github.com/microsoft/winget-pkgs/pull/494385) for **MTSKStudio.SingularityDesktop** targets 1.1.0 and awaits moderator approval. The 1.2.1 manifests under `winget/` are candidates. Do not advertise a WinGet installation command until acceptance is confirmed.

## Updating package metadata

1. Assign a new application version and prepare the final installer. Preserve all previously published versioned binaries.
2. Update the npm package version, wrapper URL, displayed version, size and hash. Add a matching WinGet manifest directory.
3. Run `./build/Test-Distribution.ps1 -Installer ./dist/Singularity-Setup.exe` and verify the package lifecycle on clean Windows accounts.
4. Follow the [signed build and acceptance instructions](../build/README.md#signed-builds). Run `build/Verify-PublicRelease.ps1` against the exact final installer and signed payload. Resolve every failure before tagging or publishing.
5. Commit the matching wrapper before tagging the release. Attach the verified installer and checksums to a draft, then publish it as the latest stable release. Keep the CLI and WinGet manifests pinned to the last public installer until the final candidate is ready.

## Publishing the CLI

The [registry workflow](../.github/workflows/github-packages.yml) runs when a stable GitHub release is published. It reads the tagged files, checks the version, installer URL, size and SHA-256 against the release asset, and publishes both copies. It skips prereleases and older releases.

- npm receives `singularity-desktop` through [trusted publishing](https://docs.npmjs.com/trusted-publishers/). Keep the workflow filename `github-packages.yml` in sync with the npm trusted publisher settings.
- GitHub Packages receives `@mtsk-studio/singularity-desktop` with the repository workflow token. The scope applies only to the staged GitHub copy.

After each publish, the workflow downloads and compares the registry files. If a run fails or another workflow created the release without triggering publication, run [the workflow](https://github.com/mtsk-studio/singularity-desktop/actions/workflows/github-packages.yml) manually from `main`. It checks npm authentication, verifies existing copies and publishes only missing versions of the latest stable release. A mismatch requires investigation because published versions cannot be overwritten.

The default verification command without an installer checks local metadata and media hashes. It does not contact a registry or publish a package.
