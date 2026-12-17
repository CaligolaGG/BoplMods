using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;
using UnityEngine;

namespace SpawnBot;

/// <summary>
/// What bots do, from the settings (<see cref="Plugin.BotSize"/>, <see cref="Plugin.BotMovement"/>,
/// <see cref="Plugin.BotPermaJump"/>, editable in game with <see cref="BotSettingsWindow"/>):
/// - size: applied once at spawn, like CustomRules' player size (3 = normal, each step = one Growth / Shrink ray hit);
/// - movement and perma jump: the bot's own input, written right before its slime reads it every tick
///   (<see cref="SlimeController.OldUpdate"/>): left/right keys held, turning around after travelling the set distance
///   (or when it's stuck for a moment), and the jump button pressed for one tick every <see cref="JumpEveryTicks"/>
///   ticks, so every press is a new press (air jump mods jump again).
/// Movement and jump are read live, so changes apply to bots already out.
/// </summary>
internal static class BotBrain
{
    internal const int NormalSize = 3;
    internal const int MinSize = 0;
    internal const int MaxSize = 10;

    /// <summary>A jump press every this many sim ticks (60 a second: 5 presses a second).</summary>
    private const int JumpEveryTicks = 12;

    private static readonly Fix StuckTime = (Fix)0.75f;

    private sealed class State
    {
        public readonly Player.InputProfile Input = new() { UsesMouse = true };
        public int Direction = 1;
        public Fix Travelled;
        public Fix Stuck;
        public Vec2 Last;
        public bool HasLast;
        public int Tick;
    }

    private static readonly Dictionary<int, State> States = new();
    private static ShootScaleChange _growthRay;
    private static ShootScaleChange _shrinkRay;

    internal static void OnSpawned(Player bot, SlimeController slime, bool facingRight)
    {
        States[bot.Id] = new State { Direction = facingRight ? 1 : -1 };
        ApplySize(bot, slime);
    }

    internal static void Clear() => States.Clear();

    /// <summary>The bot's input for this tick.</summary>
    private static void Drive(SlimeController slime, Player bot, State state, Fix simDeltaTime)
    {
        Fix distance = (Fix)Plugin.BotMovement.Value;
        bool walking = distance > Fix.Zero;
        if (walking && slime.hasSpawned)
        {
            Vec2 position = slime.body.position;
            if (state.HasLast)
            {
                Fix step = Vec2.Magnitude(position - state.Last);
                state.Travelled += step;
                state.Stuck = step < (Fix)0.01f ? state.Stuck + GameTime.FixedDeltaTime(bot.Id, simDeltaTime) : Fix.Zero;
            }
            state.Last = position;
            state.HasLast = true;
            if (state.Travelled >= distance || state.Stuck >= StuckTime)
            {
                state.Direction = -state.Direction;
                state.Travelled = Fix.Zero;
                state.Stuck = Fix.Zero;
            }
        }

        bool jump = false;
        if (Plugin.BotPermaJump.Value)
        {
            jump = state.Tick % JumpEveryTicks == 0;
            state.Tick++;
        }
        else
        {
            state.Tick = 0;
        }

        Player.InputProfile input = state.Input;
        input.UsesMouse = true; // keys, not a stick angle
        input.a_IS_DOWN = walking && state.Direction < 0;
        input.d_IS_DOWN = walking && state.Direction > 0;
        input.w_IS_DOWN = false;
        input.s_IS_DOWN = false;
        input.jumpButton_IS_DOWN = jump;
        input.jumpButton_DOWN_THIS_FRAME = jump;
        input.jumpButton_DOWN_LAST_FRAME = false;
        bot.Inputs = input;
    }

    [HarmonyPatch(typeof(SlimeController), nameof(SlimeController.OldUpdate))]
    private static class DriveBots
    {
        private static void Prefix(SlimeController __instance, Fix simDeltaTime)
        {
            if (States.Count == 0 || !States.TryGetValue(__instance.playerNumber, out State state))
                return;
            Player bot = PlayerHandler.Get().GetPlayer(__instance.playerNumber);
            if (bot != null)
                Drive(__instance, bot, state, simDeltaTime);
        }
    }

    // --- Size ---

    /// <summary>Same as CustomRules' player size: one ray hit (the rays' own ScaleChanger) per step away from 3.</summary>
    private static void ApplySize(Player bot, SlimeController slime)
    {
        int steps = Mathf.Clamp(Plugin.BotSize.Value, MinSize, MaxSize) - NormalSize;
        if (steps == 0 || !FindRays())
            return;
        ShootScaleChange ray = steps > 0 ? _growthRay : _shrinkRay;
        for (int i = 0; i < Mathf.Abs(steps); i++)
        {
            ScaleChanger changer = FixTransform.InstantiateFixed(ray.ScaleChangerPrefab, Vec2.zero);
            changer.victim = slime.hurtBox;
            changer.player = bot;
        }
    }

    /// <summary>The rays are told apart by their effect (growth adds scale), not by name.</summary>
    private static bool FindRays()
    {
        if (_growthRay != null && _shrinkRay != null)
            return true;
        NamedSpriteList abilities = SteamManager.instance != null ? SteamManager.instance.abilityIcons : null;
        if (abilities == null)
            return false;
        foreach (NamedSprite entry in abilities.sprites)
        {
            ShootScaleChange ray = entry.associatedGameObject != null
                ? entry.associatedGameObject.GetComponentInChildren<ShootScaleChange>(includeInactive: true)
                : null;
            if (ray == null || ray.ScaleChangerPrefab == null)
                continue;
            if (ray.ScaleChangerPrefab.PlayerMultiplier > Fix.Zero)
                _growthRay ??= ray;
            else
                _shrinkRay ??= ray;
        }
        if (_growthRay == null || _shrinkRay == null)
        {
            Plugin.Log.LogWarning("Bot size: Growth ray / Shrink ray not found in the ability list.");
            return false;
        }
        return true;
    }
}
