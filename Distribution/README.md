# Package distribution
Candidate manifests and packages for release 1.1.0. Registry acceptance is separate from this repository. Do not advertise commands as available until registry publication is verified. All wrappers use the official GitHub release and a pinned SHA-256. Do not replace versioned release assets after package registration: publish a new version instead.
- WinGet: MTSKStudio.SingularityDesktop, moniker singularity-desktop.
- Chocolatey: singularity; current installer is per-user and may prompt for service elevation.
- Scoop: singularity; proposed Extras manifest. External installer and uninstall must be tested, including upgrades and service behavior.
- npm: singularity-desktop; explicit npx command, no hidden postinstall hook.
Current release requires exiting Singularity manually before uninstall. Full clean-machine package lifecycle verification is pending. The installer is unsigned; see release compatibility and third-party notices.
