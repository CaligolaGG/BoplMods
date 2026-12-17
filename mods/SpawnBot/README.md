# SpawnBot

A development tool: adds a **SpawnBot** ability (robot icon, last slot of the ability grid). Casting it spawns an idle bot player in front of you, so you can test offensive abilities on it.

- Bots are real players on a team no human uses, with their own color. They never use abilities; by default they stand still (see **Bot settings**).
- Killing a bot **doesn't** end the round; you still lose if you die.
- Bots disappear at the end of the round.
- The "Random" ability never rolls SpawnBot.
- **Local games only.** In online games the ability does nothing, and you shouldn't pick it there: players without the mod don't have this ability.
- Needs the DLC ability grid; without the DLC, the slot is locked like the other DLC abilities.

## Bot settings

Right-click **SpawnBot** in the character select ability grid (with keyboard and mouse) to open the bot settings:

- **Size**: 3 = normal; each step above or below is one Growth ray / Shrink ray hit (0 to 10).
- **Movement**: the bots walk left and right, turning around after this distance (or when they're stuck). 0 = they stand still.
- **Perma jump**: the bots keep pressing jump, several times a second, so with a double jump / air jump mod they jump again in the air.

The size is set when a bot spawns; movement and jumping also change the bots already out. The values are saved in the config file.

## Configuration

`BepInEx/config/com.boplmods.spawnbot.cfg`:

| Setting | Default | Description |
|---|---|---|
| `Cooldown` | `1` | Seconds between casts. |
| `MaxBots` | `3` | Maximum bots alive at once. |
| `SpawnDistance` | `6` | How far in front of you the bot appears. |
| `Size` | `3` | Bot size (section `[Bot]`). |
| `Movement` | `0` | Bot walking distance before turning around (section `[Bot]`). |
| `PermaJump` | `false` | Bots keep jumping (section `[Bot]`). |
