# Also invoked by Inno Setup for the loader and temporary uninstaller.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][string]$SignTool,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$Thumbprint,
    [Parameter(Mandatory)][string]$TimestampUrl,
    [string]$UninstallerCopy,
    [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
if (!$VerifyOnly) {
    & $SignTool sign /sha1 $Thumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $Path
    if ($LASTEXITCODE) { throw "Signing failed: $Path" }
}
& $SignTool verify /pa /all /v $Path
if ($LASTEXITCODE) { throw "Verification failed: $Path" }
$sig = Get-AuthenticodeSignature -LiteralPath $Path
if ($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or
    $sig.SignerCertificate.Thumbprint -ne $Thumbprint) {
    throw "Missing trusted timestamp or unexpected publisher: $Path"
}
if ($UninstallerCopy -and (Split-Path -Leaf $Path) -match '^uninst\.e(32|64)\.tmp$') {
    Copy-Item -LiteralPath $Path -Destination $UninstallerCopy
}
