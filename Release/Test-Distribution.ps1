[CmdletBinding()]
param([string]$Installer)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$ledger = (Get-Content (Join-Path $PSScriptRoot 'asset-provenance.json') -Raw | ConvertFrom-Json).assets
$inventory = @{}
foreach ($entry in $ledger) {
    if ($inventory.ContainsKey($entry.path)) { throw "Duplicate asset $($entry.path)" }
    $inventory[$entry.path] = $true
    if ((Get-FileHash -LiteralPath (Join-Path $root $entry.path)).Hash -ne $entry.sha256) {
        throw "Asset changed without ledger update $($entry.path)"
    }
}
foreach ($folder in 'Installer','SingularityDesktop/WebWallpaper') {
    Get-ChildItem (Join-Path $root $folder) -Recurse -File | ForEach-Object {
        $key = $_.FullName.Substring($root.Length+1).Replace('\','/')
        if ($_.Extension -in '.png','.jpg','.jpeg','.ico','.webm','.mp4','.wav','.mp3','.ogg','.gif','.svg','.webp','.bin' -and !$inventory.ContainsKey($key)) {
            throw "Untracked media $key"
        }
    }
}
$pending = @($ledger | Where-Object status -ne 'approved')
Write-Host "Verified $($ledger.Count) media hashes. $($pending.Count) require review."
$npm = Join-Path $root 'Distribution/npm'
$version = (Get-Content (Join-Path $npm 'package.json') -Raw | ConvertFrom-Json).version
$wrapper = Get-Content (Join-Path $npm 'install.cjs') -Raw
$winget = Join-Path $root "Distribution/winget/manifests/m/MTSKStudio/SingularityDesktop/$version"
$manifest = Get-Content (Join-Path $winget 'MTSKStudio.SingularityDesktop.installer.yaml') -Raw
$url = "https://github.com/mtsk-studio/singularity-desktop/releases/download/v$version/Singularity-Setup.exe"
if ($manifest -notmatch '(?m)^  InstallerSha256: ([A-Fa-f0-9]{64})\s*$') { throw 'Missing installer hash' }
$sha = $Matches[1]
if (!$manifest.Contains("InstallerUrl: $url") -or !$wrapper.Contains("const url = '$url'") -or !$wrapper.Contains("const sha = '$sha'")) {
    throw 'Distribution URLs or checksums disagree'
}
if ($wrapper -notmatch 'const size = (\d+);') { throw 'Missing npm download size' }
$size = [long]$Matches[1]
if ($Installer) {
    $appVersion = ([xml](Get-Content (Join-Path $root 'SingularityDesktop/SingularityDesktop.csproj') -Raw)).Project.PropertyGroup.Version
    if ($version -ne $appVersion) { throw 'Package metadata does not target the application version' }
    $file = Get-Item -LiteralPath $Installer
    if ($file.Length -ne $size -or (Get-FileHash -LiteralPath $file.FullName).Hash -ne $sha -or $file.VersionInfo.ProductVersion.Trim() -ne $version) {
        throw 'Installer does not match the pinned package version, length and hash'
    }
}
Write-Host "npm and candidate WinGet metadata agree for $version."
