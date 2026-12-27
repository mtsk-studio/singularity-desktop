# Helpers for Test-InstalledWindows.ps1. Only the hosted VM test calls these.
function Get-WallpaperSample {
    # Include the bright disc outside the dark central region. Exclude the sidebar and taskbar.
    # Keep only the pixel values in memory, never upload images of a desktop.
    $bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $left = [int]($bounds.Width * .12)
    $top = [int]($bounds.Height * .15)
    $width = [Math]::Min([int]($bounds.Width * .76), $bounds.Width - $left - 340)
    $bitmap = New-Object Drawing.Bitmap($width, [int]($bounds.Height * .7))
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($left, $top, 0, 0, $bitmap.Size)
        for ($y = 0; $y -lt $bitmap.Height; $y += 8) {
            for ($x = 0; $x -lt $bitmap.Width; $x += 8) { $bitmap.GetPixel($x, $y).ToArgb() }
        }
    } finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

function Test-WallpaperMotion($view) {
    $before = @(Get-WallpaperSample)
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
            if ($window.Current.ProcessId -notin $owned -or $window.Current.Name -notlike '*Singularity*') {
                continue
            }
            $items = $window.FindAll([Windows.Automation.TreeScope]::Descendants, $buttons)
            $names = @($items | ForEach-Object { $_.Current.Name.Replace('&','') })
            $seen = $names
            if ($choice -eq 'Yes' -and 'Cancel' -in $names) { continue }
            if ($choice -eq 'Purge' -and 'Cancel' -notin $names) { continue }
            $caption = if ($choice -eq 'Purge') { 'Yes' } else { $choice }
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
    Invoke-RemovalChoice $purge 'OK'
    if (!$purge.WaitForExit(20000) -or $purge.ExitCode -ne 0 -or (Test-Path $settings) -or
        (Test-Path $activity)) { throw 'Confirmed uninstall did not clear settings and logs' }
    Write-Host 'PASS confirmed removal cleared settings and logs'
}
