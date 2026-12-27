[CmdletBinding()]
param([string]$Installer,[string]$InstalledExe,[string]$AcceptanceFile,[string]$ExpectedPublisherThumbprint)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
if(!$Installer){$Installer=Join-Path $root 'dist\Singularity-Setup.exe'}
if(!$InstalledExe){$InstalledExe=Join-Path $root 'publish\SingularityDesktop.exe'}
if(!$AcceptanceFile){$AcceptanceFile=Join-Path $root 'dist\acceptance.json'}
$fail=New-Object 'System.Collections.Generic.List[string]'
if(!(Test-Path (Join-Path $root 'LICENSE') -PathType Leaf) -and !(Test-Path (Join-Path $root 'LICENSE.md') -PathType Leaf)){$fail.Add('Creator must select and include an explicit open-source license.')}
function Require([bool]$ok,[string]$message){if(!$ok){$script:fail.Add($message)}}
try { & (Join-Path $PSScriptRoot 'Test-Distribution.ps1') -Installer $Installer }
catch { $fail.Add($_.Exception.Message) }
$ledger=Get-Content (Join-Path $PSScriptRoot 'asset-provenance.json') -Raw|ConvertFrom-Json
$assets=@(Get-ChildItem (Join-Path $root 'SingularityDesktop\WebWallpaper') -Recurse -File|Where-Object Extension -in '.png','.jpg','.jpeg','.ico','.webm','.mp4','.wav','.mp3','.ogg','.gif','.svg','.webp','.bin')
$assets+=@(Get-ChildItem (Join-Path $root 'Installer') -File|Where-Object Extension -in '.png','.jpg','.jpeg','.ico','.webp','.svg')
foreach($file in $assets){
 $rel=$file.FullName.Substring($root.Length+1).Replace('\','/')
 $matches=@($ledger.assets|Where-Object path -eq $rel)
 if($matches.Count -ne 1){$fail.Add("Asset not uniquely inventoried: $rel");continue}
 $entry=$matches[0];Require ((Get-FileHash $file.FullName).Hash -eq $entry.sha256) "Asset hash changed: $rel"
 Require ($entry.status -eq 'approved' -and ![string]::IsNullOrWhiteSpace($entry.rightsHolder) -and ![string]::IsNullOrWhiteSpace($entry.license) -and ![string]::IsNullOrWhiteSpace($entry.evidence)) "Redistribution evidence missing: $rel"
}
if($ExpectedPublisherThumbprint -notmatch "^[0-9A-Fa-f]{40}$"){$fail.Add("Expected signing certificate thumbprint must be supplied.")}
$installedDll=Join-Path (Split-Path $InstalledExe -Parent) "SingularityDesktop.dll"
$launcher = Join-Path $root 'StartupLauncher/SingularityStartup.exe'
$helper = Join-Path $root 'StartupLauncher/SingularityStartupSetup.exe'
$uninstaller = Join-Path $root 'dist/signed-uninstaller.exe'
foreach($f in @($Installer,$InstalledExe,$installedDll,$launcher,$helper,$uninstaller)){
 if(!(Test-Path -LiteralPath $f -PathType Leaf)){$fail.Add("Missing signed binary: $f");continue}
 $sig=Get-AuthenticodeSignature -LiteralPath $f
 Require ($sig.Status -eq 'Valid' -and $null -ne $sig.TimeStamperCertificate) "Trusted timestamped Authenticode signature missing: $f"
 Require ($null -ne $sig.SignerCertificate -and $sig.SignerCertificate.Thumbprint -eq $ExpectedPublisherThumbprint) "Unexpected publisher: $f"
}
if(!(Test-Path -LiteralPath $AcceptanceFile -PathType Leaf)){$fail.Add('Acceptance evidence missing')}
else{
 $a=Get-Content -LiteralPath $AcceptanceFile -Raw|ConvertFrom-Json
 if(Test-Path -LiteralPath $Installer -PathType Leaf){Require ($a.installerSha256 -eq (Get-FileHash -LiteralPath $Installer).Hash) 'Acceptance evidence is not tied to the exact installer'}
 foreach($test in 'cleanInstall','upgrade','uninstall','crashRecovery','mixedDpiMultiMonitor','rendererMatrix','compilerLicense'){
  $v=$a.$test;Require ($null -ne $v -and $v.status -eq 'passed' -and ![string]::IsNullOrWhiteSpace($v.evidence)) "Acceptance evidence missing: $test"
 }
}
if($fail.Count){$fail|ForEach-Object{Write-Host "BLOCKED: $_"};exit 2}
Write-Host 'PASS: public release evidence and signatures verified.'
