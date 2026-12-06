@echo off
setlocal
set "DEST=%LOCALAPPDATA%\VoidMicMute"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo Could not find the .NET Framework C# compiler. & pause & exit /b 1)

echo Building VoidMicMute...
if not exist "%DEST%" mkdir "%DEST%"
taskkill /im VoidMicMute.exe /f >nul 2>&1
"%CSC%" /nologo /target:winexe /out:"%DEST%\VoidMicMute.exe" /r:System.Windows.Forms.dll "%~dp0src\VoidMicMute.cs"
if errorlevel 1 (echo Build failed. & pause & exit /b 1)

echo Adding to Startup...
powershell -NoProfile -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Startup')+'\VoidMicMute.lnk'); $s.TargetPath='%DEST%\VoidMicMute.exe'; $s.WorkingDirectory='%DEST%'; $s.Save()"

start "" "%DEST%\VoidMicMute.exe"
echo.
echo Done! Press the multifunction button on your headset to toggle mic mute.
pause
