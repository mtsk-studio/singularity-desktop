@echo off
setlocal
if /I not "%USERNAME%"=="WDAGUtilityAccount" exit /b 2
if not exist C:\SingularityInput\Candidate.exe exit /b 3
set "out=C:\SingularityResults"
set "app=%LOCALAPPDATA%\Programs\Singularity Interactive Desktop"
set "cfg=%LOCALAPPDATA%\Singularity\Settings\settings.json"
if exist "%app%" exit /b 4
if exist "%cfg%" exit /b 5
echo Starting clean sandbox > "%out%\status.txt"
if not exist C:\QAFiles mkdir C:\QAFiles
copy /y /b C:\SingularityInput\Candidate.exe C:\QAFiles\Candidate.exe >nul
if errorlevel 1 goto failed
echo Candidate staged >> "%out%\status.txt"
set "flags=/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-"
if not exist C:\SingularityInput\Previous.exe goto clean
copy /y /b C:\SingularityInput\Previous.exe C:\QAFiles\Previous.exe >nul
if errorlevel 1 goto failed
C:\QAFiles\Previous.exe %flags% /STARTUP=off /LOG="%out%\previous.log"
if errorlevel 1 goto failed
if not exist "%cfg%" goto failed
powershell -NoProfile -Command "$s=Get-Content -Raw -LiteralPath $env:cfg|ConvertFrom-Json; $s.Stars=4321; [IO.File]::WriteAllText($env:cfg,($s|ConvertTo-Json -Depth 64)); if((Get-Item ($env:app+'\SingularityDesktop.exe')).VersionInfo.ProductVersion -notlike '1.0.0*'){exit 1}"
if errorlevel 1 goto failed
echo Prior install passed >> "%out%\status.txt"
C:\QAFiles\Candidate.exe %flags% /CURRENTUSER /LOG="%out%\upgrade.log"
if errorlevel 1 goto failed
powershell -NoProfile -Command "$s=Get-Content -Raw -LiteralPath $env:cfg|ConvertFrom-Json; if($s.Stars -ne 4321 -or $s.StartAtSignIn){exit 1}; foreach($e in (Import-Csv C:\SingularityInput\payload.csv)){if((Get-FileHash -LiteralPath (Join-Path $env:app $e.Name) -ErrorAction Stop).Hash -ne $e.Hash){exit 1}}"
if errorlevel 1 goto failed
echo Upgrade, preferences and payload passed >> "%out%\status.txt"
call :uninstall
if errorlevel 1 goto failed
echo Upgrade uninstall passed >> "%out%\status.txt"
goto reinstall

:clean
echo Starting clean current-user install >> "%out%\status.txt"
C:\QAFiles\Candidate.exe %flags% /CURRENTUSER /STARTUP=off /LOG="%out%\clean.log"
if errorlevel 1 goto failed
if not exist "%cfg%" goto failed
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; foreach($e in (Import-Csv C:\SingularityInput\payload.csv)){if((Get-FileHash -LiteralPath (Join-Path $env:app $e.Name)).Hash -ne $e.Hash){exit 1}}; $s=Get-Content -Raw -LiteralPath $env:cfg|ConvertFrom-Json; if($s.StartAtSignIn){exit 1}; $s.Stars=4321; [IO.File]::WriteAllText($env:cfg,($s|ConvertTo-Json -Depth 64))"
if errorlevel 1 goto failed
call :uninstall
if errorlevel 1 goto failed
echo Clean installation and removal passed >> "%out%\status.txt"

:reinstall
C:\QAFiles\Candidate.exe %flags% /CURRENTUSER /STARTUP=off /LOG="%out%\reinstall.log"
if errorlevel 1 goto failed
if not exist "%app%\SingularityDesktop.exe" goto failed
call :uninstall
if errorlevel 1 goto failed
if not exist "%cfg%" goto failed
echo Per-user reinstall and settings retention passed >> "%out%\status.txt"
set "app=%ProgramFiles%\Singularity Interactive Desktop"
if exist "%app%" goto failed
C:\QAFiles\Candidate.exe %flags% /ALLUSERS /STARTUP=off /LOG="%out%\machine.log"
if errorlevel 1 goto failed
if not exist "%app%\SingularityDesktop.exe" goto failed
reg query "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{A78224D5-254D-467A-9E7E-FD9971564A09}_is1" /v UninstallString /reg:64 >nul
if errorlevel 1 goto failed
powershell -NoProfile -Command "$s=Get-Content -Raw -LiteralPath $env:cfg|ConvertFrom-Json; if($s.Stars -ne 4321 -or $s.StartAtSignIn){exit 1}; $p=Start-Process -FilePath ($env:app+'\SingularityDesktop.exe') -ArgumentList '--after-update-hidden' -PassThru; for($i=0;$i -lt 40;$i++){if($p.HasExited){exit 1}; try{$event=[Threading.EventWaitHandle]::OpenExisting('SingularityDesktop.RemoveRequest.v1');$event.Dispose();Start-Sleep -Seconds 6;exit [int]$p.HasExited}catch [Threading.WaitHandleCannotBeOpenedException]{Start-Sleep -Milliseconds 500}};exit 1"
if errorlevel 1 goto failed
echo Machine scope and hidden launch passed >> "%out%\status.txt"
call :uninstall
if errorlevel 1 goto failed
if not exist "%cfg%" goto failed
reg query "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{A78224D5-254D-467A-9E7E-FD9971564A09}_is1" /reg:64 >nul 2>&1
if not errorlevel 1 goto failed
powershell -NoProfile -Command "if(Get-Process SingularityDesktop -ErrorAction SilentlyContinue){exit 1};$root=Split-Path (Split-Path $env:cfg);foreach($file in 'Settings/parked-icon.json','Settings/devour-mute-lease.json','Settings/recycle-widget-lease.json','DesktopIntegration/wallpaper-original.json','DesktopIntegration/recycle-original.json'){if(Test-Path -LiteralPath (Join-Path $root $file)){exit 1}}"
if errorlevel 1 goto failed
echo PASS uninstall, scope migration and hidden recovery >> "%out%\status.txt"
exit /b 0

:uninstall
"%app%\unins000.exe" %flags% /LOG="%out%\uninstall-%RANDOM%.log"
if errorlevel 1 exit /b 1
if exist "%app%\SingularityDesktop.exe" exit /b 1
exit /b 0

:failed
echo FAIL check the last installer log >> "%out%\status.txt"
exit /b 1
