# Helpers for Test-InstalledWindows.ps1. Only the hosted VM test calls these.
function Get-WallpaperSample([Drawing.Bitmap]$frame = $null) {
    # Include the bright disc outside the dark central region. Exclude the sidebar and taskbar.
    # Keep only the pixel values in memory, never upload images of a desktop.
    $bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $left = [int]($bounds.Width * .12)
    $top = [int]($bounds.Height * .15)
    $width = [Math]::Min([int]($bounds.Width * .76), $bounds.Width - $left - 340)
    $height = [int]($bounds.Height * .7)
    if (!$frame) {
        [DesktopProbe]::Sample($left, $top, $width, $height)
    } elseif ($frame.Width -eq $bounds.Width -and $frame.Height -eq $bounds.Height) {
        for ($y = $top; $y -lt $top + $height; $y += 8) {
            for ($x = $left; $x -lt $left + $width; $x += 8) {
                $frame.GetPixel($x, $y).ToArgb()
            }
        }
    }
}

function Test-WallpaperMotion($view) {
    Write-Host "Current desktop $([DesktopProbe]::Background(''))"
    $screen = [Windows.Forms.Screen]::PrimaryScreen
    Write-Host "Desktop depth $($screen.BitsPerPixel) bpp, settings bounds $((Get-SettingsWindow).Current.BoundingRectangle)"
    Get-Content $activity | Where-Object { $_ -match 'attached:|video |renderer|fallback|paused|playback' } |
        Select-Object -Last 8 | ForEach-Object { Write-Host "Renderer $view $_" }
    $before = @(Get-WallpaperSample)
    $lit = @($before | Where-Object { ($_ -band 0xFFFFFF) -ne 0 })
    $bright = @($before | Where-Object { ($_ -band 0x808080) -ne 0 })
    Write-Host "Visible $view nonblack $($lit.Count), bright $($bright.Count) of $($before.Count)"
    for ($attempt = 0; $attempt -lt 6; $attempt++) {
        Start-Sleep -Milliseconds 850
        $after = @(Get-WallpaperSample)
        $changed = 0
        for ($i = 0; $i -lt $before.Count; $i++) {
            if ($after[$i] -ne $before[$i]) { $changed++ }
        }
        if ($changed -gt 20) {
            Write-Host "PASS $view wallpaper motion, $changed of $($before.Count) samples changed"
            return
        }
    }
    $colors = ($before | Sort-Object -Unique).Count
    Write-Host "No visible motion for $view, $colors colors and $changed changed samples"
    $script:motionFailures += $view
    Write-Host "Desktop layers $([DesktopProbe]::Layers($false))"
    $x = [int]($screen.Bounds.Width / 2)
    $y = [int]($screen.Bounds.Height / 2)
    Write-Host "Center window $([DesktopProbe]::At($x,$y))"
    Write-Host "Disc window $([DesktopProbe]::At($x - 62,$y))"
    $lit | Group-Object | Sort-Object Count -Descending | Select-Object -First 3 |
        ForEach-Object { Write-Host ('Dominant visible RGB {0:X6}, count {1}' -f ([int]$_.Name -band 0xFFFFFF),$_.Count) }
    $background = [DesktopProbe]::Background('')
    if ($background.StartsWith("image $profileDir\DesktopIntegration\fallback-")) {
        $frame = [Drawing.Bitmap]::FromFile($background.Substring(6))
        try {
            $sample = @(Get-WallpaperSample $frame)
            $litPixels = @($sample | Where-Object { $_ -band 0xFFFFFF }).Count
            $brightPixels = @($sample | Where-Object { $_ -band 0x808080 }).Count
            Write-Host "Renderer fallback nonblack $litPixels, bright $brightPixels of $($sample.Count)"
        } finally { $frame.Dispose() }
    }
    # A completed DXGI Present call is useful diagnostic evidence but does not
    # establish that the moving surface was visible on the composed desktop.
    $appId = (Get-SettingsWindow).Current.ProcessId
    $trace = "Singularity-$([Guid]::NewGuid().ToString('N'))"
    $etl = "$env:RUNNER_TEMP\$trace.etl"
    try {
        logman start $trace -o $etl -p Microsoft-Windows-DXGI -ets | Out-Null
        if ($LASTEXITCODE) { throw 'DXGI tracing unavailable' }
        try { Start-Sleep -Seconds 4 }
        finally { logman stop $trace -ets | Out-Null }
        $events = @(Get-WinEvent -Path $etl -Oldest | Where-Object {
            $_.ProcessId -eq $appId -and $_.ProviderName -eq 'Microsoft-Windows-DXGI' -and
            $_.Id -in 43,179
        })
        Write-Host "DXGI Present stop events for $view in four seconds, PID $appId, count $($events.Count)"
    } catch { Write-Warning $_.Exception.Message }
    # This comparison cannot clear a failed measurement. Run it only after
    # the candidate fails, so it cannot prime the shell before an upgrade.
    if ((Get-Item "$dir\SingularityDesktop.dll").VersionInfo.ProductVersion -like "*$env:BUILD_SHA*") {
        Write-Host "Requesting the Explorer wallpaper worker $([DesktopProbe]::Layers($true))"
        Start-Sleep -Seconds 2
        $first = @(Get-WallpaperSample)
        Start-Sleep -Milliseconds 850
        $second = @(Get-WallpaperSample)
        $delta = 0
        for ($i = 0; $i -lt $first.Count; $i++) {
            if ($first[$i] -ne $second[$i]) { $delta++ }
        }
        Write-Host "Post-request $view changed $delta samples. $([DesktopProbe]::Layers($false))"
    }
}

