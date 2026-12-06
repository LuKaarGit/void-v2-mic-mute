@echo off
taskkill /im VoidMicMute.exe /f >nul 2>&1
powershell -NoProfile -Command "Remove-Item ([Environment]::GetFolderPath('Startup')+'\VoidMicMute.lnk') -ErrorAction SilentlyContinue"
rmdir /s /q "%LOCALAPPDATA%\VoidMicMute" 2>nul
echo VoidMicMute removed. Your headset button is back to Play/Pause.
pause
