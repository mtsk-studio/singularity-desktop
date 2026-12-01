[CmdletBinding()]
param([switch]$InstallerOnly)
$ErrorActionPreference='Stop'
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if(!(Test-Path $vswhere)){throw 'Visual Studio Build Tools are required.'}
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'MSVC x64 build tools are required.'}
$vc=Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
Push-Location $PSScriptRoot
try{
 $base='call "'+$vc+'" && '
 $flags='/nologo /std:c++17 /O2 /MT /W4 /WX /DUNICODE /D_UNICODE /EHsc /guard:cf '
 $link='/link /DYNAMICBASE /NXCOMPAT /HIGHENTROPYVA /guard:cf'
 if(!$InstallerOnly){
  & cmd.exe /d /c ($base+'cl '+$flags+'/FoStartupService.obj /FeSingularityStartup.exe StartupService.cpp '+$link)
  if($LASTEXITCODE){throw 'Native service build failed.'}
 }
 & .\SingularityStartup.exe --self-test
 if($LASTEXITCODE){throw 'Token policy self-test failed.'}
 & cmd.exe /d /c ($base+'rc /nologo /fo StartupSetup.res StartupSetup.rc && cl '+$flags+'/FoStartupSetup.obj /FeSingularityStartupSetup.exe StartupService.cpp StartupSetup.res '+$link)
 if($LASTEXITCODE){throw 'Embedded startup installer build failed.'}
 Get-FileHash .\SingularityStartup.exe,.\SingularityStartupSetup.exe -Algorithm SHA256
}finally{Pop-Location}
