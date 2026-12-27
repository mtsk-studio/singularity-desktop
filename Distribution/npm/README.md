# Singularity Interactive Desktop

The [Windows installer for 1.2.2](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.2) is **unsigned**. Windows may warn or block installation. The CLI checks the download size and SHA-256. These checks cannot authenticate the publisher. Leave Windows security protections enabled.

Run `npx singularity-desktop` to download the official versioned installer, verify its pinned SHA-256 and open its installation wizard. Alternatively, `npm install -g singularity-desktop` installs the CLI, then run `singularity-desktop` explicitly. There are no installation lifecycle hooks. Windows x64, Node.js 20+; administrator consent may be required by the official installer. Uninstall the desktop application through Windows Installed Apps or the Singularity tray menu. Setup waits for desktop recovery before removing the app.
