using System;
using System.Collections.Generic;
using System.Linq;
using BoplFixedMath;
using CaliSkills.Abilities.Chad;
using CaliSkills.Abilities.Pinball;
using CaliSkills.Core;
using UnityEngine;

namespace CaliSkills.Abilities.Slipper;

/// <summary>
/// Mom slipper: an instant ability (the slime stays a slime and keeps moving; it only looks like the grenade throw, see
/// <see cref="SlipperVisuals"/>).
/// - Holding: speed × <see cref="SlipperSettings.SpeedBoost"/>, an intimidating aura (<see cref="SlipperAura"/>: other
///   slimes can't walk into it; moving towards someone inside it pushes them away, white hole style). The hold time
///   sets the tier (<see cref="TierAt"/>). The cooldown timer is pinned to 0.
/// - Released: the slipper is thrown where the player aims (else movement, else facing), falls a little
///   (<see cref="SlipperSettings.ThrowGravity"/>) and sticks to the first platform it hits, moving with it. Players it
///   passes through: tier 1 knocked, 2 stunned, 3 killed, 4/5 killed + an explosion at the first thing it hits (small /
///   enormous; tier 5's spares the thrower). Into the water or off the map it's lost for the round.
/// - Not castable again until the owner touches the stuck slipper (after having been off it once); meanwhile the
///   cooldown timer can't get full.
/// - Interrupted while holding (ability form, death, chicken, banana slip): the slipper drops, harmless.
/// Sim code: inputs, Fix math, players in id/position order.
/// </summary>
public class SlipperAbility : AbilityMonoBehaviour
{
    internal enum Where
    {
        Home,
        Flying,
        Stuck,
        Lost,
    }

    private SlimeController _caster;
    private Player _player;
    private int _slot = -1;
    private Fix _boost = Fix.One;
    private bool _boosted;

    // The thrown slipper.
    private Vec2 _velocity;
    private bool _exploded;
    private bool _ownerArmed;
    private readonly HashSet<int> _hit = new();
    private StickyRoundedRectangle _platform;
    private Fix _local;
    private Fix _inNormal;
    private Fix _inTangent;

    internal bool Holding { get; private set; }

    /// <summary>Seconds the slipper has been held (sim time).</summary>
    internal Fix HoldTime { get; private set; }

    internal Where Slipper { get; private set; } = Where.Home;

    internal Vec2 SlipperPosition { get; private set; }

    /// <summary>The way the slipper's toe points (unit).</summary>
    internal Vec2 SlipperDirection { get; private set; } = Vec2.up;

    /// <summary>The thrown slipper's tier (0 = dropped, harmless).</summary>
    internal int ThrownTier { get; private set; }

    internal Fix SlipperLength { get; private set; } = Fix.One;

    /// <summary>Counts throws (and drops), for the visuals' throw animation.</summary>
    internal int ThrowCount { get; private set; }

    internal SlimeController Caster => _caster;

    internal int OwnerId => _player != null ? _player.Id : -1;

    internal Player Owner => _player;

    public override bool IsRope => false;
    public override bool CooldownStoppedDuringTimeStop => false;
    public override bool IgnoreNextCooldown => false;

    private void Awake()
    {
        // Same as the game's InstantAbility: abilities are simulation objects driven by Updater.
        Updater.RegisterUpdatable(this);
    }

    public override void Init()
    {
    }

    public override void EnterAbility(PlayerInfo playerInfo, Action<AbilityExitInfo> onExitAbility)
    {
        // Ability objects are spawned inactive and Updater skips inactive ones: UpdateSim must run from now on.
        gameObject.SetActive(true);
        _caster = playerInfo.slimeController;
        _player = PlayerHandler.Get().GetPlayer(playerInfo.playerId);
        _slot = playerInfo.AbilityButtonUsedIndex012;
        if (_caster == null || _player == null || Holding || Slipper != Where.Home)
            return;

        Holding = true;
        HoldTime = Fix.Zero;
        SlipperLength = CurrentLength();
        Boost(true);
        SlipperAura.Add(this);
        AudioManager.Get()?.Play("abilityPickup");
    }

    public override void UpdateSim(Fix simDeltaTime)
    {
        if (Holding)
            UpdateHolding(simDeltaTime);
        Fix dt = _player != null ? GameTime.FixedDeltaTime(_player.Id, simDeltaTime) : simDeltaTime;
        if (Slipper == Where.Flying)
            Fly(dt);
        else if (Slipper == Where.Stuck)
            UpdateStuck();
        PinCooldown();
    }

