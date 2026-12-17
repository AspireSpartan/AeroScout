@echo off
rem Double-click to fix "Waiting for LiveView". Asks for administrator permission once.
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Fix-LiveView.ps1"
echo.
pause
