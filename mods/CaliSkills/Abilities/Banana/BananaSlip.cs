using System.Collections.Generic;
using BoplFixedMath;
using System.Linq;
using CaliSkills.Abilities.Chad;
using CaliSkills.Abilities.Pinball;
using CaliSkills.Core;
using HarmonyLib;
using UnityEngine;

namespace CaliSkills.Abilities.Banana;

/// <summary>
/// Players who slipped on a banana peel (scene object, created on the first slip: gone with the level). A slip:
/// - first stops whatever the slime was doing (<see cref="Interrupt.StopAll"/>: an ability form ends, Run stops; the
///   other skills of this pack stop on their next tick) and lets go of a grappling hook rope;
/// - for <see cref="BananaSettings.SpinDuration"/> the slime can't move, jump, eat or use abilities (input ignored
///   while the game reads it, like Chad mode's stun; <see cref="PlayerPhysics.Jump"/> and Bite blocked too, which also
///   covers jumps added by other mods);
/// - it keeps going the way it was moving (on a platform it slides along it at its speed, at least
///   <see cref="BananaSettings.MinSlideSpeed"/>; in the air it flies on, then slides once it lands) and its sprite
///   turns around twice (720 degrees, spread over the slip; visual).
/// - while it spins, other players it bumps into are knocked away like by a pinball (<see cref="PinballKnock"/>, the
///   Pinball's knock: ragdoll for slimes, a push for ability forms; <see cref="BananaSettings.SlipKnockback"/>), each
///   once per slip.
/// Shining Chad mode slimes and slimes still spawning don't slip; a slipping slime doesn't slip again.
/// Sim code: players in id order, Fix math; the spin is drawn in a LateUpdate postfix.
/// </summary>
internal sealed class BananaSlip : MonoUpdatable
{
    private sealed class Slip
    {
        public SlimeController Slime;
        public Fix Left;
        public Fix Total;
        public Vec2 Dir;
        public Fix Speed;
        public int Sign;
        public readonly HashSet<int> Knocked = new();

        // Visual.
        public bool Saved;
        public Quaternion SavedRotation;
        public Vector3 SavedPosition;
    }

    private static BananaSlip _instance;
    private readonly SortedDictionary<int, Slip> _slips = new();
    private readonly List<int> _ids = new();

    internal static bool IsSlipping(SlimeController slime) =>
        _instance != null && slime != null && _instance._slips.TryGetValue(slime.GetPlayerId(), out Slip s) && s.Slime == slime;

    /// <summary><paramref name="slime"/> slips on a peel. False if it can't (shining, spawning, already slipping...).</summary>
    internal static bool Apply(SlimeController slime)
    {
        if (slime == null || slime.IsDestroyed || !slime.hasSpawned || ChadPatches.BlocksCurse(slime) || IsSlipping(slime))
            return false;
        Interrupt.StopAll(slime);
        if (!slime.isActiveAndEnabled || slime.isInAbility)
            return false;

        PlayerBody body = slime.body;
        PlayerPhysics physics = slime.playerPhysics;
        if (body.ropeBody != null)
            body.AttachRope(null, body.topAttachment);

        // The way it was going: along the platform with its speed, else its velocity; standing still = where it faces.
        Vec2 dir;
        Fix speed;
        StickyRoundedRectangle ground = physics.IsGrounded() ? physics.getAttachedGround() : null;
        if (ground != null && !ground.IsDestroyed)
        {
            Vec2 tangent = Tangent(ground, body);
            speed = Fix.Abs(physics.groundedSpeed);
            if (speed > (Fix)0.5f)
                dir = physics.groundedSpeed > Fix.Zero ? tangent : -tangent;
            else
            {
                Vec2 forward = Vec2.NormalizedSafe(ground.forwardsDirection(body));
                dir = slime.isFacingRight() ? forward : -forward;
            }
        }
        else
        {
            Vec2 velocity = body.Velocity;
            speed = Vec2.Magnitude(velocity);
            dir = speed > (Fix)0.5f ? velocity / speed : slime.isFacingRight() ? Vec2.right : Vec2.left;
        }

        if (_instance == null)
            _instance = new GameObject("CaliSkills.BananaSlip").AddComponent<BananaSlip>();
        _instance._slips[slime.GetPlayerId()] = new Slip
        {
            Slime = slime,
            Left = Fix.Max((Fix)BananaSettings.SpinDuration, (Fix)0.05f),
            Total = Fix.Max((Fix)BananaSettings.SpinDuration, (Fix)0.05f),
            Dir = dir,
            Speed = Fix.Max(speed, (Fix)BananaSettings.MinSlideSpeed),
        };
        if (BananaSkill.SlipSound != null)
            SoundPlayer.Play(BananaSkill.SlipSound);
        else
            AudioManager.Get()?.Play("dash");
        return true;
    }