    // --- Holding ---

    private bool CasterUsable() =>
        _caster != null && !_caster.IsDestroyed && _caster.isActiveAndEnabled && !_caster.isInAbility && _player.IsAlive &&
        !Interrupt.IsLocked(_caster); // a chicken / slipping on a banana: whatever was going on stops

    private void UpdateHolding(Fix simDeltaTime)
    {
        if (!CasterUsable())
        {
            Release(thrown: false);
            return;
        }
        Fix dt = GameTime.FixedDeltaTime(_player.Id, simDeltaTime);
        HoldTime += dt;
        SlipperLength = CurrentLength();
        if (!_player.AbilityButtonIsDown(_slot))
        {
            Release(thrown: true);
            return;
        }
        PushAway(dt);
    }

    private Fix CurrentLength() =>
        _caster != null && !_caster.IsDestroyed
            ? Fix.Max((Fix)SlipperSettings.SlipperSize, (Fix)0.1f) * _caster.playerPhysics.radius * (Fix)2L
            : SlipperLength;

    /// <summary>Tier for a hold time: 1 knock, 2 stun, 3 kill, 4 small explosion, 5 enormous explosion.</summary>
    internal static int TierAt(Fix held)
    {
        if (held >= (Fix)SlipperSettings.BigExplosionTierTime)
            return 5;
        if (held >= (Fix)SlipperSettings.ExplosionTierTime)
            return 4;
        if (held >= (Fix)SlipperSettings.KillTierTime)
            return 3;
        if (held >= (Fix)SlipperSettings.StunTierTime)
            return 2;
        return 1;
    }

    /// <summary>Start and end (next tier's start; -1 for the last) of a tier, in seconds held.</summary>
    internal static void TierSpan(int tier, out float start, out float end)
    {
        float[] starts =
        {
            0f, SlipperSettings.StunTierTime, SlipperSettings.KillTierTime, SlipperSettings.ExplosionTierTime,
            SlipperSettings.BigExplosionTierTime,
        };
        int i = Mathf.Clamp(tier, 1, 5) - 1;
        start = starts[i];
        end = i + 1 < starts.Length ? starts[i + 1] : -1f;
    }

    internal Fix AuraRadius => _caster != null && !_caster.IsDestroyed
        ? Fix.Max((Fix)SlipperSettings.AuraRadius, Fix.Zero) * _caster.playerPhysics.radius
        : Fix.Zero;

    internal Vec2 AuraCenter => _caster.body.position;

    private void Boost(bool on)
    {
        if (_caster == null || _caster.IsDestroyed || on == _boosted)
            return;
        PlayerPhysics physics = _caster.playerPhysics;
        if (on)
        {
            _boost = Fix.Max((Fix)SlipperSettings.SpeedBoost, (Fix)0.1f);
            physics.maxSpeed *= _boost;
            physics.accel *= _boost;
            physics.airAccel *= _boost;
        }
        else
        {
            physics.maxSpeed /= _boost;
            physics.accel /= _boost;
            physics.airAccel /= _boost;
        }
        _boosted = on;
    }

    /// <summary>Stops holding: thrown where the player aims, or dropped (interrupted: harmless).</summary>
    private void Release(bool thrown)
    {
        int tier = TierAt(HoldTime);
        Holding = false;
        Boost(false);
        SlipperAura.Remove(this);
        ThrowCount++;

        bool alive = _caster != null && !_caster.IsDestroyed;
        SlipperPosition = alive ? _caster.body.position : SlipperPosition;
        _hit.Clear();
        _exploded = false;
        _ownerArmed = false;
        _platform = null;
        if (thrown && alive)
        {
            Vec2 dir = Vec2.NormalizedSafe(_player.AimVector());
            if (Vec2.Magnitude(dir) < (Fix)0.5f)
                dir = Vec2.NormalizedSafe(_player.InputVector());
            if (Vec2.Magnitude(dir) < (Fix)0.5f)
                dir = _caster.isFacingRight() ? Vec2.right : Vec2.left;
            _velocity = dir * Fix.Max((Fix)SlipperSettings.ThrowSpeed, Fix.One);
            SlipperDirection = dir;
            ThrownTier = tier;
            AudioManager.Get()?.Play("throwSmallItem");
        }
        else
        {
            _velocity = Vec2.zero;
            SlipperDirection = Vec2.down;
            ThrownTier = 0;
        }
        Slipper = Where.Flying;
    }

