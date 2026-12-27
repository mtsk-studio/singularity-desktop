[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$limit = 500
$files = git -C $root -c core.quotePath=false ls-files --cached
if ($LASTEXITCODE -or !$files) { throw 'Unable to enumerate tracked files.' }

$counts = foreach ($relative in $files) {
    $full = Join-Path $root $relative
    if ([IO.Path]::GetExtension($relative) -in
        '.bin','.cso','.ico','.jpg','.jpeg','.mp4','.png','.wav','.webm','.webp') { continue }
    $count = 0
    foreach ($line in [IO.File]::ReadLines($full)) { $count++ }
    [pscustomobject]@{ Lines = $count; Path = $relative }
}
$ordered = @($counts | Sort-Object Lines -Descending)
$violations = @($ordered | Where-Object Lines -ge $limit)
if ($violations.Count) {
    $violations | Format-Table -AutoSize | Out-Host
    throw "Keep each tracked text file below $limit lines by separating responsibilities."
}
Write-Host "Checked $($ordered.Count) tracked text files. Largest is $($ordered[0].Path) at $($ordered[0].Lines) lines."
