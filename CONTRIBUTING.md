# Contributing to Singularity

Thank you for helping improve Singularity Interactive Desktop.

## Report an issue

Use GitHub Issues. Include the application version, Windows build, GPU and driver, renderer mode, steps to reproduce, expected result and actual result. Remove private information from logs or screenshots.

## Propose changes

Open an issue for substantial changes before implementing them. Fork the repository, create a focused branch, and submit a pull request describing the change and verification performed. Keep unrelated changes separate.

## Where to make changes

| Area | Source |
| --- | --- |
| Application, settings, tray, updater and browser fallback | [SingularityDesktop](SingularityDesktop/) |
| Direct3D renderer and shaders | [NativeGpuVideo](NativeGpuVideo/) |
| Windows startup service and setup helper | [StartupLauncher](StartupLauncher/) |
| Windows setup and uninstall logic | [Installer](Installer/) |
| npm wrapper and candidate WinGet manifests | [Distribution](Distribution/) |
| Build scripts, verification and release notes | [Release](Release/) |
| Automated checks and isolated installer tests | [RegressionTests](RegressionTests/) |
| Architecture, validation and README images | [docs](docs/) |
| GitHub Actions build and test workflow | [Windows build](.github/workflows/build.yml) |

## Build and verify

Use Windows x64, .NET 10 SDK and WebView2 Evergreen. Run the following from the source root:

    ./Release/Test-Local.ps1 -Publish
    ./Release/Test-Local.ps1 -Gpu

Record runtime changes and limitations in [the changelog](CHANGELOG.md) under a new Unreleased heading. Follow [the validation guide](docs/VALIDATION.md). Test affected features, including desktop restoration, cancellation, settings persistence and resource usage. Never disable Windows security protections to test an effect. Do not commit binaries, personal settings, credentials, logs or copyrighted assets without redistribution rights.

## Review and licensing

Contributions are reviewed by the maintainer. Original code contributions must be compatible with MIT; third-party components retain separate terms. Report security issues privately as described in SECURITY.md.