    /// <summary>
    /// Moving towards players inside the aura pushes them away: white hole style, stronger the closer they are (slimes
    /// on a platform slide along it, or leave it when pushed off it).
    /// </summary>
    private void PushAway(Fix dt)
    {
        Fix push = (Fix)SlipperSettings.AuraPush;
        Fix reach = AuraRadius;
        if (push <= Fix.Zero || reach <= Fix.Zero || dt <= Fix.Zero)
            return;
        Vec2 motion = MotionOf(_caster);
        if (Vec2.Magnitude(motion) < (Fix)0.5f)
            return;
        Vec2 center = AuraCenter;
        foreach (PlayerCollision target in Players(_player.Id))
        {
            Fix radius = target.physics != null ? target.physics.radius : Fix.One;
            Vec2 offset = target.body.position - center;
            Fix distance = Vec2.Magnitude(offset);
            if (distance >= reach + radius || Vec2.Dot(motion, offset) <= Fix.Zero)
                continue;
            if (target.GetComponent<Ability>() is Ability form && form != null && !form.isPushable)
                continue;
            Vec2 away = distance > (Fix)0.01f ? offset / distance : Vec2.NormalizedSafe(motion);
            Fix x = Fix.Max(distance, reach * (Fix)0.3f);
            Fix strength = push * reach * reach / (x * x);
            PushPlayer(target.gameObject, away, away * (strength * dt));
        }
    }

    /// <summary>The slime's motion: along its platform at its grounded speed, else its velocity.</summary>
    internal static Vec2 MotionOf(SlimeController slime)
    {
        PlayerPhysics physics = slime.playerPhysics;
        StickyRoundedRectangle ground = physics.IsGrounded() ? physics.getAttachedGround() : null;
        if (ground != null && !ground.IsDestroyed)
        {
            Vec2 n = Vec2.NormalizedSafe(ground.currentNormal(slime.body));
            return new Vec2(n.y, -n.x) * physics.groundedSpeed;
        }
        return slime.body.Velocity;
    }

    /// <summary>Like the Fan's push: airborne → speed; on a platform → slides along it, or leaves it when pushed off it.</summary>
    private static void PushPlayer(GameObject target, Vec2 direction, Vec2 change)
    {
        PlayerPhysics physics = target.GetComponent<PlayerPhysics>();
        PlayerBody body = target.GetComponent<PlayerBody>();
        if (physics != null && body != null)
        {
            StickyRoundedRectangle ground = physics.IsGrounded() ? physics.getAttachedGround() : null;
            if (ground == null || ground.IsDestroyed)
            {
                body.externalVelocity += change;
                return;
            }
            Vec2 normal = Vec2.NormalizedSafe(ground.currentNormal(body));
            var tangent = new Vec2(normal.y, -normal.x);
            if (Vec2.Dot(direction, normal) > (Fix)0.5f)
            {
                Vec2 velocity = tangent * physics.groundedSpeed + change;
                physics.UnGround(nullRotation: true, playSoundEffect: false);
                body.selfImposedVelocity = velocity;
                body.externalVelocity = Vec2.zero;
                return;
            }
            physics.groundedSpeed += Vec2.Dot(change, tangent);
            return;
        }
        if (body != null)
            body.externalVelocity += change;
    }

    // --- The thrown slipper ---

    private Fix HitRadius => SlipperLength * (Fix)0.35f;

