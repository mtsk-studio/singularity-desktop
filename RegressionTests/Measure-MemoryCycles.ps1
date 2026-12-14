#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string[]]$Log)
$ErrorActionPreference='Stop'
foreach($path in $Log){
    $lines=Get-Content -LiteralPath $path
    $header='cycle,stage,workers,elapsed_s,resident_mib,commit_mib,managed_mib,allocated_mib,gen2,handles'
    if($lines -notcontains $header){throw "Missing memory sample header in $path"}
    $rows=@($lines | Where-Object {$_ -match '^\d+,'} | ConvertFrom-Csv -Header ($header.Split(',')))
    $passes=@($lines | Where-Object {$_ -match '^PASS stage='})
    if($rows.Count -ne 340 -or $passes.Count -ne 17){throw "Incomplete cycle log in $path"}
    for($i=0;$i -lt 17;$i++){
        $cycle=[int][Math]::Ceiling($i/2)
        $stage=if(!$i){'playing'}elseif($i%2){'battery'}else{'resumed'}
        $batch=$rows[($i*20)..($i*20+19)]
        if($passes[$i] -notlike "PASS stage=$stage *" -or
           @($batch | Where-Object {[int]$_.cycle -ne $cycle -or $_.stage -ne $stage}).Count){
            throw "Stage mismatch at cycle $cycle in $path"
        }
        $resident=$batch | ForEach-Object {[double]$_.resident_mib} | Measure-Object -Average -Maximum
        [pscustomobject]@{
            Log=Split-Path $path -Leaf
            Cycle=$cycle
            Stage=$stage
            Workers=[int]$batch[0].workers
            MeanMiB=[Math]::Round($resident.Average,2)
            PeakMiB=$resident.Maximum
            EndMiB=[double]$batch[-1].resident_mib
            EndHandles=[int]$batch[-1].handles
            PeakManagedMiB=($batch | ForEach-Object {[double]$_.managed_mib} | Measure-Object -Maximum).Maximum
        }
    }
}
