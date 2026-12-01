$ErrorActionPreference = 'Stop'
$entry = Get-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A78224D5-254D-467A-9E7E-FD9971564A09}_is1' -ErrorAction SilentlyContinue
if (-not $entry) { Write-Host 'No registered Singularity installation for this user.'; return }
if (Get-Process -Name SingularityDesktop -ErrorAction SilentlyContinue) { throw 'Exit Singularity from its system tray before uninstalling.' }
if ($entry.UninstallString -notmatch '^"([^"]+\\unins[0-9]+\.exe)"$') { throw 'Unexpected uninstall command; use Windows Installed Apps.' }
$exe = $Matches[1]
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Registered uninstaller missing.' }
Uninstall-ChocolateyPackage -PackageName 'singularity' -FileType 'exe' -SilentArgs '/VERYSILENT /NORESTART' -File $exe -ValidExitCodes @(0)
