@echo off
rem Detects Bopl Battle and the mod manager profile on this PC and writes Directory.Build.user.props.
rem The other .cmd scripts run it by themselves the first time. Usage: setup.cmd [-Force]
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup.ps1" %*
exit /b %errorlevel%
