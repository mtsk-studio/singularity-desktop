# Security

Singularity is a local desktop application, not a security boundary. Classic Devour is a visual effect and does not replace Windows authentication. Use Win+L for secure locking.

Screen captures for Devour are processed in memory and are not intentionally written or uploaded. OS paging and crash dumps remain outside the application's control. Native WebView2 messaging is restricted to local bundled content; no localhost HTTP listener is started. Permissions, external resource requests, popups and downloads are denied by the host. Local recovery journals track only owned integrations.

Report suspected vulnerabilities privately to the maintainer; do not publish sensitive logs, screenshots or settings. A formal security audit and public release clearance remain outstanding. See Release/RELEASE-STATUS.md.
