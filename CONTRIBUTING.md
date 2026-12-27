# Contributing to Singularity

Thank you for helping improve Singularity Interactive Desktop.

## Report an issue

Use GitHub Issues. Include the application version, Windows build, GPU and driver, renderer mode, steps to reproduce, expected result and actual result. Remove private information from logs or screenshots.

## Propose changes

Open an issue for substantial changes before implementing them. Fork the repository, create a focused branch, and submit a pull request describing the change and verification performed. Keep unrelated changes separate.

## Where to make changes

| Area | Source |
| --- | --- |
| Application and feature map | [Runtime layout](docs/TECHNICAL.md#runtime-layout) |
| Windows application entry point | [Program.cs](SingularityDesktop/Program.cs) |
| Pure regression tests | [Tests](Tests/) |
| Local hardware and audio verification | [NativeRegression](Validation/NativeRegression/) |
| Direct3D renderer and shaders | [NativeGpuVideo](NativeGpuVideo/) |
| Windows startup service and setup helper | [StartupLauncher](StartupLauncher/) |
| Windows setup and uninstall logic | [Installer](Installer/) |
| npm wrapper and candidate WinGet manifests | [Distribution](Distribution/) |
| Build tools, signing and packaging | [build](build/) |
| Architecture, validation and README images | [docs](docs/) |
| GitHub Actions packaging workflow | [Windows build](.github/workflows/build.yml) |

## Build and verify

Follow the [Windows build instructions](build/README.md). From the repository root, run these commands in PowerShell 7.

    dotnet test Tests/Tests.csproj -c Release -r win-x64 --nologo -warnaserror
    ./build/Test-SourceLayout.ps1
    ./build/Test-Distribution.ps1
    ./build/Build-Local.ps1 -PublishOnly

Test affected features locally before pushing. Describe what you tested and any limitations in your pull request. For runtime changes, check desktop restoration, cancellation, settings persistence and resource usage. Record user-facing changes in [the changelog](CHANGELOG.md). Never disable Windows security protections to test an effect. Commit regression tests in [Tests](Tests/) alongside fixes. Use temporary directories and simulated HTTP responses. Never target a real profile or launch an installer from a test. Keep generated installers, personal settings, credentials and logs out of the repository.

Keep tracked text files under 500 lines. Split by responsibility before reaching the limit. Keep related code together and preserve the runtime asset paths. The CI check counts physical lines, including blank lines and comments.

For rendering changes, `dotnet run --project Validation/NativeRegression -c Release -r win-x64 -- --software` exercises every enumerated GPU and the software renderer without attaching to Explorer. Adding `--audio` plays short icon effects at 8% app volume and checks completed WinMM buffers. This is an interactive hardware check separate from unit tests.

## Review and licensing

Contributions are reviewed by the maintainer. Original code contributions must be compatible with MIT; third-party components retain separate terms. Report security issues privately as described in SECURITY.md.
