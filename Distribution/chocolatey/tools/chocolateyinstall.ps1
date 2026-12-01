$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitOperatingSystem -or [Environment]::OSVersion.Version.Build -lt 19041) { throw 'Requires Windows 10 build 19041 or later, x64.' }
if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64' -or $env:PROCESSOR_ARCHITEW6432 -eq 'ARM64') { throw 'ARM64 is not yet supported by this package.' }
Install-ChocolateyPackage -PackageName 'singularity' -FileType 'exe' -Url64bit 'https://github.com/mtsk-studio/singularity-desktop/releases/download/v1.1.0/Singularity-Setup.exe' -Checksum64 'CD7ED05F435AE544C7D53F950A09C6BB5800CAE2A79C24047093F1E770E642D9' -ChecksumType64 'sha256' -SilentArgs '/VERYSILENT /NORESTART /SP-' -ValidExitCodes @(0)