    private void Fly(Fix dt)
    {
        if (dt <= Fix.Zero)
            return;
        _velocity += Vec2.down * ((Fix)SlipperSettings.ThrowGravity * dt);
        Vec2 step = _velocity * dt;
        Fix length = Vec2.Magnitude(step);
        Vec2 from = SlipperPosition;
        if (length > (Fix)0.0001f)
        {
            Vec2 dir = step / length;
            SlipperDirection = dir;
            RaycastInformation hit = DetPhysics.Get().RaycastToClosestRoundedRect(from, dir, length);
            bool wall = hit && hit.nearDist <= length;
            Vec2 to = wall ? hit.nearPos : from + step;
            HitPlayers(from, to);
            if (wall)
            {
                if (ThrownTier >= 4 && !_exploded)
                    Explode(to);
                StickyRoundedRectangle platform = hit.pp.fixTrans != null ? hit.pp.fixTrans.GetComponent<StickyRoundedRectangle>() : null;
                if (platform != null && !platform.IsDestroyed)
                {
                    Stick(platform, to, dir);
                    return;
                }
                // Not a platform it can stick to: stops there and drops.
                SlipperPosition = to - dir * (Fix)0.05f;
                _velocity = Vec2.zero;
                return;
            }
            SlipperPosition = to;
        }
        Vec2 p = SlipperPosition;
        if (p.y < SceneBounds.WaterHeight || p.x < SceneBounds.BlastZone_XMin || p.x > SceneBounds.BlastZone_XMax ||
            p.y > SceneBounds.BlastZone_YMax * (Fix)3L)
            Slipper = Where.Lost; // gone for the round
    }

    private void Stick(StickyRoundedRectangle platform, Vec2 point, Vec2 dir)
    {
        _platform = platform;
        _local = platform.LocalPlayerPosFromPos(point, Fix.Zero);
        Vec2 normal = Vec2.NormalizedSafe(platform.currentNormal(point));
        var tangent = new Vec2(normal.y, -normal.x);
        _inNormal = Vec2.Dot(dir, normal);
        _inTangent = Vec2.Dot(dir, tangent);
        _velocity = Vec2.zero;
        Slipper = Where.Stuck;
        UpdateSurface();
        AudioManager.Get()?.Play("rockBounce");
    }

    private void UpdateSurface()
    {
        Vec2 surface = _platform.PositionFromLocalPlayerPos(_local, Fix.Zero);
        Vec2 normal = _platform.currentNormal(surface);
        SlipperPosition = surface;
        if (Vec2.Magnitude(normal) < (Fix)0.01f)
            return;
        normal = Vec2.NormalizedSafe(normal);
        var tangent = new Vec2(normal.y, -normal.x);
        Vec2 dir = normal * _inNormal + tangent * _inTangent;
        if (Vec2.Magnitude(dir) > (Fix)0.1f)
            SlipperDirection = Vec2.NormalizedSafe(dir);
    }

    /// <summary>Stays on its platform (falls again if the platform is gone); the owner picks it up by touching it.</summary>
    private void UpdateStuck()
    {
        if (_platform == null || _platform.IsDestroyed || !_platform.gameObject.activeInHierarchy)
        {
            _platform = null;
            _velocity = Vec2.zero;
            ThrownTier = 0;
            Slipper = Where.Flying;
            return;
        }
        UpdateSurface();

        // The owner (slime or ability form) touching it. It may have landed right under them: only once they've been
        // off it.
        Vec2 center = SlipperPosition - SlipperDirection * (SlipperLength * (Fix)0.3f);
        bool touching = SceneScan.All<PlayerCollision>().Any(b =>
            b != null && !b.IsDestroyed && b.gameObject.activeInHierarchy && b.body != null && b.GetPlayerId() == OwnerId &&
            Vec2.SqrMagnitude(b.body.position - center) <= Sq(HitRadius + (b.physics != null ? b.physics.radius : Fix.One)));
        if (!touching)
        {
            _ownerArmed = true;
            return;
        }
        if (!_ownerArmed || _player == null || !_player.IsAlive)
            return;
        Slipper = Where.Home;
        _platform = null;
        AudioManager.Get()?.Play("abilityPickup");
    }

    private static Fix Sq(Fix x) => x * x;

    /// <summary>Every other player the slipper passes through, once each, gets its tier's effect.</summary>
    private void HitPlayers(Vec2 from, Vec2 to)
    {
        if (ThrownTier <= 0)
            return;
        Vec2 dir = Vec2.NormalizedSafe(to - from);
        foreach (PlayerCollision target in Players(OwnerId))
        {
            int id = target.GetPlayerId();
            if (_hit.Contains(id))
                continue;
            Fix radius = target.physics != null ? target.physics.radius : Fix.Zero;
            Vec2 closest = ClosestOnSegment(from, to, target.body.position);
            if (Vec2.SqrMagnitude(target.body.position - closest) > Sq(HitRadius + radius))
                continue;
            _hit.Add(id);
            switch (ThrownTier)
            {
                case 1:
                    PinballKnock.Apply(target.gameObject, target.body, dir * (Fix)SlipperSettings.Knockback, PinballTuning.Ability);
                    AudioManager.Get()?.Play("rockBounce");
                    break;
                case 2:
                    SlimeController slime = target.GetComponent<SlimeController>();
                    if (slime == null && target.GetComponent<Ability>() is Ability form && form != null)
                        slime = form.GetSlimeController();
                    if (slime != null)
                        ChadStun.Apply(slime, (Fix)SlipperSettings.StunDuration);
                    AudioManager.Get()?.Play("rockBounce");
                    break;
                default:
                    if (ThrownTier >= 4 && !_exploded)
                        Explode(closest);
                    target.killPlayer(OwnerId, spawnEffect: true, ignoreInvulnerability: false, CauseOfDeath.Other);
                    break;
            }
        }
    }