function Test-SettingsSections {
    $sections = [ordered]@{
        'Appearance' = 'Top View'
        'Gravity & Capture' = 'Auto Align'
        'Devour' = 'Behavior shortcuts'
        'Window effects' = 'Black hole window closing'
        'Sound' = 'Devour sound effects'
        'Recycle Bin' = 'Black hole Recycle Bin icon'
        'Advanced' = 'Display profiles'
    }
    $scope = [Windows.Automation.TreeScope]::Descendants
    foreach ($title in $sections.Keys) {
        $control = New-Object Windows.Automation.PropertyCondition(
            [Windows.Automation.AutomationElement]::NameProperty, $sections[$title])
        Invoke-AppButton $title
        if (!(Get-SettingsWindow).FindFirst($scope, $control)) { throw "Failed to expand $title" }
        Invoke-AppButton $title
        if ((Get-SettingsWindow).FindFirst($scope, $control)) { throw "Failed to collapse $title" }
    }
    Write-Host 'PASS all seven settings sections expanded and collapsed'
}

function Invoke-RemovalChoice($process, $choice) {
    # Inno may run its dialogs in a temporary child of the original uninstaller.
    $end = (Get-Date).AddSeconds(30)
    $root = [Windows.Automation.AutomationElement]::RootElement
    $all = [Windows.Automation.Condition]::TrueCondition
    $buttons = New-Object Windows.Automation.PropertyCondition(
        [Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Button)
    $owned = @($process.Id)
    $seen = @()
    do {
        $children = Get-CimInstance Win32_Process -Filter "ParentProcessId = $($process.Id)"
        $owned += @($children | ForEach-Object ProcessId)
        foreach ($window in $root.FindAll([Windows.Automation.TreeScope]::Children, $all)) {
            if ($choice -eq 'Backup') {
                # The cleanup helper owns this separate notification. Its title is empty.
                $owner = Get-Process -Id $window.Current.ProcessId -ErrorAction SilentlyContinue
                if (!$owner -or $owner.Path -ne $exe) { continue }
                $text = $window.FindAll([Windows.Automation.TreeScope]::Descendants, $all) |
                    ForEach-Object { $_.Current.Name }
                if (!($text -like 'Developer rollback backups were retained in *')) { continue }
            } elseif ($window.Current.ProcessId -notin $owned -or $window.Current.Name -notlike '*Singularity*') {
                continue
            }
            $items = $window.FindAll([Windows.Automation.TreeScope]::Descendants, $buttons)
            $names = @($items | ForEach-Object { $_.Current.Name.Replace('&','') })
            $seen = $names
            if ($choice -eq 'Yes' -and 'Cancel' -in $names) { continue }
            if ($choice -eq 'Purge' -and 'Cancel' -notin $names) { continue }
            $caption = switch ($choice) {
                'Purge' { 'Yes' }
                'Backup' { 'OK' }
                default { $choice }
            }
            foreach ($item in $items) {
                if ($item.Current.Name.Replace('&','') -eq $caption -and $item.Current.IsEnabled) {
                    $item.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
                    Write-Host "Uninstall choice $choice"
                    Start-Sleep -Milliseconds 650
                    return
                }
            }
        }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $end)
    throw "Did not find uninstall choice $choice, saw $seen"
}

function Test-UninstallPrompts {
    $appId = (Get-SettingsWindow).Current.ProcessId
    $cancel = Start-Process "$dir\unins000.exe" -PassThru
    Invoke-RemovalChoice $cancel 'Yes'
    Invoke-RemovalChoice $cancel 'Cancel'
    if (!$cancel.WaitForExit(20000) -or (Get-SettingsWindow).Current.ProcessId -ne $appId -or
        !(Get-Process -Id $appId).Responding -or !(Test-Path $settings)) {
        throw 'Cancel did not leave the app running'
    }
    Confirm-Install $version
    Write-Host 'PASS cancel retained the running instance'
    $purge = Start-Process "$dir\unins000.exe" -PassThru
    Invoke-RemovalChoice $purge 'Yes'
    Invoke-RemovalChoice $purge 'Purge'
    Invoke-RemovalChoice $purge 'Backup'
    Invoke-RemovalChoice $purge 'OK'
    if (!$purge.WaitForExit(20000) -or $purge.ExitCode -ne 0 -or (Test-Path $settings) -or
        (Test-Path $activity)) { throw 'Confirmed uninstall did not clear settings and logs' }
    Write-Host 'PASS confirmed removal cleared settings and logs'
}
