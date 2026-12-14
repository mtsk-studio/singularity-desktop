# Windows PowerShell 5.1. Run ONLY from the read-only QA disc in the isolated QEMU guest.
$ErrorActionPreference='Stop'
$machine=Get-CimInstance Win32_ComputerSystem
$disc=Get-CimInstance Win32_LogicalDisk | Where-Object VolumeName -eq 'SINGULARITYQA'
if($machine.Manufacturer -ne 'QEMU' -or $machine.Model -ne 'SingularityQA' -or
   $env:COMPUTERNAME -ne 'SINGULARITYQA' -or $disc.DriveType -ne 5 -or
   $PSScriptRoot.TrimEnd('\') -ne $disc.DeviceID -or
   (Get-CimInstance Win32_NetworkAdapter -Filter 'PhysicalAdapter=True' | Where-Object NetEnabled)){
    throw 'Requires a dedicated offline SingularityQA test VM and a read-only QA CD.'
}
$port=New-Object System.IO.Ports.SerialPort 'COM1',115200,None,8,one
$port.WriteTimeout=10000
$port.Open()
$sessionTrial=Test-Path -LiteralPath "$PSScriptRoot\session.txt"
$standard=$sessionTrial -and $env:USERNAME -eq 'QAStandard'
$lab=if($standard){Join-Path $env:LOCALAPPDATA 'SingularityQA'}else{'C:\SingularityQA'}
$machineRoot=Join-Path $env:ProgramFiles 'Singularity Interactive Desktop'
$userRoot=Join-Path $env:LOCALAPPDATA 'Programs\Singularity Interactive Desktop'
$data=Join-Path $env:LOCALAPPDATA 'Singularity'
$cfg=Join-Path $data 'Settings\settings.json'
$setupKey='Software\Microsoft\Windows\CurrentVersion\Uninstall\{A78224D5-254D-467A-9E7E-FD9971564A09}_is1'
$serviceRoot=Join-Path $env:ProgramFiles 'Singularity Startup'
$service=Join-Path $serviceRoot 'SingularityStartup.exe'
$runKey='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$runName='SingularityInteractiveDesktop'
$autoKey='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce'
$stage=Join-Path $lab 'phase.txt'
function Write-Evidence([string]$message) {
    $text="$(Get-Date -Format HH:mm:ss) $message"
    $port.WriteLine($text)
    Add-Content -LiteralPath "$lab\events.log" -Value $text
}
function Assert-Test($condition,[string]$description) {
    if(!$condition){throw $description}
    Write-Evidence "PASS $description"
}
function Wait-State([scriptblock]$test,[string]$description,[int]$seconds=60) {
    $until=(Get-Date).AddSeconds($seconds)
    do{
        if(& $test){Write-Evidence "PASS $description";return}
        Start-Sleep -Milliseconds 500
    }while((Get-Date) -lt $until)
    throw "Timeout $description"
}
function Read-Settings {
    Get-Content -Raw -LiteralPath $cfg | ConvertFrom-Json
}
function Read-Startup {
    (Get-ItemProperty -LiteralPath $runKey -ErrorAction SilentlyContinue).$runName
}
function Invoke-Program([string]$path,[string]$arguments,[int]$timeout=900) {
    $p=Start-Process -FilePath $path -ArgumentList $arguments -PassThru -WindowStyle Hidden
    if(!$p.WaitForExit($timeout*1000)){throw "Timeout $path. No process terminated."}
    return $p.ExitCode
}
function Invoke-Install([string]$installer,[string]$flags,[string]$label) {
    Write-Evidence "Starting $label $flags"
    $log="$lab\$label.log"
    $code=Invoke-Program "$lab\$installer.exe" "/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART $flags /LOG=""$log"""
    if($code -ne 0){
        Get-Content $log -Tail 15 -ErrorAction SilentlyContinue | ForEach-Object {Write-Evidence $_}
        throw "$label failed with $code"
    }
    Write-Evidence "PASS $label installed"
}
function Test-Installed([string]$root,[string]$hive) {
    $record=Get-ItemProperty -LiteralPath "$hive\$setupKey"
    Assert-Test ($record.InstallLocation.TrimEnd('\') -eq $root -and
        $record.UninstallString.Trim('"') -eq "$root\unins000.exe" -and
        $record.DisplayVersion -eq $meta.version) "$hive scope, version and uninstaller"
    $manifest=Import-Csv "$PSScriptRoot\payload.csv"
    foreach($entry in $manifest){
        if((Get-FileHash -LiteralPath (Join-Path $root $entry.Name)).Hash -ne $entry.Hash){throw "Installed file mismatch $($entry.Name)"}
    }
    Write-Evidence "PASS $($manifest.Count) installed hashes"
    $helper=Join-Path $root 'SingularityStartupRemove.exe'
    if($root -eq $machineRoot){
        Assert-Test ((Get-FileHash -LiteralPath $helper).Hash -eq $meta.service) 'Protected service removal helper hash'
    }else{
        Assert-Test (!(Test-Path -LiteralPath $helper)) 'No service removal helper in user-writable installation'
    }
}
function Test-Service {
    $svc=Get-CimInstance Win32_Service -Filter "Name='SingularityStartup'"
    Assert-Test ($svc.State -eq 'Running' -and $svc.StartMode -eq 'Auto' -and
        $svc.PathName.Trim('"') -eq $service -and (Get-FileHash $service).Hash -eq $meta.service) 'Service path, hash, auto-start and running state'
    Assert-Test ((Invoke-Program $service '--status') -eq 0) 'Production service status check'
}
function Wait-App([string]$root) {
    Wait-State {
        $procs=Get-Process -Name SingularityDesktop -ErrorAction SilentlyContinue | Where-Object Path -eq "$root\SingularityDesktop.exe"
        if(!$procs){return $false}
        try{$ack=[Threading.EventWaitHandle]::OpenExisting('SingularityDesktop.RemoveRequest.v1');$ack.Dispose()}
        catch{return $false}
        return $true
    } 'Live production process registered for cooperative shutdown' 90
    Start-Sleep -Seconds 10
    $log=Join-Path $data 'Settings\activity.log'
    if(Test-Path $log){
        Get-Content $log -Tail 14 | ForEach-Object {Write-Evidence "App $_"}
    }
}
function Assert-Removed([string]$root,[string]$hive) {
    Wait-State {!(Test-Path $root) -and !(Test-Path "$hive\$setupKey") -and !(Get-Process SingularityDesktop -ErrorAction SilentlyContinue)} "No remaining $hive installation or running app"
    foreach($folder in 'Programs','CommonPrograms','DesktopDirectory','CommonDesktopDirectory'){
        $location=[Environment]::GetFolderPath($folder)
        if((Test-Path "$location\Singularity Interactive Desktop") -or (Test-Path "$location\Singularity Interactive Desktop.lnk")){throw "Shortcut remains in $folder"}
    }
    Assert-Test (!(Read-Startup)) 'No startup Run entry'
    $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    Assert-Test (!(Get-ScheduledTask | Where-Object TaskName -eq "$runName-$sid")) 'No startup task'
}
function Invoke-InteractiveRemoval([string]$root,[switch]$cancel,[switch]$withService) {
    $record=if($root -eq $machineRoot){Get-ItemProperty "HKLM:\$setupKey"}else{Get-ItemProperty "HKCU:\$setupKey"}
    $target=$record.UninstallString.Trim('"')
    Assert-Test ($target -eq "$root\unins000.exe") 'Using registered official uninstaller'
    $p=Start-Process -FilePath $target -ArgumentList "/NORESTART /LOG=""$lab\remove-$($cancel.IsPresent)-$($withService.IsPresent).log""" -PassThru
    $limit=(Get-Date).AddMinutes(4)
    $confirmed=$false
    $consented=$false
    $serviceChoice=$false
    $clicked=@{}
    while(!$p.HasExited -and (Get-Date) -lt $limit) {
        Start-Sleep -Milliseconds 450
        # Only operate on the guest's own Inno uninstaller dialogs.
        $roots=Get-Process -Name 'unins*','_unins*' -ErrorAction SilentlyContinue
        foreach($dialog in $roots) {
            $pidMatch=$dialog.Id
            $top=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$pidMatch)
            $windows=[System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children,$top)
            foreach($w in $windows) {
                try{
                    $desc=$w.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
                    $words=($desc | ForEach-Object {$_.Current.Name}) -join ' '
                    $key="$pidMatch-$($w.Current.NativeWindowHandle)-$words"
                    if($clicked[$key]){continue}
                    $answer=''
                    if($words -match 'Permanently remove Singularity settings'){
                        $answer=if($cancel){'Cancel'}else{'Yes'}
                        $consented=$true
                    }elseif($words -match 'Remove the shared high-priority startup service'){
                        $answer=if($withService){'Yes'}else{'No'}
                        $serviceChoice=$true
                    }elseif($words -match 'sure you want to completely remove Singularity'){
                        $answer='Yes'
                        $confirmed=$true
                    }elseif($words -match 'successfully removed|may need a restart|successfully uninstalled'){
                        $answer='OK'
                    }elseif($words -match 'not all|could not|failed|runtime error|cannot|cancelled|was not completely'){
                        throw "Unexpected removal error $words"
                    }
                    if(!$answer){continue}
                    foreach($button in $desc){
                        if($button.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button -and
                            $button.Current.Name.Replace('&','') -eq $answer){
                            Write-Evidence "Guest uninstaller $answer $($words.Substring(0,[Math]::Min(90,$words.Length)))"
                            $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                            $clicked[$key]=$true
                            break
                        }
                    }
                }catch [System.Windows.Automation.ElementNotAvailableException]{}
            }
        }
    }
    Assert-Test ($p.HasExited -and $confirmed -and $consented) 'Official confirmation and account-data prompt'
    if($withService -and !$cancel){Assert-Test $serviceChoice 'Service removal prompt confirmed'}
    if(!$cancel){Assert-Test ($p.ExitCode -eq 0) 'Uninstaller returned success'}
}
function Restart-Guest([string]$next){
    Set-Content -LiteralPath $stage -Value $next
    $command="powershell.exe -NoProfile -File ""$PSCommandPath"""
    New-ItemProperty -Path $autoKey -Name 'SingularityQATest' -Value $command -PropertyType String -Force | Out-Null
    Write-Evidence "REBOOT $next"
    $port.Close()
    & shutdown.exe /r /t 0
}
try {
    New-Item -ItemType Directory -Path $lab -Force | Out-Null
    $meta=Get-Content "$PSScriptRoot\hashes.json" -Raw | ConvertFrom-Json
    $phase=if(Test-Path $stage){(Get-Content $stage -Raw).Trim()}else{'baseline'}
    Write-Evidence "BEGIN $phase $([Environment]::OSVersion.Version) $env:USERNAME"
    if($standard) {
        Assert-Test (!([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) 'Standard user token'
        $exe="$machineRoot\SingularityDesktop.exe"
        if($phase -eq 'baseline'){
            Assert-Test (!(Test-Path $cfg) -and !(Read-Startup)) 'Machine install did not enroll another account'
            Assert-Test ((Invoke-Program $exe '--configure-startup-on') -eq 0) 'Standard user opted in'
            Assert-Test ((Read-Settings).StartAtSignIn -and (Read-Startup) -eq ('"'+$exe+'" --startup')) 'Isolated account registration'
            Set-Content -LiteralPath $stage -Value 'session'
            Write-Evidence 'READY second logon'
            $port.Close()
            & shutdown.exe /l
            return
        }
        Assert-Test ($phase -eq 'session') 'Repeat standard logon'
        Wait-App $machineRoot
        $svc=Get-CimInstance Win32_Service -Filter "Name='SingularityStartup'"
        $apps=@(Get-CimInstance Win32_Process -Filter "Name='SingularityDesktop.exe'" | Where-Object {
            $_.SessionId -eq (Get-Process -Id $PID).SessionId -and $_.CommandLine -like '* --startup'
        })
        Assert-Test ($apps.Count -eq 1 -and $apps[0].CommandLine -like '* --startup') 'Single startup instance in standard session'
        $owner=Invoke-CimMethod -InputObject $apps[0] -MethodName GetOwner
        Assert-Test ($owner.User -eq $env:USERNAME -and $svc.State -eq 'Running') 'Application runs as the signed-in user'
        Write-Evidence "Session app parent $($apps[0].ParentProcessId), service PID $($svc.ProcessId)"
        # The service reports through the classic event API without a
        # registered provider manifest. Require direct parentage as evidence.
        Assert-Test ($svc.ProcessId -gt 0 -and $apps[0].ParentProcessId -eq $svc.ProcessId) 'Service launched into a standard account'
        Write-Evidence 'PASS SESSION'
        return
    }
    Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
    Assert-Test (([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) 'Guest administrator'
    if($phase -eq 'baseline') {
        # Freeze a clean guest at a normal shutdown before touching any installer.
        # Each trial boots its own copy-on-write overlay over this same disk.
        Set-Content -LiteralPath $stage -Value 'clean'
        $command="powershell.exe -NoProfile -File ""$PSCommandPath"""
        New-ItemProperty -Path $autoKey -Name 'SingularityQATest' -Value $command -PropertyType String -Force | Out-Null
        Write-Evidence 'READY clean guest'
        $port.Close()
        & shutdown.exe /s /t 0
        return
    }
    if($phase -eq 'clean') {
        foreach($path in $machineRoot,$userRoot,$serviceRoot,$data,"HKLM:\$setupKey","HKCU:\$setupKey"){
            if(Test-Path -LiteralPath $path){throw "Existing application data $path"}
        }
        if(Get-Service SingularityStartup -ErrorAction SilentlyContinue){throw 'Service already exists'}
        foreach($name in 'previous','candidate','webview64'){
            Copy-Item -LiteralPath "$PSScriptRoot\$name.exe" -Destination "$lab\$name.exe"
            $hash=(Get-FileHash -LiteralPath "$lab\$name.exe").Hash
            Assert-Test ($hash -eq $meta.$name) "$name SHA256 $hash"
        }
        $wv='HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
        if(!(Get-ItemProperty -LiteralPath $wv -ErrorAction SilentlyContinue).pv){
            $code=Invoke-Program "$lab\webview64.exe" '/silent /install'
            Write-Evidence "WebView runtime setup exit $code"
            Wait-State {(Get-ItemProperty -LiteralPath $wv -ErrorAction SilentlyContinue).pv} 'WebView2 installed'
        }
        $webVersion=(Get-ItemProperty -LiteralPath $wv).pv
        if($sessionTrial){
            # This separate overlay is discarded after the test. Its offline
            # account is local to the guest. Never use an existing credential.
            Invoke-Install 'candidate' '/ALLUSERS /STARTUP=on' 'session-install'
            Test-Installed $machineRoot 'HKLM:'
            Test-Service
            $name='QAStandard'
            $pw='Qa7!'+[Guid]::NewGuid().ToString('N')
            $newUser=New-LocalUser -Name $name -Password (ConvertTo-SecureString $pw -AsPlainText -Force)
            $users=Get-LocalGroup -SID 'S-1-5-32-545'
            if(!(Get-LocalGroupMember $users | Where-Object SID -eq $newUser.SID)){Add-LocalGroupMember $users -Member $newUser}
            $key='HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
            foreach($item in @{DefaultUserName=$name;DefaultPassword=$pw;DefaultDomainName=$env:COMPUTERNAME;AutoAdminLogon='1'}.GetEnumerator()){
                New-ItemProperty -Path $key -Name $item.Key -Value $item.Value -PropertyType String -Force | Out-Null
            }
            New-ItemProperty -Path $key -Name AutoLogonCount -Value 2 -PropertyType DWord -Force | Out-Null
            $command="powershell.exe -NoProfile -File ""$PSCommandPath"""
            New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name 'SingularityQASession' -Value $command -PropertyType String -Force | Out-Null
            Write-Evidence 'REBOOT standard logon'
            $port.Close()
            & shutdown.exe /r /t 0
            return
        }
        Invoke-Install 'previous' '/STARTUP=off' 'public-1.0.0'
        Assert-Test ((Get-Item "$userRoot\SingularityDesktop.exe").VersionInfo.ProductVersion -like '1.0.0*') 'Public 1.0.0 installed'
        if(!(Test-Path $cfg)){[void](Invoke-Program "$userRoot\SingularityDesktop.exe" '--configure-startup-off' 50)}
        $settings=Read-Settings
        $settings.Stars=4321
        [IO.File]::WriteAllText($cfg,($settings|ConvertTo-Json -Depth 64))
        Invoke-Install 'candidate' '/CURRENTUSER /STARTUP=off' 'production-upgrade'
        Test-Installed $userRoot 'HKCU:'
        Assert-Test ((Read-Settings).Stars -eq 4321 -and !(Read-Settings).StartAtSignIn) 'Upgrade retained custom setting with startup off'
        Assert-Test ((Invoke-Program "$userRoot\unins000.exe" "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=$lab\keep.log") -eq 0) 'Silent per-user uninstall'
        Assert-Removed $userRoot 'HKCU:'
        Assert-Test ((Read-Settings).Stars -eq 4321) 'Silent uninstall retained settings'
        Invoke-Install 'candidate' '/ALLUSERS /STARTUP=on' 'all-users'
        Test-Installed $machineRoot 'HKLM:'
        Test-Service
        Assert-Test ((Read-Settings).Stars -eq 4321 -and (Read-Settings).StartAtSignIn) 'Migration preserved preferences and enabled startup'
        Assert-Test ((Read-Startup) -eq ('"'+$machineRoot+'\SingularityDesktop.exe" --startup')) 'Startup path in Program Files'
        Set-Content "$lab\webversion.txt" $webVersion
        Restart-Guest 'installed'
        return
    }
    if($phase -eq 'installed') {
        Wait-State {(Get-Service SingularityStartup -ErrorAction SilentlyContinue).Status -eq 'Running'} 'Service running after boot'
        Test-Service
        Wait-App $machineRoot
        Assert-Test (Get-CimInstance Win32_Process -Filter "Name='SingularityDesktop.exe'" | Where-Object CommandLine -like '* --startup') 'Automatic startup without manual launch'
        $previousPids=@(Get-Process SingularityDesktop | Select-Object -ExpandProperty Id)
        Invoke-Install 'candidate' '/ALLUSERS /STARTUP=on' 'machine-repair'
        Test-Installed $machineRoot 'HKLM:'
        Test-Service
        Wait-App $machineRoot
        # The recovery guard can run from the same EXE. Identify only the
        # settings/tray process resumed by this installer.
        $running=@(Get-CimInstance Win32_Process -Filter "Name='SingularityDesktop.exe'" | Where-Object {
            $_.ExecutablePath -eq "$machineRoot\SingularityDesktop.exe" -and
            $_.CommandLine -match ' --after-update(-hidden)?$'
        } | Select-Object -ExpandProperty ProcessId)
        Assert-Test ($running.Count -eq 1 -and $running[0] -notin $previousPids) 'In-place machine repair restarted the app'
        Assert-Test ((Read-Settings).Stars -eq 4321) 'Repair preserved the customized star count'
        Invoke-InteractiveRemoval $machineRoot -cancel
        Assert-Test (@(Get-Process SingularityDesktop -ErrorAction SilentlyContinue | Where-Object {$running -contains $_.Id}).Count -gt 0 -and (Test-Path $cfg)) 'Cancellation kept the running app and settings'
        Test-Service
        Invoke-InteractiveRemoval $machineRoot -withService
        Assert-Removed $machineRoot 'HKLM:'
        Assert-Test (!(Test-Path $data)) 'Account settings and caches removed with consent'
        Assert-Test (!(Get-Service SingularityStartup -ErrorAction SilentlyContinue)) 'Service unregistered'
        Write-Evidence "Service directory pending restart $(Test-Path $serviceRoot)"
        Restart-Guest 'removed'
        return
    }
    if($phase -ne 'removed'){throw "Unknown phase $phase"}
    Assert-Removed $machineRoot 'HKLM:'
    Assert-Removed $userRoot 'HKCU:'
    Assert-Test (!(Test-Path $data)) 'Account data absent after restart'
    Assert-Test (!(Test-Path $serviceRoot)) 'Service directory absent after restart'
    Assert-Test (!(Get-Service SingularityStartup -ErrorAction SilentlyContinue)) 'Service absent after restart'
    Assert-Test (!(Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\SingularityStartup')) 'Service registry key absent after restart'
    Assert-Test (!(Get-ChildItem -Path $env:TEMP -Filter 'Singularity-Update-*' -ErrorAction SilentlyContinue)) 'No temporary update installers'
    Assert-Test ((Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}').pv -eq (Get-Content "$lab\webversion.txt")) 'Shared WebView2 runtime retained'
    Write-Evidence 'PASS COMPLETE'
    $port.Close()
    & shutdown.exe /s /t 0
}catch {
    Write-Evidence "FAIL $($_.Exception.Message) $($_.ScriptStackTrace)"
    Get-Content -LiteralPath "$data\Settings\activity.log" -Tail 16 -ErrorAction SilentlyContinue | ForEach-Object {Write-Evidence "App $_"}
    Get-ChildItem -Path $lab -File -Filter '*.log' | Where-Object Name -ne 'events.log' | Sort-Object LastWriteTime -Descending | Select-Object -First 2 | ForEach-Object {Get-Content $_.FullName -Tail 16 | ForEach-Object {Write-Evidence $_}}
}finally{
    if($port.IsOpen){$port.Close()}
}