    /// <summary>Tier 4: a grenade explosion (bigger); tier 5: an enormous one that spares the thrower.</summary>
    private void Explode(Vec2 position)
    {
        _exploded = true;
        Explosion prefab = SlipperSkill.ExplosionPrefab;
        if (prefab == null)
            return;
        bool big = ThrownTier >= 5;
        Fix size = Fix.Max((Fix)(big ? SlipperSettings.BigExplosionSize : SlipperSettings.ExplosionSize), (Fix)0.1f);
        Fix scale = _player != null ? _player.Scale : Fix.One;
        Explosion explosion = FixTransform.InstantiateFixed(prefab, position);
        explosion.GetComponent<IPhysicsCollider>().Scale = size * scale;
        explosion.PlayerOwnerId = OwnerId;
        if (big)
            explosion.canHurtOwner = false;
    }

    private static Vec2 ClosestOnSegment(Vec2 a, Vec2 b, Vec2 p)
    {
        Vec2 ab = b - a;
        Fix length2 = Vec2.SqrMagnitude(ab);
        if (length2 <= Fix.Zero)
            return a;
        Fix t = Fix.Max(Fix.Zero, Fix.Min(Fix.One, Vec2.Dot(p - a, ab) / length2));
        return a + ab * t;
    }

    /// <summary>Other players' active bodies, in an order that's the same on every machine.</summary>
    internal static List<PlayerCollision> Players(int owner) =>
        SceneScan.All<PlayerCollision>()
            .Where(b => b != null && !b.IsDestroyed && b.gameObject.activeInHierarchy && b.body != null && b.GetPlayerId() != owner &&
                        PlayerHandler.Get().GetPlayer(b.GetPlayerId()) is Player p && p.IsAlive &&
                        (b.GetComponent<SlimeController>() is not SlimeController s || s.hasSpawned))
            .OrderBy(b => b.GetPlayerId())
            .ThenBy(b => b.body.position.x.m_rawValue)
            .ThenBy(b => b.body.position.y.m_rawValue)
            .ToList();

    // --- Cooldown ---

    /// <summary>
    /// While holding, the cooldown waits (timer 0). While the slipper is away (thrown, stuck, lost) the timer runs but
    /// can't get full, so the icon shows it isn't ready; once picked up it finishes (at once if the time has passed).
    /// </summary>
    private void PinCooldown()
    {
        if (_caster == null || _caster.IsDestroyed || _slot < 0 || _slot >= _caster.abilityCooldownTimers.Length ||
            !ReferenceEquals(_caster.abilities[_slot], this))
            return;
        if (Holding)
        {
            _caster.abilityCooldownTimers[_slot] = Fix.Zero;
            return;
        }
        if (Slipper == Where.Home)
            return;
        Fix cap = GetCooldown() * (Fix)0.95f;
        if (_caster.abilityCooldownTimers[_slot] > cap)
            _caster.abilityCooldownTimers[_slot] = cap;
    }

    private void OnDestroy()
    {
        SlipperAura.Remove(this);
        if (Holding)
            Boost(false);
    }

    public override void ExitAbility(AbilityExitInfo info)
    {
    }

    public override Fix GetCooldown() => (Fix)SlipperSettings.AbilityCooldown;

    public override bool IsInstant() => true;

    public override bool IsCastable(Player player) => !Holding && Slipper == Where.Home;

    public override void UpdateCooldowns(PlayerBody playerBody)
    {
    }

    public override PlayerCollision GetPlayerCollision() => null;

    public override SlimeController GetSlimeController() => _caster;
}
