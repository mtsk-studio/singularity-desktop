[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SignTool,[Parameter(Mandatory=$true)][string]$CertificateThumbprint,[string]$ISCC="$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",[string]$TimestampUrl='http://timestamp.digicert.com')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$thumb=$CertificateThumbprint.Replace(' ','')
if($thumb -notmatch '^[0-9A-Fa-f]{40}$'){throw 'Specify the authorized certificate thumbprint.'}
$cert=Get-Item "Cert:\CurrentUser\My\$thumb" -ErrorAction Stop
if(!$cert.HasPrivateKey -or $cert.NotBefore -gt (Get-Date) -or $cert.NotAfter -lt (Get-Date) -or
   $cert.EnhancedKeyUsageList.ObjectId -notcontains '1.3.6.1.5.5.7.3.3'){throw 'Valid private-key access required.'}
if(!(Test-Path -LiteralPath $SignTool -PathType Leaf)){throw 'SignTool not found'}
if(!(Test-Path -LiteralPath $ISCC -PathType Leaf)){throw 'Inno Setup compiler not found'}
if($TimestampUrl -notmatch '^https?://[A-Za-z0-9./:_-]+$'){throw 'Invalid timestamp URL'}
& (Join-Path $PSScriptRoot 'Build-Local.ps1') -PublishOnly
$pub=Join-Path $root 'publish'
$bootstrap=Join-Path $root 'Installer\MicrosoftEdgeWebview2Setup.exe'
$sig=Get-AuthenticodeSignature -LiteralPath $bootstrap
if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Microsoft Corporation'){throw 'Bootstrapper signature verification failed'}
$compilerLicense=Join-Path (Split-Path $ISCC -Parent) 'license.txt'
if(!(Test-Path -LiteralPath $compilerLicense)){throw 'Compiler license not found'}
$dest=Join-Path $pub 'Licenses\InnoSetup'
New-Item -ItemType Directory -Force $dest|Out-Null
Copy-Item -LiteralPath $compilerLicense -Destination $dest -Force
New-Item -ItemType Directory -Force (Join-Path $root 'dist') | Out-Null
& (Join-Path $PSScriptRoot 'Write-PayloadChecks.ps1') -Publish $pub -Output (Join-Path $root 'dist\payload-checks.iss')
$exe=Join-Path $pub 'SingularityDesktop.exe'
$dll=Join-Path $pub 'SingularityDesktop.dll'
$version=([xml](Get-Content (Join-Path $root 'SingularityDesktop\SingularityDesktop.csproj') -Raw)).Project.PropertyGroup.Version
if($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$'){throw 'Invalid release version'}
foreach($f in $exe,$dll){if((Get-Item -LiteralPath $f).VersionInfo.ProductVersion.Split("+")[0] -ne $version){throw "Stale or mislabeled payload: $f"} }
$sign = Join-Path $PSScriptRoot 'Sign-Binary.ps1'
$options = @{ SignTool = $SignTool; Thumbprint = $thumb; TimestampUrl = $TimestampUrl }
foreach ($file in $exe, $dll, (Join-Path $root 'StartupLauncher\SingularityStartup.exe')) {
    & $sign @options -Path $file
}
# Re-embed the signed service before signing the elevated helper.
& (Join-Path $root 'StartupLauncher\Build-StartupService.ps1') -InstallerOnly
& $sign @options -Path (Join-Path $root 'StartupLauncher\SingularityStartupSetup.exe')

# Inno substitutes $f with a quoted path. Require a fresh verified uninstaller.
$uninstaller = Join-Path $root ("dist\uninst-" + [guid]::NewGuid().ToString('N') + '.exe')
$pwsh = Join-Path $PSHOME 'pwsh.exe'
$command = '-srelease=$q' + $pwsh + '$q -NoProfile -NonInteractive -File $q' +
    $sign + '$q -SignTool $q' + $SignTool + '$q -Thumbprint ' + $thumb +
    ' -TimestampUrl ' + $TimestampUrl + ' -UninstallerCopy $q' + $uninstaller + '$q -Path $f'
& $ISCC '/DPublicSigning=1' "/DAppVersion=$version" $command (Join-Path $root 'Installer\Singularity.iss')
if ($LASTEXITCODE) { throw 'Signed installer build failed' }
$setup = Join-Path $root 'dist\Singularity-Setup.exe'
foreach ($file in $uninstaller, $setup) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing signed output: $file" }
    & $sign @options -Path $file -VerifyOnly
}
Move-Item -LiteralPath $uninstaller -Destination (Join-Path $root 'dist\signed-uninstaller.exe') -Force
$hash=(Get-FileHash -LiteralPath $setup).Hash
"$hash  Singularity-Setup.exe"|Set-Content (Join-Path $root 'dist\SHA256SUMS.txt') -Encoding ascii
Write-Host 'Signed candidate built. Public-release gate must still pass with acceptance evidence.'
