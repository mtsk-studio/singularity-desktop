# Sample Windows GPU engine counters for the detached production renderer.
# The process simulates battery policy. Device discharge requires physical battery power.
[CmdletBinding()]
param([ValidateSet('video','edge','top')][string[]]$Modes=@('edge','top','video'))
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root 'dist/verification'
New-Item -Type Directory -Force $out | Out-Null
$project=Join-Path $root 'RegressionTests/NativeRegression'
dotnet build $project -c Release --nologo -warnaserror
if ($LASTEXITCODE) { throw 'Benchmark build failed' }
$exe=Join-Path $project 'bin/Release/net10.0-windows/NativeRegression.exe'
foreach ($mode in $Modes){
    $log=Join-Path $out "power-$mode.log"
    $process=Start-Process -FilePath $exe -ArgumentList '--desktop-benchmark',$mode,'--power-test' -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError (Join-Path $out "power-$mode-errors.log") -PassThru
    $idFilter="pid_$($process.Id)_*"
    $rows=[Collections.Generic.List[object]]::new()
    $pattern='\GPU Engine(*)\Utilization Percentage'
    # PDH expands the set of engines when the query opens. Wait for device creation.
    $deadline=[datetime]::UtcNow.AddSeconds(65)
    while (!$process.HasExited -and [datetime]::UtcNow -lt $deadline) {
        if (Select-String -Path $log -SimpleMatch 'live media initialization complete' -Quiet) { break }
        Start-Sleep -Milliseconds 200
    }
    Get-Counter $pattern -SampleInterval 1 -MaxSamples 110 -ErrorAction SilentlyContinue | ForEach-Object {
        if (!$process.HasExited){
            $at=([DateTimeOffset]$_.Timestamp).ToUnixTimeMilliseconds()
            $engine=@{}
            foreach ($v in $_.CounterSamples){
                if ($v.InstanceName -like $idFilter -and $v.Status -in 0,1) {
                    $name=($v.InstanceName -split '_engtype_')[-1]
                    $engine[$name]=[math]::Max([double]$engine[$name],[double]$v.CookedValue)
                }
            }
            if ($engine.ContainsKey('3d')){
                $rows.Add([pscustomobject]@{At=$at;Gpu3D=$engine['3d'];Decode=$engine['videodecode'];Copy=$engine['copy']})
            }
        }
        if ($process.HasExited) { 'done' }
    } | Select-Object -First 1 | Out-Null
    $process.WaitForExit()
    if ($process.ExitCode) {throw "Failed $mode. Check $out"}
    $rows | Export-Csv -LiteralPath (Join-Path $out "power-$mode.csv")
    if (!$rows.Count) { throw "GPU counters unavailable for $mode" }
    foreach ($line in Get-Content $log) {
        if ($line -match 'stage=(\w+) pid=\d+ from=(\d+) to=(\d+)'){
            $stage=$Matches[1]; $from=[long]$Matches[2]+1000; $to=[long]$Matches[3]
            $part=@($rows | Where-Object { $_.At -ge $from -and $_.At -le $to })
            $line
            if (!$part.Count){ Write-Warning "No valid 3D counters for $mode $stage"; continue }
            $average=($part | Measure-Object Gpu3D -Average).Average
            $decode=if($null -ne $part[0].Decode){ ($part | Measure-Object Decode -Average).Average }else{'unavailable'}
            "$mode $stage n=$($part.Count) 3D=$average decode=$decode"
        }
    }
}