    /// <summary>The platform's surface direction the game's groundedSpeed runs along.</summary>
    private static Vec2 Tangent(StickyRoundedRectangle ground, PlayerBody body)
    {
        Vec2 normal = Vec2.NormalizedSafe(ground.currentNormal(body));
        return new Vec2(normal.y, -normal.x);
    }

    private void Awake()
    {
        Updater.RegisterUpdatable(this);
    }

    public override void Init()
    {
    }

    public override void UpdateSim(Fix simDeltaTime)
    {
        _ids.Clear();
        _ids.AddRange(_slips.Keys);
        foreach (int id in _ids)
        {
            Slip slip = _slips[id];
            Player player = PlayerHandler.Get().GetPlayer(id);
            if (slip.Slime == null || slip.Slime.IsDestroyed || player == null || !player.IsAlive || ChadPatches.BlocksCurse(slip.Slime))
            {
                Remove(id);
                continue;
            }
            Knock(slip);
            slip.Left -= GameTime.FixedDeltaTime(id, simDeltaTime);
            if (slip.Left <= Fix.Zero)
                Remove(id);
        }
    }

    /// <summary>
    /// Other players whose body touches the spinning slime are knocked like a pinball hits them: along the slime's
    /// motion if it's coming at them, else straight away from it; each player once per slip.
    /// </summary>
    private static void Knock(Slip slip)
    {
        SlimeController slime = slip.Slime;
        if (!slime.isActiveAndEnabled || BananaSettings.SlipKnockback <= 0f)
            return;
        int self = slime.GetPlayerId();
        Vec2 center = slime.body.position;
        Fix radius = slime.playerPhysics.radius;
        Vec2 velocity = MotionOf(slime);
        List<PlayerCollision> targets = SceneScan.All<PlayerCollision>()
            .Where(b => b != null && !b.IsDestroyed && b.gameObject.activeInHierarchy && b.body != null &&
                        b.GetPlayerId() != self && !slip.Knocked.Contains(b.GetPlayerId()) &&
                        PlayerHandler.Get().GetPlayer(b.GetPlayerId()) is Player p && p.IsAlive)
            .Where(b =>
            {
                Fix reach = radius + (b.physics != null ? b.physics.radius : Fix.One);
                return Vec2.SqrMagnitude(b.body.position - center) <= reach * reach;
            })
            .OrderBy(b => b.GetPlayerId())
            .ThenBy(b => b.body.position.x.m_rawValue)
            .ThenBy(b => b.body.position.y.m_rawValue)
            .ToList();
        foreach (PlayerCollision target in targets)
        {
            if (!slip.Knocked.Add(target.GetPlayerId()))
                continue;
            Vec2 away = Vec2.NormalizedSafe(target.body.position - center);
            Vec2 dir = Vec2.Dot(velocity, away) > Fix.Zero && Vec2.Magnitude(velocity) > Fix.One ? Vec2.NormalizedSafe(velocity) : away;
            if (Vec2.Magnitude(dir) < (Fix)0.5f)
                dir = slip.Dir;
            PinballKnock.Apply(target.gameObject, target.body, dir * (Fix)BananaSettings.SlipKnockback, PinballTuning.Ability);
            AudioManager.Get()?.Play("rockBounce");
        }
    }

    /// <summary>The slime's motion: along its platform at its grounded speed, else its velocity.</summary>
    private static Vec2 MotionOf(SlimeController slime)
    {
        PlayerPhysics physics = slime.playerPhysics;
        StickyRoundedRectangle ground = physics.IsGrounded() ? physics.getAttachedGround() : null;
        if (ground != null && !ground.IsDestroyed)
            return Tangent(ground, slime.body) * physics.groundedSpeed;
        return slime.body.Velocity;
    }

