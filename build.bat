@echo off
rem Builds UniversalBrightnessSlider.exe with the C# compiler that is part of Windows
rem (.NET Framework 4). Nothing has to be installed.
rem Exit the application from its tray menu before running this.
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" goto nocompiler

tasklist /fi "imagename eq UniversalBrightnessSlider.exe" /fo csv /nh 2>nul | find /i "UniversalBrightnessSlider.exe" >nul
if not errorlevel 1 goto running

"%CSC%" /nologo /noconfig /target:winexe /platform:anycpu /optimize+ /codepage:65001 /win32icon:app.ico /out:UniversalBrightnessSlider.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll src\*.cs
if errorlevel 1 goto failed

echo.
echo Done: %~dp0UniversalBrightnessSlider.exe
goto end

:nocompiler
echo The C# compiler of .NET Framework 4 was not found in %WINDIR%\Microsoft.NET.
echo It is a part of Windows 10 and Windows 11.
goto end

:running
echo The application is running. Exit it from the tray menu first, then run this again.
goto end

:failed
echo.
echo Build FAILED - see the messages above.

:end
echo.
pause
