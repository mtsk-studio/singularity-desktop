param([string]$Fxc,[switch]$SkipVideo,[switch]$ShadersOnly)
$ErrorActionPreference='Stop'
if(!$Fxc){
 $sdk=Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
 $Fxc=Get-ChildItem $sdk -Filter fxc.exe -Recurse -File -ErrorAction SilentlyContinue | Where-Object DirectoryName -like '*\x64' | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if(!$Fxc -or !(Test-Path $Fxc)){throw 'Windows SDK x64 fxc.exe not found.'}
$shaders=Join-Path $PSScriptRoot 'Shaders'
$stages=@(
 @('Gravity','vs_5_0','VSMain','Gravity.vs.cso'),@('Gravity','ps_5_0','PSMain','Gravity.ps.cso'),
 @('Scene','vs_5_0','VSMain','Scene.vs.cso'),@('Scene','ps_5_0','PSBackground','Scene.bg.cso'),@('Scene','ps_5_0','PSHole','Scene.hole.cso'),
 @('Rocks','vs_5_0','VSMain','Rocks.vs.cso'),@('Rocks','ps_5_0','PSMain','Rocks.ps.cso'),
 @('Effects','vs_5_0','VSMain','Effects.vs.cso'),@('Effects','ps_5_0','PSMain','Effects.ps.cso'),
 @('CinematicDisc','vs_5_0','VSMain','CinematicDisc.vs.cso'),@('CinematicDisc','ps_5_0','PSMain','CinematicDisc.ps.cso'),
 @('CinematicDisc','vs_5_0','VSDepth','VoidDepth.vs.cso'),@('CinematicDisc','ps_5_0','PSDepth','VoidDepth.ps.cso'),
 @('Rupture','vs_5_0','VSMain','Rupture.vs.cso'),@('Rupture','ps_5_0','PSMain','Rupture.ps.cso'),
 @('Copy','vs_5_0','VSMain','Copy.vs.cso'),@('Copy','ps_5_0','PSMain','Copy.ps.cso'),
 @('Scene','ps_5_0','PSBlurX','Scene.blurx.cso'),@('Scene','ps_5_0','PSBlurY','Scene.blury.cso'),@('Scene','ps_5_0','PSDetail','Scene.detail.cso'),
 @('DevourMatter','vs_5_0','VSMain','DevourMatter.vs.cso'),@('DevourMatter','ps_5_0','PSMain','DevourMatter.ps.cso')
)
foreach($stage in $stages){
 & $Fxc /nologo /WX /O3 /T $stage[1] /E $stage[2] /Fo (Join-Path $shaders $stage[3]) (Join-Path $shaders ($stage[0]+'.hlsl'))
 if($LASTEXITCODE){throw ('Shader compile failed: '+$stage[0]+' '+$stage[2])}
}
if($ShadersOnly){return}
dotnet build (Join-Path $PSScriptRoot 'NativeGpuVideo.csproj') -c Release --nologo -warnaserror
if($LASTEXITCODE){throw 'Native prototype build failed.'}
$dll=Join-Path $PSScriptRoot 'bin\Release\net10.0-windows\NativeGpuVideo.dll'
$assets=Join-Path (Split-Path $PSScriptRoot -Parent) 'SingularityDesktop\WebWallpaper'
$tmp=Join-Path $env:TEMP ('Singularity-NativeChecks-'+[guid]::NewGuid())
New-Item -ItemType Directory $tmp|Out-Null
try{
 foreach($case in @(@('reference-stars.cjs','--star-test'),@('reference-space-assets.cjs','--space-asset-test'))){
  $target=Join-Path $tmp $case[1].TrimStart('-');New-Item -ItemType Directory $target|Out-Null
  node (Join-Path $PSScriptRoot $case[0]) $target
  if($LASTEXITCODE){throw ('Reference failed: '+$case[0])}
  dotnet $dll $case[1] $target
  if($LASTEXITCODE){throw ('Native comparison failed: '+$case[1])}
 }
 $rock=Join-Path $tmp 'rock.json'
 node (Join-Path $PSScriptRoot 'reference-rock-field.cjs') $rock
 if($LASTEXITCODE){throw 'Rock reference generation failed'}
 dotnet $dll --rock-test $rock
 if($LASTEXITCODE){throw 'Rock comparison failed'}
 $icons=Join-Path $tmp 'icons.json'
 node (Join-Path $PSScriptRoot 'reference-icon-paths.cjs') $icons
 if($LASTEXITCODE){throw 'Icon reference generation failed'}
 dotnet $dll --icon-test $icons
 if($LASTEXITCODE){throw 'Icon path comparison failed'}
 dotnet $dll --environment-test $shaders $assets
 if($LASTEXITCODE){throw 'Independent environment layer checks failed.'}
 foreach($case in '--gravity-test','--matter-test','--effects-test','--cinematic-test'){
  dotnet $dll $case $shaders
  if($LASTEXITCODE){throw ('GPU test failed: '+$case)}
 }
 foreach($size in 2160,4320,8640){
  dotnet $dll --tiled-test $shaders $size
  if($LASTEXITCODE){throw ('Tiled shader test failed: '+$size)}
 }
 if(!$SkipVideo){
  foreach($clip in 'edge-half.mp4','top-half.mp4'){
   dotnet $dll (Join-Path $assets $clip) --scene $shaders --benchmark
   if($LASTEXITCODE){throw ('Scene video test failed: '+$clip)}
  }
 }
}finally{Remove-Item $tmp -Recurse -Force}