    /// <summary>
    /// Keeps it going: on a platform it slides along it, the same way round from landing until it leaves it; in the
    /// air it flies on (the way it flies becomes the way it slides when it lands).
    /// </summary>
    private static void Slide(Slip slip)
    {
        SlimeController slime = slip.Slime;
        PlayerPhysics physics = slime.playerPhysics;
        StickyRoundedRectangle ground = physics.IsGrounded() ? physics.getAttachedGround() : null;
        if (ground == null || ground.IsDestroyed)
        {
            slip.Sign = 0;
            Vec2 velocity = slime.body.Velocity;
            Fix speed = Vec2.Magnitude(velocity);
            if (speed > Fix.One)
                slip.Dir = velocity / speed;
            return;
        }
        if (slip.Sign == 0)
            slip.Sign = Vec2.Dot(slip.Dir, Tangent(ground, slime.body)) >= Fix.Zero ? 1 : -1;
        physics.groundedSpeed = slip.Sign > 0 ? slip.Speed : -slip.Speed;
    }

    private void Remove(int id)
    {
        if (!_slips.TryGetValue(id, out Slip slip))
            return;
        _slips.Remove(id);
        RestoreSprite(slip);
    }

    private static void RestoreSprite(Slip slip)
    {
        if (!slip.Saved || slip.Slime == null || slip.Slime.spriteRen == null)
            return;
        Transform t = slip.Slime.spriteRen.transform;
        t.localRotation = slip.SavedRotation;
        t.localPosition = slip.SavedPosition;
        slip.Saved = false;
    }

    private void OnDestroy()
    {
        foreach (Slip slip in _slips.Values)
            RestoreSprite(slip);
        if (_instance == this)
            _instance = null;
    }

    private static bool TryGet(SlimeController slime, out Slip slip)
    {
        slip = null;
        return _instance != null && _instance._slips.Count > 0 && slime != null &&
               _instance._slips.TryGetValue(slime.GetPlayerId(), out slip) && slip.Slime == slime;
    }

    // --- Patches ---

    /// <summary>A slipping slime's input is ignored while the game reads it (no move, jump or ability), and it slides.</summary>
    [HarmonyPatch(typeof(SlimeController), "OldUpdate")]
    private static class NoInput
    {
        private static void Prefix(SlimeController __instance, out bool __state)
        {
            __state = __instance.suppressInput;
            if (!TryGet(__instance, out Slip slip))
                return;
            __instance.suppressInput = true;
            Slide(slip);
        }

        private static void Postfix(SlimeController __instance, bool __state)
        {
            if (IsSlipping(__instance))
                __instance.suppressInput = __state;
        }
    }

    /// <summary>No abilities while slipping (their icons dim).</summary>
    [HarmonyPatch(typeof(SlimeController), nameof(SlimeController.isAbilityCastable))]
    private static class NoAbilities
    {
        private static void Postfix(SlimeController __instance, ref bool __result)
        {
            if (__result && IsSlipping(__instance))
                __result = false;
        }
    }

    /// <summary>No jumps at all while slipping (also the extra air jumps and bounce jumps other rules add).</summary>
    [HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.Jump))]
    private static class NoJump
    {
        private static bool Prefix(PlayerPhysics __instance) =>
            _instance == null || _instance._slips.Count == 0 || !IsSlipping(__instance.GetComponent<SlimeController>());
    }

    /// <summary>No eating while slipping.</summary>
    [HarmonyPatch(typeof(SlimeController), nameof(SlimeController.Bite))]
    private static class NoEating
    {
        private static bool Prefix(SlimeController __instance) => !IsSlipping(__instance);
    }

    /// <summary>The spin (visual): the slime's sprite turns twice around the body's center over the slip, the way it's going.</summary>
    [HarmonyPatch(typeof(SlimeController), "LateUpdate")]
    private static class Spin
    {
        private static void Postfix(SlimeController __instance)
        {
            if (!TryGet(__instance, out Slip slip) || __instance.spriteRen == null)
                return;
            Transform t = __instance.spriteRen.transform;
            if (!slip.Saved)
            {
                slip.Saved = true;
                slip.SavedRotation = t.localRotation;
                slip.SavedPosition = t.localPosition;
            }
            // Two full turns over the slip. Going right = clockwise, like a wheel rolling that way.
            float done = Mathf.Clamp01(1f - (float)slip.Left / Mathf.Max(0.0001f, (float)slip.Total));
            float way = (float)slip.Dir.x >= 0f ? -1f : 1f;
            t.localPosition = slip.SavedPosition;
            t.localRotation = slip.SavedRotation * Quaternion.Euler(0f, 0f, way * 720f * done);
            Vector3 offset = (Vector3)((Vector2)__instance.body.position - (Vector2)__instance.spriteRen.bounds.center);
            t.position += offset;
        }
    }
}
