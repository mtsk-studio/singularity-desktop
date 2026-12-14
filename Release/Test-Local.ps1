[CmdletBinding()]
param([switch]$Gpu,[switch]$Publish)
$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    ./Release/Test-Distribution.ps1
    node --test RegressionTests/media-recovery.test.cjs RegressionTests/distribution.test.cjs
    if ($LASTEXITCODE) { throw 'Media tests failed.' }
    dotnet run --project RegressionTests/NativeRegression -c Release
    if ($LASTEXITCODE) { throw 'Managed regression tests failed.' }
    if ($Gpu) { ./NativeGpuVideo/Verify-NativeRenderer.ps1 }
    if ($Publish) { ./Release/Build-Local.ps1 -PublishOnly }
} finally {
    Pop-Location
}
