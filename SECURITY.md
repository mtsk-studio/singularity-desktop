# Security

Singularity is a local desktop application, not a security boundary. Classic Devour is a visual effect and does not replace Windows authentication. Use Win+L for secure locking.

Screen captures for Devour are processed in memory and are not intentionally written or uploaded. OS paging and crash dumps remain outside the application's control. Native WebView2 messaging is restricted to local bundled content; no localhost HTTP listener is started. Permissions, external resource requests, popups and downloads are denied by the host. Local recovery journals track only owned integrations.

The updater downloads only after a user requests installation. It checks versioned GitHub release URLs, permitted redirect hosts, response sizes, installer SHA-256 and the product version. The unsigned public build has no independent publisher signature. Release checksums and the installer share a distribution source. The npm command contains its own pinned digest and expected length.

Version 1.2.0 and later require fresh GitHub metadata and both asset digests for each download. Routine cleanup is confined to per-user application cache folders. A confirmed purge can also remove a legacy GUID-named Temp directory if empty or containing the verified 1.1.0 installer. Unfamiliar files stop the purge. Sandbox installation tests can be blocked by Windows application control. Record that result and retain the policy.

## Report a vulnerability privately

Sign in to GitHub and open [Singularity security advisories](https://github.com/mtsk-studio/singularity-desktop/security/advisories). When **Report a vulnerability** is available, use the [private reporting form](https://github.com/mtsk-studio/singularity-desktop/security/advisories/new). Include the affected version, Windows build, impact and minimal reproduction steps. Redact personal data, credentials, paths and screenshots.

If the form is unavailable, withhold the details. You can request that the maintainer enable private reporting in a public issue without describing the vulnerability. Never post sensitive details in issues, pull requests or discussions.

Maintainers can [enable private reporting](https://docs.github.com/en/code-security/how-tos/report-and-fix-vulnerabilities/configure-vulnerability-reporting/configure-for-a-repository) under **Settings → Advanced Security → Private vulnerability reporting → Enable**.

A formal security audit and public release clearance remain outstanding. See the [signing requirements](build/README.md#signed-builds) and [validation results](docs/VALIDATION.md).
