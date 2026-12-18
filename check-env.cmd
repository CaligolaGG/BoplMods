@echo off
rem Shared checks for the other .cmd scripts (call check-env.cmd): the .NET SDK 8+ is installed, and this PC's paths
rem are set up (runs setup.cmd once if Directory.Build.user.props is missing). Exit code 1 = something's missing.

where dotnet >nul 2>nul
if errorlevel 1 (
    echo The .NET SDK is not installed. Get the .NET 8 SDK or newer: https://dotnet.microsoft.com/download
    exit /b 1
)
set "DOTNET_MAJOR="
for /f "tokens=1 delims=." %%V in ('dotnet --version 2^>nul') do set "DOTNET_MAJOR=%%V"
if not defined DOTNET_MAJOR (
    echo dotnet is there but no .NET SDK was found ^(only the runtime?^). Get the .NET 8 SDK or newer: https://dotnet.microsoft.com/download
    exit /b 1
)
if %DOTNET_MAJOR% LSS 8 (
    echo The .NET SDK is version %DOTNET_MAJOR%; version 8 or newer is needed: https://dotnet.microsoft.com/download
    exit /b 1
)

if not exist "%~dp0Directory.Build.user.props" (
    echo First run on this PC: looking for Bopl Battle and the mod manager profile...
    call "%~dp0setup.cmd"
    if errorlevel 1 exit /b 1
)
exit /b 0
