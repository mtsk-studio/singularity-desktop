# Invoke only inside the isolated hosted VM test. Drag only a new, uniquely named fixture.
function Test-ExplorerCapture($view, [switch]$ExpectGridRefusal) {
    if ($env:ISOLATION -ne 'github-hosted' -or $env:GITHUB_ACTIONS -ne 'true') {
        throw 'Explorer tests require a disposable hosted VM.'
    }
    $cfg = Get-Content $settings -Raw | ConvertFrom-Json
    if ($cfg.CaptureEnabled -or $cfg.Mode -ne 1 -or $cfg.Style -ne $view) {
        throw 'Expected disabled capture with default Eject mode'
    }
    # An ejected icon can land behind the sidebar. Use fresh clean-install
    # fixtures and keep checking every digest. The upgrade comparison shares one.
    if (!$script:probeHashes) { $script:probeHashes = @{} }
    if (!$script:probeFile -or $env:BASELINE -eq 'clean') {
        $name = 'Probe-' + [guid]::NewGuid().ToString('N').Substring(0,8)
        $file = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "$name.txt"
        New-Item -ItemType File -Path $file -Value $name | Out-Null
        $script:probeFile = $file
        $script:probeHashes[$file] = (Get-FileHash $file).Hash
    }
    $file = $script:probeFile
    $name = [IO.Path]::GetFileNameWithoutExtension($file)
    $digest = $script:probeHashes[$file]
    if ((Get-FileHash $file).Hash -ne $digest) { throw 'Fixture changed between tests' }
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
    Wait-ForCondition "Explorer listed $name" { $desktop.FindFirst($desc, $match) }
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
    $offset = @(Get-Content $activity).Count
    $revision = (Get-Item $exe).VersionInfo.ProductVersion.Trim()
    Write-Host "Windows wave output devices $([DesktopProbe]::waveOutGetNumDevs())"
    Write-Host "Dragging $name on $view from $x,$y to $targetX,$targetY"
    [DesktopProbe]::DragFixture($x, $y, $targetX, $targetY)
    Start-Sleep -Milliseconds 800
    $moved = $desktop.FindFirst($desc, $match)
    if ($moved) { Write-Host "Explorer bounds after drag $($moved.Current.BoundingRectangle)" }
    $until = (Get-Date).AddSeconds(18)
    do {
        Start-Sleep -Milliseconds 400
        $events = @(Get-Content $activity | Select-Object -Skip $offset)
    } until ($events -match "(Ejected|Capture failed): $name" -or
        $events -match 'Capture paused.*Align icons to grid' -or (Get-Date) -ge $until)
    $events | ForEach-Object { Write-Host "During $view capture $_" }
    Wait-ForCondition 'fixture visible again and recovery journal cleared' {
        $returned = $desktop.FindFirst($desc, $match)
        $returned -and !$returned.Current.IsOffscreen -and
            !(Test-Path "$profileDir\Settings\parked-icon.json")
    }
    foreach ($path in $script:probeHashes.Keys) {
        if ((Get-FileHash -LiteralPath $path).Hash -ne $script:probeHashes[$path]) {
            throw 'Fixture changed'
        }
    }
    Write-Host "PASS $view fixture intact and visible after drag"
    if ($ExpectGridRefusal) {
        if (!($events -match 'Capture paused.*Align icons to grid') -or
            ($events -match 'Absorbing:|Clearing effect circle:|Icon hidden:|Ejected:|Capture failed:|Recycled:')) {
            throw 'Expected refusal before any capture action with grid alignment enabled'
        }
        Write-Host "PASS $view refused capture with grid alignment enabled"
    } elseif (!($events -match "(Absorbing|Clearing effect circle): $name") -or
        !($events -match "Icon hidden: $name") -or !($events -match "Ejected: $name") -or
        ($events -match 'Capture failed:')) {
        "$revision $view Explorer capture incomplete" | Add-Content "$env:RUNNER_TEMP\capture-failure.txt"
    } else {
        Write-Host "PASS $view Explorer capture and ejection"
    }
    if ($events -match 'Native icon audio:') {
        "$revision $view audio error" | Add-Content "$env:RUNNER_TEMP\capture-failure.txt"
    }
    Invoke-AppButton 'Gravity & Capture'
    $switch = (Get-SettingsWindow).FindFirst($desc, $filter)
    $switch.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 800
    Invoke-AppButton 'Gravity & Capture'
    Wait-ForCondition 'disabled icon capture' {
        !(Get-Content $settings -Raw | ConvertFrom-Json).CaptureEnabled
    }
}
