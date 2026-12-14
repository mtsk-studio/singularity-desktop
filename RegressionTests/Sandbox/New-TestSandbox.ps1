[CmdletBinding()]
param(
    [string]$Previous,
    [string]$Candidate='dist/Singularity-Setup.exe',
    [string]$Publish='publish'
)
$ErrorActionPreference='Stop'
$root=Join-Path $env:TEMP ('SingularitySandbox-'+[guid]::NewGuid().ToString('N'))
$packages=Join-Path $root 'input'
$results=Join-Path $root 'results'
New-Item -ItemType Directory $packages,$results | Out-Null
if ($Previous) { Copy-Item -LiteralPath $Previous -Destination (Join-Path $packages 'Previous.exe') }
Copy-Item -LiteralPath $Candidate -Destination (Join-Path $packages 'Candidate.exe')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Lifecycle.cmd') -Destination $packages
$base=(Resolve-Path $Publish).Path.TrimEnd('\')
Get-ChildItem -LiteralPath $base -Recurse -File | ForEach-Object {
    [pscustomobject]@{Name=$_.FullName.Substring($base.Length+1);Hash=(Get-FileHash -LiteralPath $_.FullName).Hash}
} | Export-Csv (Join-Path $packages 'payload.csv') -Encoding utf8BOM
$wsb=Join-Path $root 'Lifecycle.wsb'
@"
<Configuration>
  <MemoryInMB>2048</MemoryInMB>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <MappedFolders>
    <MappedFolder><HostFolder>$([Security.SecurityElement]::Escape($packages))</HostFolder><SandboxFolder>C:\SingularityInput</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
    <MappedFolder><HostFolder>$([Security.SecurityElement]::Escape($results))</HostFolder><SandboxFolder>C:\SingularityResults</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder>
  </MappedFolders>
  <LogonCommand><Command>C:\Windows\System32\cmd.exe /d /c C:\SingularityInput\Lifecycle.cmd &gt; C:\SingularityResults\console.txt 2&gt;&amp;1</Command></LogonCommand>
</Configuration>
"@ | Set-Content -LiteralPath $wsb -Encoding utf8
$wsb
