# Manual integration test for a disposable GitHub-hosted VM only.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:ISOLATION -ne 'github-hosted' -or
    $env:RUNNER_OS -ne 'Windows' -or $env:GITHUB_EVENT_NAME -ne 'workflow_dispatch' -or
    $env:BUILD_SHA -notmatch '^[a-f0-9]{40}$') {
    throw 'Use the Installed Windows smoke test workflow on a fresh hosted VM.'
}

$dir = "$env:LOCALAPPDATA\Programs\Singularity Interactive Desktop"
$exe = "$dir\SingularityDesktop.exe"
$profileDir = "$env:LOCALAPPDATA\Singularity"
$settings = "$profileDir\Settings\settings.json"
$activity = "$profileDir\Settings\activity.log"
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A78224D5-254D-467A-9E7E-FD9971564A09}_is1'
$menu = [Environment]::GetFolderPath('Programs') + '\Singularity Interactive Desktop'
$shortcut = "$menu\Singularity Interactive Desktop.lnk"
$setup = "$env:RUNNER_TEMP\candidate\Singularity-Setup.exe"
$old = "$env:RUNNER_TEMP\baseline.exe"
$hashes = @{
    '1.2.0' = '917BAE2D4FA0BB187AF6FA16619A6118B2C3384378B7F065D411772EA92D3ED5'
    '1.2.1' = '87712A0CA54B979EE8E7BE4B46E5716D383B7ED1F53302A6393270FB843FF01D'
}
foreach ($path in $dir, $profileDir, $key, $menu) {
    if (Test-Path $path) { throw 'Expected a clean runner profile.' }
}
if (Get-Process SingularityDesktop -ErrorAction SilentlyContinue) { throw 'App already running' }
$hash = (Get-FileHash $setup).Hash
if ((Get-Content "$env:RUNNER_TEMP\candidate\SHA256SUMS.txt" -Raw).Trim() -ne "$hash  Singularity-Setup.exe") {
    throw 'Invalid build checksum'
}
if ($env:BASELINE -ne 'clean' -and (Get-FileHash $old).Hash -ne $hashes[$env:BASELINE]) {
    throw 'Public installer checksum mismatch'
}
Write-Host "Verified installer hashes. Candidate $hash"
Write-Host "Windows $([Environment]::OSVersion.Version) session $((Get-Process -Id $PID).SessionId)"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
. "$PSScriptRoot\InstalledWindows.UI.ps1"
. "$PSScriptRoot\InstalledWindows.Capture.ps1"
. "$PSScriptRoot\InstalledWindows.Grid.ps1"
. "$PSScriptRoot\InstalledWindows.Desktop.ps1"
if ($env:BASELINE -in 'clean','1.2.1') {
    try {
        & "$PSScriptRoot\InstalledWindows.Audio.ps1"
    } catch {
        # Keep collecting lifecycle and motion results. The separate audio gate must fail.
        Write-Warning $_.Exception.Message
        "Audio setup failed: $($_.Exception.Message)" | Add-Content "$env:RUNNER_TEMP\audio-failure.txt"
    }
}
$originalWallpaper = Initialize-TestBackground
$fixture = "$profileDir\keep.txt"

function Wait-ForCondition($description, [scriptblock]$condition) {
    $limit = (Get-Date).AddSeconds(45)
    do {
        if (& $condition) { Write-Host "PASS $description"; return }
        Start-Sleep -Milliseconds 400
    } while ((Get-Date) -lt $limit)
    throw "Timeout waiting for $description"
}

function Invoke-Maintenance($file, $stage, $options = '') {
    $log = "$env:RUNNER_TEMP\$stage.log"
    $argsLine = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=""$log"" $options"
    $process = Start-Process $file -ArgumentList $argsLine -PassThru
    if (!$process.WaitForExit(210000)) { throw "$stage timed out" }
    $code = $process.ExitCode
    Write-Host "$stage exit $code"
    if ($stage -eq 'downgrade') {
        if (!$code -or !(Select-String -Path $log -SimpleMatch 'Downgrades are blocked')) {
            throw 'Expected a downgrade refusal'
        }
    } elseif ($code -ne 0) {
        Get-Content $log -Tail 15
        throw "$stage failed"
    }
    if ($stage -in 'upgrade','remove' -and
        !(Select-String -Path $log -SimpleMatch 'Previous Singularity process exited normally.')) {
        throw "Missing graceful shutdown during $stage"
    }
}

function Confirm-Install($version) {
    $product = (Get-Item $exe).VersionInfo.ProductVersion.Trim()
    Write-Host "Installed $product"
    if ($product.Split('+')[0] -ne $version -or (Get-ItemProperty $key).DisplayVersion -ne $version -or
        !(Test-Path $shortcut) -or !(Test-Path "$dir\unins000.exe")) { throw 'Installation incomplete' }
}

