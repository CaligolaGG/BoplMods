@echo off
rem Removes the dev versions ("<Team>-<Mod>-dev" folders, put there by deploy-dev.cmd or any build) from the mod
rem manager profile's plugins folder. Released versions installed by the mod manager are left alone.
rem Usage: remove-dev.cmd            (every mod in mods\)
rem        remove-dev.cmd CaliSkills (only the mods named)

setlocal EnableDelayedExpansion
cd /d "%~dp0"
call "%~dp0check-env.cmd" || exit /b 1
tasklist /fi "imagename eq BoplBattle.exe" 2>nul | find /i "BoplBattle.exe" >nul
if not errorlevel 1 (
    echo Bopl Battle is running and locks the mod files: close the game first.
    exit /b 1
)

set "MODS=%*"
if "%MODS%"=="" (
    for /d %%D in (mods\*) do if exist "mods\%%~nxD\%%~nxD.csproj" set "MODS=!MODS! %%~nxD"
)

rem The profile and team the builds use (Directory.Build.props, overridable in Directory.Build.user.props).
for %%M in (%MODS%) do (
    if not defined PLUGINS (
        for /f "usebackq delims=" %%P in (`dotnet msbuild "mods\%%M\%%M.csproj" -nologo -getProperty:BoplProfileDir`) do set "PLUGINS=%%P\BepInEx\plugins"
        for /f "usebackq delims=" %%T in (`dotnet msbuild "mods\%%M\%%M.csproj" -nologo -getProperty:ThunderstoreTeam`) do set "TEAM=%%T"
    )
)
if not defined PLUGINS (
    echo Could not find the mod manager profile.
    exit /b 1
)
if not exist "%PLUGINS%" (
    echo Plugins folder not found: %PLUGINS%
    exit /b 1
)

set REMOVED=0
for %%M in (%MODS%) do (
    set "DIR=!PLUGINS!\!TEAM!-%%M-dev"
    if exist "!DIR!" (
        rmdir /s /q "!DIR!"
        if exist "!DIR!" (
            echo Could not remove !DIR! ^(is the game running?^)
        ) else (
            echo Removed !TEAM!-%%M-dev
            set /a REMOVED+=1
        )
    )
)
echo %REMOVED% dev mod(s) removed from %PLUGINS%
exit /b 0
