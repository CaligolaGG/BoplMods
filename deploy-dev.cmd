@echo off
rem Builds the dev version of every mod in mods\ (Release) and copies it into the mod manager profile's
rem plugins folder as "<Team>-<Mod>-dev" (the DeployToProfile target; profile = BoplProfileDir, see
rem Directory.Build.props / Directory.Build.user.props). Remove them again with remove-dev.cmd.
rem Usage: deploy-dev.cmd            (every mod)
rem        deploy-dev.cmd CaliSkills (only the mods named)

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

set FAILED=
for %%M in (%MODS%) do (
    echo.
    echo ===== %%M =====
    dotnet build "mods\%%M\%%M.csproj" -c Release -p:DeployToProfile=true -nologo -v:minimal
    if errorlevel 1 set "FAILED=!FAILED! %%M"
)

rem Where the dev folders went, and released copies of the same mods that would load next to them.
for %%M in (%MODS%) do (
    if not defined PLUGINS (
        for /f "usebackq delims=" %%P in (`dotnet msbuild "mods\%%M\%%M.csproj" -nologo -getProperty:BoplProfileDir`) do set "PLUGINS=%%P\BepInEx\plugins"
        for /f "usebackq delims=" %%T in (`dotnet msbuild "mods\%%M\%%M.csproj" -nologo -getProperty:ThunderstoreTeam`) do set "TEAM=%%T"
    )
)
echo.
if defined PLUGINS if not exist "%PLUGINS%" (
    echo The mod manager profile was not found: %PLUGINS%
    echo Install BepInEx in a Thunderstore Mod Manager / r2modman profile, then run setup.cmd -Force.
    exit /b 1
)
if defined PLUGINS (
    for %%M in (%MODS%) do (
        rem The mod manager disables a mod by renaming its DLL to .dll.old: only an enabled copy matters.
        if exist "!PLUGINS!\!TEAM!-%%M\%%M.dll" echo Note: the released !TEAM!-%%M is enabled too; disable it in the mod manager to test the dev one.
    )
)

if defined FAILED (
    echo FAILED:%FAILED%
    exit /b 1
)
echo Dev mods deployed to %PLUGINS%
exit /b 0