function Get-SettingsWindow {
    $filter = New-Object Windows.Automation.PropertyCondition(
        [Windows.Automation.AutomationElement]::NameProperty, 'Singularity | Desktop Settings')
    $window = [Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [Windows.Automation.TreeScope]::Children, $filter)
    if ($window -and (Get-Process -Id $window.Current.ProcessId).Path -eq $exe) { return $window }
}

function Invoke-AppButton($caption) {
    $window = Get-SettingsWindow
    $filter = New-Object Windows.Automation.PropertyCondition(
        [Windows.Automation.AutomationElement]::NameProperty, $caption)
    $button = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $filter)
    if (!$button -or !$button.Current.IsEnabled) { throw "Missing enabled button $caption" }
    $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Write-Host "Invoked $caption"
    Start-Sleep -Milliseconds 550
}

function Confirm-View($expected) {
    Wait-ForCondition "saved $expected view" {
        if (Test-Path $settings) { (Get-Content $settings -Raw | ConvertFrom-Json).Style -eq $expected }
    }
}

function Test-Window($initial, $next) {
    Wait-ForCondition 'installed settings window' { Get-SettingsWindow }
    $appId = (Get-SettingsWindow).Current.ProcessId
    Start-Sleep -Seconds 6
    if (!(Get-Process -Id $appId).Responding) { throw 'Settings unresponsive' }
    $installedLayers = [DesktopProbe]::Layers($false)
    Write-Host "Installed desktop layers $installedLayers"
    if ($installedLayers -like 'Raised=True *SHELLDLL_DefView *' -and
        $installedLayers -notlike '*WorkerW visible=True*') {
        throw 'Missing Explorer wallpaper worker on the raised desktop'
    }
    Test-WallpaperMotion $initial
    Test-SettingsSections
    Invoke-AppButton 'Appearance'
    if ($initial -eq 'top') { Confirm-View $initial }
    Invoke-AppButton "$next View"
    Confirm-View $next
    Invoke-AppButton 'Appearance'
    Start-Sleep -Seconds 2
    Test-WallpaperMotion $next
    if ($env:BASELINE -in 'clean', '1.2.1') {
        $bothViews = {
            Test-ExplorerCapture $next
            Invoke-AppButton 'Appearance'
            $caption = if ($initial -eq 'edge') { 'Edge View' } else { 'Top View' }
            Invoke-AppButton $caption
            Confirm-View $initial
            Invoke-AppButton 'Appearance'
            Test-ExplorerCapture $initial
        }
        Test-GridCapture $initial $bothViews
        Invoke-AppButton 'Appearance'
        Invoke-AppButton "$next View"
        Confirm-View $next
        Invoke-AppButton 'Appearance'
    }
    Invoke-AppButton 'Deactivate'
    Invoke-AppButton 'Activate'
    Start-Sleep -Seconds 4
    if (!(Get-Process -Id $appId).Responding) { throw 'App stopped responding' }
    Write-Host "PASS settings interaction and activation, PID $appId"
    return $appId
}

function Confirm-Payload {
    $assets = (Get-Content "$PSScriptRoot\asset-provenance.json" -Raw | ConvertFrom-Json).assets
    $runtime = $assets | Where-Object {
        $_.path -like 'SingularityDesktop/WebWallpaper/*' -and $_.path -notlike '*/close-hole-atlas.png'
    }
    foreach ($asset in $runtime) {
        $file = $asset.path.Substring('SingularityDesktop/'.Length)
        if ((Get-FileHash "$dir\$file").Hash -ne $asset.sha256) { throw "Changed asset $file" }
    }
    foreach ($script in 'icon-effects.js','star-geometry.js') {
        $relative = "WebWallpaper\$script"
        if ((Get-FileHash "$dir\$relative").Hash -ne
            (Get-FileHash "$PSScriptRoot\..\SingularityDesktop\$relative").Hash) { throw "Changed $script" }
    }
    Write-Host "PASS $($runtime.Count) runtime media hashes and both extracted scripts"
}

function Confirm-Removed {
    Wait-ForCondition 'removed program, registration and shortcuts' {
        !(Test-Path $dir) -and !(Test-Path $key) -and !(Test-Path $menu) -and
        !(Get-Process SingularityDesktop -ErrorAction SilentlyContinue)
    }
    foreach ($journal in 'Settings\parked-icon.json','Settings\devour-mute-lease.json',
        'Settings\recycle-widget-lease.json','DesktopIntegration\recycle-original.json',
        'DesktopIntegration\wallpaper-original.json') {
        if (Test-Path "$profileDir\$journal") { throw "Pending recovery $journal" }
    }
    if ((Get-Content $fixture -Raw).Trim() -ne 'fixture') { throw 'Unrelated file changed' }
    $actual = [DesktopProbe]::Background('')
    if ($actual -ne $originalWallpaper) {
        throw "Original desktop $originalWallpaper was not restored, got $actual"
    }
    Write-Host "PASS original desktop restored, $actual"
    Write-Host 'PASS no pending recovery files, unrelated file intact'
}

