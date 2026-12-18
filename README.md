# BoplMods

Mods for **Bopl Battle**, built with **BepInEx 5 + Harmony**, packaged for **Thunderstore** (Thunderstore Mod Manager / r2modman).

New to modding? Read [TUTORIAL.md](TUTORIAL.md).

## Requirements

| What | Why | Status on this machine |
|---|---|---|
| .NET SDK 8+ (you have 9 and 10) | builds the mods (target is `netstandard2.1`) | installed |
| Bopl Battle (Steam) | game DLLs are referenced from the install folder | `C:\Program Files (x86)\Steam\steamapps\common\Bopl Battle` |
| Thunderstore Mod Manager with a Bopl Battle profile + **BepInExPack** | loads the mods | `Default` profile, BepInExPack 5.4.2305 |
| `ilspycmd` (dotnet global tool) | decompile the game from the CLI | installed |
| `tcli` (dotnet global tool) | builds Thunderstore zips / publishes | installed |
| BepInEx templates (`dotnet new bepinex5plugin`) | optional, scaffold mods outside this repo | installed |
| `tools/dnSpyEx` | GUI decompiler + debugger | downloaded |
| `tools/UnityExplorer` | in-game inspector of scenes/objects | downloaded (not installed in profile) |

On a new PC, run `setup.cmd` once (the `.cmd` scripts do it by themselves the first time): it finds Bopl Battle in your Steam libraries and the mod manager profile (Thunderstore Mod Manager or r2modman, `Default` first), and writes `Directory.Build.user.props` (git-ignored). Run `setup.cmd -Force` to detect again, or edit that file by hand (see `Directory.Build.user.props.example`).

The scripts check the .NET SDK (8 or newer), that the game is closed before deploying (it locks the mod files), and that `tcli` is installed for packing (`dotnet tool install -g tcli`).

## Everyday workflow

```bash
# 1. build: compiles and copies the DLL into the mod manager profile
dotnet build mods/CustomRules/CustomRules.csproj -c Release

# 2. Thunderstore Mod Manager -> Bopl Battle -> profile "Default" -> "Start modded"

# 3. check the log
#    %APPDATA%\Thunderstore Mod Manager\DataFolder\BoplBattle\profiles\Default\BepInEx\LogOutput.log
```

The dev build is deployed to `BepInEx\plugins\<Team>-<Mod>-dev\`. The mod manager doesn't list it as a mod (it wasn't installed through it), but BepInEx loads it. Delete that folder to remove it.

## Making a release

```bash
dotnet build mods/CustomRules/CustomRules.csproj -c Release -t:PackThunderstore
# -> dist/caligola-CustomRules-1.0.0.zip

build-all.cmd   # every mod -> dist/ (no deploy)
deploy-dev.cmd  # build every mod (or the named ones) into the profile's plugins as <Team>-<Mod>-dev
remove-dev.cmd  # delete those -dev folders from the profile again
```

- **Try it locally like a user would:** Thunderstore Mod Manager → *Settings* → *Import local mod* → pick the zip. (Delete the `-dev` folder first, or the mod loads twice.)
- **Publish:** create a team on thunderstore.io, set `ThunderstoreTeam` in `Directory.Build.props` to that name, then upload the zip on <https://thunderstore.io/c/bopl-battle/create/> or run `tcli publish --file dist/<zip> --token <service-account-token>`.
- Bump `<Version>` in the `.csproj` and update `CHANGELOG.md` before every release.

## Mods

| Mod | Description |
|---|---|
| [CaliSkills](mods/CaliSkills/README.md) | Pack of new abilities. Pinball: a thrown ball that bounces for 10 s and knocks players back. Omae wa mo shindeiru: an aimed poke that marks players, who die 20 s later. Run: hold to run 20% faster. Nothing Personal Kid: teleport behind the furthest player. Tuning in `mods/CaliSkills/Abilities/Pinball/PinballSettings.cs`. |
| [CustomRules](mods/CustomRules/README.md) | Host-set match rules (cooldowns, player size, gravity, speed, permanent invisibility, no pickups, no sudden death, bouncy players, extra jump — formerly the TripleJump mod, offensive-ability filters, preselected abilities, game mode profiles) from a "Custom rules" window in character select. Other mods can add rules. |
| [CaliGameModes](mods/CaliGameModes/README.md) | Game modes in the CustomRules window (needs CustomRules + CaliSkills). Pinball mode: pinballs shot from the screen sides. |
| [SpawnBot](mods/SpawnBot/README.md) | Dev tool: a SpawnBot ability that spawns idle bot players to test offensive abilities on (local games only). |

Reference: [docs/ABILITIES.md](docs/ABILITIES.md) lists the game's abilities and their IDs.

## Adding a new mod

1. Copy `mods/SpawnBot` to `mods/MyMod`, rename `SpawnBot.csproj` → `MyMod.csproj`.
2. In the `.csproj` change `AssemblyName`, `RootNamespace`, `BepInExPluginGuid`, `BepInExPluginName`, `Description`, reset `Version`.
3. In `thunderstore.toml` change `name`, `description`, and the `build.copy` DLL path.
4. Replace the patches, README, CHANGELOG and icon (256×256 PNG).
5. `dotnet sln add mods/MyMod/MyMod.csproj`

## Multiplayer warning

Bopl Battle uses deterministic lockstep networking. A mod that changes gameplay must be installed, with the same config, by **every** player in the lobby, or the match desyncs.
