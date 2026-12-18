# Finds Bopl Battle and the mod manager profile on this PC and writes Directory.Build.user.props (git-ignored), which
# the build reads instead of the default paths. Run by setup.cmd, and by the other .cmd scripts when that file is
# missing. Usage: setup.cmd [-Force]   (-Force rewrites an existing Directory.Build.user.props)
param([switch]$Force)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$userProps = Join-Path $root 'Directory.Build.user.props'
if ((Test-Path $userProps) -and -not $Force) {
    Write-Host "Directory.Build.user.props already exists (run setup.cmd -Force to detect the paths again)."
    exit 0
}

# --- The game: every Steam library (libraryfolders.vdf), then the usual places ---
$libraries = New-Object System.Collections.Generic.List[string]
$steamRoots = @()
foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
    try {
        $item = Get-ItemProperty $key -ErrorAction Stop
        if ($item.SteamPath) { $steamRoots += $item.SteamPath }
        if ($item.InstallPath) { $steamRoots += $item.InstallPath }
    } catch { }
}
$steamRoots += "${env:ProgramFiles(x86)}\Steam", "$env:ProgramFiles\Steam"
foreach ($steam in $steamRoots | Select-Object -Unique) {
    $steam = $steam -replace '/', '\'
    $libraries.Add($steam)
    $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
    if (Test-Path $vdf) {
        foreach ($match in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
            $libraries.Add(($match.Groups[1].Value -replace '\\\\', '\'))
        }
    }
}
$gameDir = $null
foreach ($library in $libraries | Select-Object -Unique) {
    $candidate = Join-Path $library 'steamapps\common\Bopl Battle'
    if (Test-Path (Join-Path $candidate 'BoplBattle_Data\Managed\Assembly-CSharp.dll')) {
        $gameDir = $candidate
        break
    }
}
if (-not $gameDir) {
    Write-Host "Bopl Battle not found in any Steam library." -ForegroundColor Red
    Write-Host "Install it with Steam, or copy Directory.Build.user.props.example to Directory.Build.user.props and set BoplGameDir."
    exit 1
}
Write-Host "Game:    $gameDir"

# --- The mod manager profile: Thunderstore Mod Manager, then r2modman; "Default" first ---
$profileDir = $null
foreach ($profiles in "$env:APPDATA\Thunderstore Mod Manager\DataFolder\BoplBattle\profiles",
                      "$env:APPDATA\r2modmanPlus-local\BoplBattle\profiles") {
    if (-not (Test-Path $profiles)) { continue }
    $default = Join-Path $profiles 'Default'
    if (Test-Path (Join-Path $default 'BepInEx')) { $profileDir = $default; break }
    $any = Get-ChildItem $profiles -Directory | Where-Object { Test-Path (Join-Path $_.FullName 'BepInEx') } | Select-Object -First 1
    if ($any) { $profileDir = $any.FullName; break }
}
if ($profileDir) {
    Write-Host "Profile: $profileDir"
} else {
    Write-Host "No mod manager profile with BepInEx found (Thunderstore Mod Manager or r2modman)." -ForegroundColor Yellow
    Write-Host "Mods will build but not be copied into a profile. Install BepInEx in a profile, then run setup.cmd -Force."
    $profileDir = "$env:APPDATA\Thunderstore Mod Manager\DataFolder\BoplBattle\profiles\Default"
}

$xml = @"
<Project>
  <!-- Written by setup.cmd for this PC (git-ignored). Run setup.cmd -Force to detect again, or edit by hand. -->
  <PropertyGroup>
    <BoplGameDir>$([System.Security.SecurityElement]::Escape($gameDir))</BoplGameDir>
    <BoplProfileDir>$([System.Security.SecurityElement]::Escape($profileDir))</BoplProfileDir>
  </PropertyGroup>
</Project>
"@
Set-Content -Path $userProps -Value $xml -Encoding UTF8
Write-Host "Wrote $userProps"
exit 0