$options = '/CURRENTUSER /SP-'
$version = (Get-Item $setup).VersionInfo.ProductVersion.Trim()
$project = [xml](Get-Content "$PSScriptRoot\..\SingularityDesktop\SingularityDesktop.csproj" -Raw)
if ($version -ne $project.Project.PropertyGroup.Version) {
    throw "The installer version $version does not match the checked-out project"
}
$script:motionFailures = @()
Write-Host "Display $([Windows.Forms.Screen]::PrimaryScreen.Bounds)"
(New-Object -ComObject Shell.Application).MinimizeAll()
Start-Sleep -Milliseconds 800
$bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds
Write-Host "Initial center $([DesktopProbe]::At($bounds.Width / 2, $bounds.Height / 2))"
[DesktopProbe]::ArrangeRunnerDesktop($bounds.Width,$bounds.Height)
Start-Sleep -Milliseconds 500
Write-Host "Prepared center $([DesktopProbe]::At($bounds.Width / 2, $bounds.Height / 2))"
$layers = [DesktopProbe]::Layers($false)
Write-Host "Initial desktop layers $layers"
try {
    if ($env:BASELINE -eq 'clean') {
        # Leave the shell untouched. The candidate must create its own layer
        # on a fresh raised desktop and pass both visible motion checks.
        Invoke-Maintenance $setup 'clean' $options
        Confirm-Install $version
        Start-Process $exe -WorkingDirectory $dir
    } else {
        Invoke-Maintenance $old 'baseline' $options
        Confirm-Install $env:BASELINE
        # Published builds require Explorer to have already separated the
        # background from the icon view. Test upgrades from this working state.
        if ($layers -like 'Raised=True *SHELLDLL_DefView *' -and $layers -notlike '*WorkerW *') {
            Write-Host "Preparing public $env:BASELINE desktop $([DesktopProbe]::Layers($true))"
        }
        Start-Process $exe -WorkingDirectory $dir
        $before = Test-Window 'edge' 'Top'
        Invoke-Maintenance $setup 'upgrade' $options
        Confirm-Install $version
        Wait-ForCondition 'automatic restart with a new process' {
            $window = Get-SettingsWindow
            $window -and $window.Current.ProcessId -ne $before
        }
        Confirm-View 'top'
    }
    if ((Get-Item "$dir\SingularityDesktop.dll").VersionInfo.ProductVersion -notlike "*$env:BUILD_SHA*") {
        throw 'Unexpected installed assembly revision'
    }
    Confirm-Payload
    if ($env:BASELINE -eq 'clean') {
        $after = Test-Window 'edge' 'Top'
        $expected = 'top'
    } else {
        $after = Test-Window 'top' 'Edge'
        $expected = 'edge'
    }
    if ($env:BASELINE -in '1.2.0','1.2.1') {
        Invoke-Maintenance $old 'downgrade' $options
        Confirm-Install $version
        if (!(Get-Process -Id $after).Responding) { throw 'Downgrade disrupted app' }
    }
    if ($env:BASELINE -eq 'clean') {
        # TrialRollback is excluded from ownership even during a confirmed purge.
        New-Item -ItemType Directory "$profileDir\TrialRollback" | Out-Null
        $fixture = "$profileDir\TrialRollback\keep.txt"
    }
    Set-Content $fixture 'fixture'
    Invoke-Maintenance "$dir\unins000.exe" 'remove'
    Confirm-Removed
    Confirm-View $expected
    Invoke-Maintenance $setup 'reinstall' $options
    Confirm-Install $version
    Start-Process $exe -WorkingDirectory $dir
    Wait-ForCondition 'window after reinstall' { Get-SettingsWindow }
    Start-Sleep -Seconds 5
    Confirm-View $expected
    if (Select-String $activity -Pattern 'Unhandled runtime failure|Startup failed:|Unobserved background task failure') {
        throw 'Application error recorded'
    }
    if ($env:BASELINE -eq 'clean') {
        Test-UninstallPrompts
    } else {
        Invoke-Maintenance "$dir\unins000.exe" 'remove'
    }
    Confirm-Removed
    Write-Host 'PASS installation and removal lifecycle'
    if ($script:motionFailures.Count) {
        "No motion detected in $script:motionFailures" | Set-Content "$env:RUNNER_TEMP\motion-failure.txt"
    }
} finally {
    if (Test-Path $activity) { Get-Content $activity -Tail 45 }
}
