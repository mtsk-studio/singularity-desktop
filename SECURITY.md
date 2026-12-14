# Security

Singularity is a local desktop application, not a security boundary. Classic Devour is a visual effect and does not replace Windows authentication. Use Win+L for secure locking.

Screen captures for Devour are processed in memory and are not intentionally written or uploaded. OS paging and crash dumps remain outside the application's control. Native WebView2 messaging is restricted to local bundled content; no localhost HTTP listener is started. Permissions, external resource requests, popups and downloads are denied by the host. Local recovery journals track only owned integrations.

The updater downloads only after a user requests installation. It checks versioned GitHub release URLs, permitted redirect hosts, response sizes, installer SHA-256 and the product version. The unsigned public build has no independent publisher signature. Release checksums and the installer share a distribution source. The npm command contains its own pinned digest and expected length.

Version 1.2.0 and later require fresh GitHub metadata and both asset digests for each download. Routine cleanup is confined to per-user application cache folders. A confirmed purge can also remove a legacy GUID-named Temp directory if empty or containing the verified 1.1.0 installer. Unfamiliar files stop the purge. Sandbox installation tests can be blocked by Windows application control. Record that result and retain the policy.

Report suspected vulnerabilities privately to the maintainer; do not publish sensitive logs, screenshots or settings. A formal security audit and public release clearance remain outstanding. See the [signing requirements](build/README.md#signed-builds) and [validation results](docs/VALIDATION.md).
