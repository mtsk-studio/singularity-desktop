# Sample a running desktop session without restarting it or changing user settings.
[CmdletBinding()]
param(
    [int]$ProcessId,
    [ValidateRange(2,86400)][int]$Seconds=60,
    [ValidateRange(1,60)][int]$Interval=2,
    [string]$Csv
)
$ErrorActionPreference='Stop'
if (!$ProcessId) {
    $apps=@(Get-Process -Name SingularityDesktop -ErrorAction SilentlyContinue | Where-Object MainWindowTitle -NotLike '*guard*')
    if ($apps.Count -ne 1) { throw 'Specify -ProcessId for the running desktop app (exclude recovery helpers).' }
    $ProcessId=$apps[0].Id
}
$root=Get-Process -Id $ProcessId
$started=$root.StartTime
$clock=[Diagnostics.Stopwatch]::StartNew()
$rows = do {
    $current=Get-Process -Id $ProcessId
    if ($current.StartTime -ne $started) { throw 'Process restarted during sampling.' }
    $tree=Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,CreationDate
    $members=@{ $ProcessId=$started }
    do {
        $before=$members.Count
        foreach($child in $tree){
            $parent=[int]$child.ParentProcessId
            if($members.ContainsKey($parent) -and $child.CreationDate -ge $members[$parent]){
                $members[[int]$child.ProcessId]=$child.CreationDate
            }
        }
    } while($members.Count -gt $before)
    $samples=@(Get-CimInstance Win32_PerfFormattedData_PerfProc_Process | Where-Object { $members.ContainsKey([int]$_.IDProcess) })
    if($ProcessId -notin $samples.IDProcess){throw 'Process counters unavailable.'}
    $private=0L; $working=0L; $cpu=0.0
    foreach($entry in $samples){
        $private+=$entry.WorkingSetPrivate
        $working+=$entry.WorkingSet
        $cpu+=$entry.PercentProcessorTime
    }
    [pscustomobject]@{
        Seconds=[math]::Round($clock.Elapsed.TotalSeconds,2)
        Processes=$samples.Count
        PrivateResidentMiB=[math]::Round($private/1MB,2)
        SummedWorkingMiB=[math]::Round($working/1MB,2)
        CpuPercentOfOneCore=$cpu
    }
    if($clock.Elapsed.TotalSeconds -ge $Seconds){break}
    Start-Sleep -Seconds $Interval
} while($true)
if($Csv){$rows | Export-Csv -LiteralPath $Csv}
$rows | Measure-Object PrivateResidentMiB,SummedWorkingMiB,CpuPercentOfOneCore -Average -Minimum -Maximum
