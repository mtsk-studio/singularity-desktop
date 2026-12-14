#requires -Version 7.0
[CmdletBinding()]
param([string]$ISCC="$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe")
$ErrorActionPreference='Stop'
if (![Environment]::Is64BitProcess -or !$IsWindows) {throw 'Run from 64-bit Windows PowerShell 7.'}
if (([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Use a non-elevated session for this per-user fixture.'
}
$repo=Split-Path $PSScriptRoot -Parent
$project=Join-Path $PSScriptRoot 'NativeRegression'
$guid=[guid]::NewGuid()
$id='SingularityQA'+$guid.ToString('N')
$work=Join-Path $repo "dist\verification\$id"
$app=Join-Path $env:LOCALAPPDATA "Programs\$id"
$exe=Join-Path $app 'SingularityDesktop.exe'
$profileRoot=Join-Path $env:LOCALAPPDATA $id
$settings=Join-Path $profileRoot 'Settings\settings.json'
$key="HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{$guid}_is1"
$startMenu=Join-Path ([Environment]::GetFolderPath('Programs')) $id
foreach($path in $work,$app,$profileRoot,$key,$startMenu) {
    if(Test-Path -LiteralPath $path){throw "Fixture collision at $path"}
}
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Evidence $work"
function Assert-Check($condition,[string]$message){
    if(!$condition){throw "FAIL $message"}
    Write-Host "PASS $message"
}
function Get-ProbeEvents {
    Get-Content -LiteralPath (Join-Path $profileRoot 'events.log') -ErrorAction SilentlyContinue
}
function Wait-Hidden([int]$count){
    for($i=0;$i -lt 150;$i++){
        if(@(Get-ProbeEvents | Where-Object {$_ -match ' hidden$'}).Count -ge $count){return}
        Start-Sleep -Milliseconds 200
    }
    throw 'The hidden fixture did not start'
}
function Invoke-SetupTest([string]$package,[string]$label,[bool]$expectSuccess=$true){
    $log=Join-Path $work "$label.log"
    $opts='/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /LOG="'+$log+'"'
    if($package -ne $uninstaller){$opts+=' /STARTUP=off'}
    $p=Start-Process -FilePath $package -ArgumentList $opts -PassThru -WindowStyle Hidden
    if(!$p.WaitForExit(120000)){throw "Timed out during $label. No process was terminated."}
    Assert-Check (($p.ExitCode -eq 0) -eq $expectSuccess) "$label exit $($p.ExitCode)"
}
# Compile the production Pascal event handlers under a unique identity. The only
# payload is the probe and its runtime, with no service, browser installer or [Run].
$source=Get-Content (Join-Path $repo 'Installer\Singularity.iss') -Raw
$code=$source.Substring($source.IndexOf('[Code]'))
$code=$code.Replace('A78224D5-254D-467A-9E7E-FD9971564A09',$guid.ToString())
$code=$code.Replace('SingularityInteractiveDesktop-v3',"$id-app").Replace('SingularityInteractiveDesktop',$id)
$code=$code.Replace('SingularityDesktop.RemoveRequest.v1',"$id-remove").Replace('SingularityDesktop.UpdateRequest.v2',"$id-update")
$code=$code.Replace('SingularityDesktop.GracefulUpdate.v1',"$id-message").Replace('Global\SingularityDesktop-Removing-v1',"$id-removing")
$code=$code.Replace('Singularity | Desktop Settings',$id).Replace('Singularity Interactive Desktop',$id)
$code=$code.Replace('{localappdata}\Singularity\',"{localappdata}\$id\")
$code=$code.Replace('{commonpf64}\Singularity Startup\',"{localappdata}\$id\")
$code=$code.Replace('then ShowUpdateProgress();','then Log(''QA upgrade'');')
if($code -match 'SingularityInteractiveDesktop|SingularityDesktop\.RemoveRequest|SingularityDesktop\.UpdateRequest|Singularity \| Desktop Settings|Global\\|\\Singularity\\|A78224D5'){throw 'Unisolated production identity'}
foreach($v in '1.0.0','1.1.0'){
    dotnet build $project -c Release --nologo -warnaserror "-p:FixtureVersion=$v" > (Join-Path $work "probe-$v.log")
    if($LASTEXITCODE){throw "Probe build failed. Check probe-$v.log"}
    $bin=Join-Path $project "bin\Fixture\$v"
    $probe=Join-Path $bin 'NativeRegression.exe'
    Assert-Check ((Get-Item $probe).VersionInfo.FileVersion -in $v,"$v.0") "probe version $v"
    $script=Join-Path $work "test-$v.iss"
    & (Join-Path $repo 'Release\Write-PayloadChecks.ps1') -Publish $bin -Output (Join-Path $work 'payload-checks.iss')
    @"
#define AppVersion "$v"
#define PayloadChecks "payload-checks.iss"
[Setup]
AppId={{$guid}
AppName=$id
AppVersion=$v
VersionInfoVersion=$v
DefaultDirName={userpf}\$id
DefaultGroupName=$id
PrivilegesRequired=lowest
UsePreviousAppDir=no
UsePreviousGroup=no
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupMutex=$id-setup
CloseApplications=no
RestartApplications=no
OutputDir=.
OutputBaseFilename=test-$v
Compression=none
[Files]
Source: "$probe"; DestDir: "{app}"; DestName: "SingularityDesktop.exe"; Flags: ignoreversion
Source: "$bin\*.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "$bin\NativeRegression.*.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "$bin\NativeShaders\*.cso"; DestDir: "{app}\NativeShaders"; Flags: ignoreversion
Source: "$bin\WebWallpaper\edge-smooth.mp4"; DestDir: "{app}\WebWallpaper"; Flags: ignoreversion
Source: "$bin\WebWallpaper\edge-preview.jpg"; DestDir: "{app}\WebWallpaper"; Flags: ignoreversion
Source: "$bin\WebWallpaper\edge-star-mask.png"; DestDir: "{app}\WebWallpaper"; Flags: ignoreversion
[Icons]
Name: "{group}\$id"; Filename: "{app}\SingularityDesktop.exe"
$code
"@ | Set-Content -LiteralPath $script -Encoding utf8BOM
    & $ISCC /Q $script > (Join-Path $work "iscc-$v.log")
    if($LASTEXITCODE){throw "Fixture compiler failed for $v"}
}
$previous=Join-Path $work 'test-1.0.0.exe'
$candidate=Join-Path $work 'test-1.1.0.exe'
$uninstaller=Join-Path $app 'unins000.exe'
$deny=Join-Path $profileRoot 'deny.txt'
New-Item -ItemType Directory -Path $profileRoot | Out-Null
Set-Content -LiteralPath "$profileRoot\fixture.txt" $id
try {
    Invoke-SetupTest $previous 'install'
    Assert-Check ((Get-ItemProperty $key).InstallLocation.TrimEnd('\') -eq $app) 'isolated registration'
    Assert-Check (Test-Path "$startMenu\$id.lnk") 'Start menu shortcut'
    $cfg=Get-Content $settings -Raw | ConvertFrom-Json
    Assert-Check (!$cfg.StartAtSignIn) 'startup off'
    $cfg.Stars=4321
    $cfg | ConvertTo-Json -Depth 64 | Set-Content -LiteralPath $settings
    Start-Process -FilePath $exe -ArgumentList '--after-update-hidden' -WindowStyle Hidden
    Wait-Hidden 1
    $oldHash=(Get-FileHash $exe).Hash
    $lease=[IO.File]::Open((Join-Path $app 'NativeShaders\Scene.bg.cso'),'Open','Read','Read')
    try {
        Invoke-SetupTest $candidate 'locked-upgrade' $false
        Wait-Hidden 2
        Assert-Check ((Get-FileHash $exe).Hash -eq $oldHash -and (Get-ItemProperty $key).DisplayVersion -eq '1.0.0') 'failed upgrade resumed the original version'
    } finally {$lease.Dispose()}
    Invoke-SetupTest $candidate 'upgrade'
    Wait-Hidden 3
    Assert-Check ((Get-ProbeEvents) -match ' update$') 'hidden cooperative update'
    Assert-Check ((Get-ItemProperty $key).DisplayVersion -eq '1.1.0') 'registration upgraded'
    Assert-Check ((Get-FileHash $exe).Hash -eq (Get-FileHash $probe).Hash) 'upgraded app host hash'
    Assert-Check ((Get-Content $settings -Raw | ConvertFrom-Json).Stars -eq 4321) 'upgrade retained settings'
    Invoke-SetupTest $previous 'downgrade' $false
    Assert-Check ((Get-FileHash $exe).Hash -eq (Get-FileHash $probe).Hash) 'downgrade retained current app'
    Set-Content -LiteralPath $deny 'simulate recovery failure'
    Invoke-SetupTest $uninstaller 'blocked-removal' $false
    Assert-Check ((Test-Path $exe) -and (Test-Path $key) -and (Test-Path $uninstaller)) 'failed preflight kept app and uninstaller'
    Assert-Check ((Get-ProbeEvents) -match ' remove$') 'hidden cooperative removal'
    Remove-Item -LiteralPath $deny
    $core=Join-Path $app 'SingularityDesktop.dll'
    $lease=[IO.File]::Open($core,'Open','Read','Read')
    try {
        Invoke-SetupTest $uninstaller 'locked-core' $false
        Assert-Check ((Test-Path $exe) -and (Test-Path $key) -and !(Get-ProbeEvents | Where-Object {$_ -match ' cleanup$'})) 'locked core stopped removal before cleanup'
    } finally {$lease.Dispose()}
    Invoke-SetupTest $uninstaller 'uninstall'
    Assert-Check (!(Test-Path $key) -and !(Test-Path $exe) -and !(Test-Path $startMenu)) 'removed registration, executable and shortcuts'
    Invoke-SetupTest $candidate 'reinstall'
    Assert-Check ((Get-Content $settings -Raw | ConvertFrom-Json).Stars -eq 4321) 'reinstall retained preferences'
    Start-Process -FilePath $exe -ArgumentList '--after-update-hidden' -WindowStyle Hidden
    Wait-Hidden 4
    Invoke-SetupTest $uninstaller 'hidden-uninstall'
    Assert-Check (@(Get-ProbeEvents | Where-Object {$_ -match ' remove$'}).Count -eq 2) 'hidden shutdown acknowledged'
    for($i=0;$i -lt 40 -and (Test-Path $app);$i++){Start-Sleep -Milliseconds 250}
    Assert-Check (!(Test-Path $app) -and !(Test-Path $key) -and !(Test-Path $startMenu)) 'no application residue'
} finally {
    try {
        $quit=[Threading.EventWaitHandle]::OpenExisting("$id-quit")
        $null=$quit.Set()
        $quit.Dispose()
    } catch [Threading.WaitHandleCannotBeOpenedException] {}
    if(Test-Path "$profileRoot\events.log"){Copy-Item -LiteralPath "$profileRoot\events.log" -Destination $work}
    if(Test-Path $deny){Remove-Item -LiteralPath $deny}
    if((Test-Path $uninstaller) -and (Test-Path $key) -and
        (Get-ItemProperty $key).InstallLocation.TrimEnd('\') -eq $app){
        Invoke-SetupTest $uninstaller 'fixture-cleanup'
    }
    if(!(Test-Path $key) -and !(Test-Path $app)){
        foreach($relative in 'Settings\settings.json','Settings\settings.json.last-good','events.log','fixture.txt'){
            $file=Join-Path $profileRoot $relative
            if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}
        }
        foreach($dir in "$profileRoot\Settings",$profileRoot){
            if((Test-Path $dir) -and !(Get-ChildItem -LiteralPath $dir -Force)){[IO.Directory]::Delete($dir,$false)}
        }
    }
}
