@echo off
chcp 65001 >nul 2>&1
set "PS_SCRIPT=%~dp0Clean-CDrive.ps1"

:: Check administrator privileges and auto-elevate via UAC if needed
net session >nul 2>&1
if %errorLevel% neq 0 (
    powershell.exe -NoProfile -Command "Start-Process -FilePath 'powershell.exe' -ArgumentList '-NoProfile -ExecutionPolicy Bypass -File ""%PS_SCRIPT%""' -Verb RunAs"
    exit /b
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%PS_SCRIPT%"
