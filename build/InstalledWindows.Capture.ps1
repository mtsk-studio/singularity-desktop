# Invoke only inside the isolated hosted VM test. Drag only a new, uniquely named fixture.
function Test-ExplorerCapture($view) {
    if ($env:ISOLATION -ne 'github-hosted' -or $env:GITHUB_ACTIONS -ne 'true') {
        throw 'Explorer tests require a disposable hosted VM.'
    }
    $cfg = Get-Content $settings -Raw | ConvertFrom-Json
    if ($cfg.CaptureEnabled -or $cfg.Mode -ne 1 -or $cfg.Style -ne $view) {
        throw 'Expected disabled capture with default Eject mode'
    }
    $name = 'Probe-' + [guid]::NewGuid().ToString('N').Substring(0,8)
    $file = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "$name.txt"
    New-Item -ItemType File -Path $file -Value $name | Out-Null
    $digest = (Get-FileHash $file).Hash
    $desc = [Windows.Automation.TreeScope]::Descendants
    $label = [Windows.Automation.AutomationElement]::NameProperty
    $filter = New-Object Windows.Automation.PropertyCondition($label, 'Enable icon capture')
    Invoke-AppButton 'Gravity & Capture'
    $switch = (Get-SettingsWindow).FindFirst($desc, $filter)
    $toggle = $switch.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    if ($toggle.Current.ToggleState -ne 'Off') { throw 'Capture already armed' }
    $toggle.Toggle()
    Start-Sleep -Milliseconds 800
    Invoke-AppButton 'Gravity & Capture'
    Wait-ForCondition "enabled icon capture on $view" {
        (Get-Content $settings -Raw | ConvertFrom-Json).CaptureEnabled
    }

    # Explorer may hide the .txt extension.
    $short = New-Object Windows.Automation.PropertyCondition($label, $name)
    $long = New-Object Windows.Automation.PropertyCondition($label, "$name.txt")
    $match = New-Object Windows.Automation.OrCondition($short, $long)
    $desktop = [Windows.Automation.AutomationElement]::RootElement
    $item = $desktop.FindFirst($desc, $match)
    if (!$item -or (Get-Process -Id $item.Current.ProcessId).Name -ne 'explorer') {
        throw 'Missing Explorer test file'
    }
    $rect = $item.Current.BoundingRectangle
    $bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $x = [int]($rect.Left + $rect.Width / 2)
    $y = [int]($rect.Top + 24)
    if (!$bounds.Contains($x, $y) -or $item.Current.IsOffscreen) { throw 'Fixture off screen' }
    $targetX = [int]($bounds.Width * $cfg.CaptureX)
    $targetY = [int]($bounds.Height * $cfg.CaptureY)
    Write-Host "Dragging $name on $view from $x,$y to $targetX,$targetY"
    [DesktopProbe]::DragFixture($x, $y, $targetX, $targetY)
    Start-Sleep -Milliseconds 800
    $moved = $desktop.FindFirst($desc, $match)
    if ($moved) { Write-Host "Explorer bounds after drag $($moved.Current.BoundingRectangle)" }
    Wait-ForCondition "captured $name" {
        Select-String $activity -Pattern "(Absorbing|Clearing effect circle): $name"
    }
    Wait-ForCondition "ejected $name" {
        Select-String $activity -SimpleMatch "Ejected: $name"
    }
    Wait-ForCondition 'fixture visible again and recovery journal cleared' {
        $returned = $desktop.FindFirst($desc, $match)
        $returned -and !$returned.Current.IsOffscreen -and
            !(Test-Path "$profileDir\Settings\parked-icon.json")
    }
    if ((Get-FileHash $file).Hash -ne $digest) { throw 'Fixture changed' }
    if (Select-String $activity -Pattern 'Native icon audio:|Capture failed:') {
        throw 'Icon or audio error recorded'
    }
    Write-Host "PASS $view Explorer capture, ejection and unchanged file hash"
    Invoke-AppButton 'Gravity & Capture'
    $switch = (Get-SettingsWindow).FindFirst($desc, $filter)
    $switch.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 800
    Invoke-AppButton 'Gravity & Capture'
    Wait-ForCondition 'disabled icon capture' {
        !(Get-Content $settings -Raw | ConvertFrom-Json).CaptureEnabled
    }
}
