@echo off
setlocal
cd /d "%~dp0"
if not exist "demo-profile" mkdir "demo-profile"
if not exist "demo-profile\data.json" copy /y "demo\template.json" "demo-profile\data.json" >nul
start "" "%~dp0WorkReminder.exe" --data-dir "%~dp0demo-profile"
endlocal
