@echo off
setlocal
set "clip=edge-half.mp4"
if /i "%~1"=="top" set "clip=top-half.mp4"
set "app=%~dp0bin\Release\net10.0-windows\NativeGpuVideo.exe"
if not exist "%app%" (
 echo Build the prototype first.
 pause
 exit /b 1
)
"%app%" "%~dp0..\SingularityDesktop\WebWallpaper\%clip%" --scene "%~dp0Shaders"