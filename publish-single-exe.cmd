@echo off
setlocal
cd /d "%~dp0"
dotnet publish .\CodexMonitorWin\CodexMonitorWin.csproj -p:PublishProfile=SingleExeWinX64
if errorlevel 1 (
  echo.
  echo Publish failed.
  exit /b 1
)
echo.
echo Published:
echo %~dp0CodexMonitorWin\bin\Release\single-exe\CodexMonitor.exe
