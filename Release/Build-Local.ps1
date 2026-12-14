[CmdletBinding()]
param([string]$ISCC="$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",[switch]$PublishOnly)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=Join-Path $root 'SingularityDesktop\SingularityDesktop.csproj'
$pub=Join-Path $root 'publish'
$version=([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
if($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$'){throw 'Invalid release version in project file'}
# Publish is a generated directory; rebuild it cleanly to avoid obsolete binaries in updates.
if(Test-Path -LiteralPath $pub){Remove-Item -LiteralPath $pub -Recurse -Force}
dotnet publish $project -c Release -r win-x64 --self-contained true -o $pub --nologo -warnaserror
if($LASTEXITCODE -ne 0){throw 'Publish failed'}
$assets=Get-Content (Join-Path $root 'SingularityDesktop\obj\project.assets.json') -Raw|ConvertFrom-Json
$packageRoots=@($assets.packageFolders.PSObject.Properties.Name)
$runtime=Get-Content (Join-Path $pub 'SingularityDesktop.runtimeconfig.json') -Raw|ConvertFrom-Json
$deps=@($runtime.runtimeOptions.includedFrameworks|ForEach-Object {
    [pscustomobject]@{name=$_.name+'.Runtime.win-x64';version=$_.version}
})
$wv=@($assets.libraries.PSObject.Properties.Name|Where-Object {$_ -like 'Microsoft.Web.WebView2/*'})
if($wv.Count -ne 1){throw 'Cannot identify the resolved WebView2 package'}
$deps+=[pscustomobject]@{name='Microsoft.Web.WebView2';version=($wv[0] -split '/')[1]}
foreach($dep in $deps){
    $pkg=$null
    foreach($dir in $packageRoots){
        $candidate=Join-Path $dir ($dep.name.ToLowerInvariant()+'\'+$dep.version)
        if(Test-Path $candidate){$pkg=$candidate;break}
    }
    if(!$pkg){throw "Missing package: $($dep.name) $($dep.version)"}
    $files=@(Get-ChildItem $pkg -File|Where-Object Name -match '^(license|notice|third-party-notices)(\.txt)?$')
    if(!$files.Count){throw "License not found for $($dep.name)"}
    $dest=Join-Path $pub ('Licenses\'+$dep.name+'-'+$dep.version)
    New-Item -ItemType Directory -Force $dest|Out-Null
    $files|Copy-Item -Destination $dest -Force
    Write-Host "Included $($dep.name) $($dep.version) license notices"
}
# Native rendering is the normal production route; browser is a recovery fallback.
Set-Content -LiteralPath (Join-Path $pub 'native-renderer-trial.enabled') 'native default' -Encoding ascii
Set-Content -LiteralPath (Join-Path $pub 'native-cinematic-trial.enabled') 'native default' -Encoding ascii
& (Join-Path $root 'StartupLauncher\Build-StartupService.ps1')
if($PublishOnly){return}
$bootstrap=Join-Path $root 'Installer\MicrosoftEdgeWebview2Setup.exe'
if(!(Test-Path $bootstrap)){throw 'Obtain the official Microsoft WebView2 bootstrapper as described in README.'}
$sig=Get-AuthenticodeSignature $bootstrap
if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Microsoft Corporation'){throw 'Bootstrapper signature verification failed'}
if(!(Test-Path $ISCC)){throw 'Inno Setup compiler not found'}
$compilerLicense=Join-Path (Split-Path $ISCC -Parent) 'license.txt'
if(!(Test-Path $compilerLicense)){throw 'Compiler license not found'}
$dest=Join-Path $pub 'Licenses\InnoSetup'
New-Item -ItemType Directory -Force $dest|Out-Null
Copy-Item $compilerLicense $dest -Force
New-Item -ItemType Directory -Force (Join-Path $root 'dist') | Out-Null
& (Join-Path $PSScriptRoot 'Write-PayloadChecks.ps1') -Publish $pub -Output (Join-Path $root 'dist\payload-checks.iss')
& $ISCC /Qp "/DAppVersion=$version" (Join-Path $root 'Installer\Singularity.iss')
if($LASTEXITCODE){throw 'Installer compilation failed'}
$installer=Join-Path $root 'dist\Singularity-Setup.exe'
"$((Get-FileHash $installer).Hash)  Singularity-Setup.exe"|Set-Content (Join-Path $root 'dist\SHA256SUMS.txt') -Encoding ascii
Write-Host 'Unsigned local release candidate built. Public release remains subject to Verify-PublicRelease.ps1.'
