# Singularity high-priority startup

One user preference: start with Windows, or do not start automatically.
The installer provisions a native automatic Windows service by default.
Its interactive launch is gated by the user's Run opt-in and StartupApproved.
There is no normal/high priority selector. The existing task and Run routes
remain emergency fallback paths when administrator consent is declined or
the service is unavailable.

The SCM starts the service at boot. WTS session events trigger attempts to
launch the configured SingularityDesktop.exe under the non-elevated user's
token, with a fixed --startup argument. Only an absolute local fixed-drive
path to that executable is accepted. No renderer runs as LocalSystem.
Application configuration and the duplicate-instance mutex remain authoritative.
A session/logon LUID is recorded after a successful launch, so the service
does not continually restart a deliberately closed application.

Build-StartupService.ps1 compiles the service and an elevated installation
helper containing the service as a binary resource. The helper writes that
embedded payload into Program Files under explicit SYSTEM/Administrators
write permissions, validates existing paths and service configuration, and
rolls back a failed replacement. No elevated script or external payload copy
is required by the public installer. The --status command verifies the
service identity, ACLs, automatic startup and running state.

Inno Setup automatically provisions or updates the service, with a standard
Windows administrator consent prompt when necessary. It skips elevation
when the installed service hash and status already match. Uninstall requests
administrator approval to stop and remove the protected service executable.
If its own image is locked, the removed executable is renamed and scheduled
for deletion at reboot, rather than scheduling deletion of a future install.
Service is machine-wide; other user installations retain their task fallback
if one user removes it. Multi-user installation/uninstallation acceptance
must still be tested.

Build-SignedCandidate.ps1 signs the service before embedding it in the helper,
then signs the helper and main setup. The current local build is unsigned.
Do not publish before the release acceptance and signing gates pass.

Cold boot 2026-12-01: Singularity and Wallpaper Engine services both started
at 23:15:38. Both applications launched at 23:15:44. User reported Singularity
overriding Wallpaper Engine almost instantly when the desktop appeared.
