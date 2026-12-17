using System;
using System.Collections.Generic;
using System.Linq;
using BoplFixedMath;
using CaliSkills.Core;

namespace CaliSkills.Abilities.Wrath;

/// <summary>
/// God's Wrath: an instant ability (the slime stays a slime; it only looks like the Gust's caster, see
/// <see cref="WrathVisuals"/>).
/// - Holding charges it (up to <see cref="WrathSettings.MaxHoldTime"/>): the slime stays in place (input suppressed, no
///   gravity in the air, like the Charge), the cooldown timer is pinned to 0.
/// - Released: the side is the aim's (else the movement's, else the facing); bolts strike one after the other, the
///   first next to the caster, each <see cref="WrathSettings.BoltSpacing"/> widths further, up to
///   <see cref="WrathSettings.OffscreenMargin"/> past the edge of the screen (<see cref="ScreenHalfWidth"/>; never past
///   the camera bounds), whatever the charge. Width and rate are lerped from min to max by the charge. Each bolt is a column from the top
///   of the screen down to the first platform (<see cref="WrathSettings.StoppedByPlatforms"/>) or the bottom, lethal for <see cref="WrathSettings.BoltDuration"/>: every other player's body
///   (slime or ability form) touching it is killed. The chain goes on even if the caster dies or moves.
/// - Interrupted while charging (ability form, death, chicken, banana slip): nothing strikes.
/// Sim code: inputs, Fix math, players in id/position order.
/// </summary>
public class WrathAbility : AbilityMonoBehaviour
{
    internal sealed class Bolt
    {
        public int Index;
        public Fix X;
        public Fix Width;
        public Fix Age;

        /// <summary>Where the bolt ends: the first platform under the sky (if stopped by platforms), else the bottom.</summary>
        public Fix Bottom;
    }

    private SlimeController _caster;
    private Player _player;
    private int _slot = -1;
    private bool _inputWasSuppressed;
    private bool _gravityWasOn = true;

    // The chain.
    private bool _chaining;
    private int _side;
    private Fix _nextX;
    private Fix _width;
    private Fix _interval;
    private Fix _untilNext;
    private Fix _endX;
    private Fix _stepX;

    internal bool Charging { get; private set; }

    internal Fix HoldTime { get; private set; }

    /// <summary>The bolts striking now, oldest first.</summary>
    internal readonly List<Bolt> Bolts = new();

    /// <summary>How many bolts have struck since the round started (visuals: a new one plays the clap).</summary>
    internal int BoltCount { get; private set; }

    /// <summary>Counts releases (visuals: the exit animation).</summary>
    internal int ReleaseCount { get; private set; }

    internal SlimeController Caster => _caster;

    internal int OwnerId => _player != null ? _player.Id : -1;

    /// <summary>The charge, 0..1.</summary>
    internal Fix Charge01 => Fix.Min(Fix.One, HoldTime / Fix.Max((Fix)WrathSettings.MaxHoldTime, (Fix)0.01f));

    internal static Fix Top => SceneBounds.Camera_YMax + (Fix)5L;

    internal static Fix Bottom => SceneBounds.Camera_YMin - (Fix)5L;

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
        if (_caster == null || _player == null || Charging || _chaining)
            return;

        Charging = true;
        HoldTime = Fix.Zero;
        _inputWasSuppressed = _caster.suppressInput;
        _caster.suppressInput = true;
        _gravityWasOn = _caster.playerPhysics.ApplyGravity;
        _caster.playerPhysics.ApplyGravity = false;
        if (!_caster.playerPhysics.IsGrounded())
        {
            _caster.body.selfImposedVelocity = Vec2.zero;
            _caster.body.externalVelocity = Vec2.zero;
        }
    }

    public override void UpdateSim(Fix simDeltaTime)
    {
        Fix dt = _player != null ? GameTime.FixedDeltaTime(_player.Id, simDeltaTime) : simDeltaTime;
        if (Charging)
            UpdateCharging(dt);
        if (_chaining || Bolts.Count > 0)
            UpdateChain(dt);
        if ((Charging || _chaining) && _caster != null && !_caster.IsDestroyed && _slot >= 0 &&
            _slot < _caster.abilityCooldownTimers.Length)
            _caster.abilityCooldownTimers[_slot] = Fix.Zero; // the cooldown starts once the last bolt has struck
    }

    private bool CasterUsable() =>
        _caster != null && !_caster.IsDestroyed && _caster.isActiveAndEnabled && !_caster.isInAbility && _player.IsAlive &&
        !Interrupt.IsLocked(_caster); // a chicken / slipping on a banana: whatever was going on stops

    private void UpdateCharging(Fix dt)
    {
        if (!CasterUsable())
        {
            StopCharging();
            return;
        }
        _caster.suppressInput = true;
        _caster.playerPhysics.ApplyGravity = false;
        if (!_caster.playerPhysics.IsGrounded())
        {
            _caster.body.selfImposedVelocity = Vec2.zero;
            _caster.body.externalVelocity *= (Fix)0.8f;
        }
        HoldTime += dt;
        if (!_player.AbilityButtonIsDown(_slot))
            Release();
    }

    private void StopCharging()
    {
        Charging = false;
        if (_caster != null && !_caster.IsDestroyed)
        {
            _caster.suppressInput = _inputWasSuppressed;
            _caster.playerPhysics.ApplyGravity = _gravityWasOn;
        }
    }

    private void Release()
    {
        Fix charge = Charge01;
        StopCharging();
        ReleaseCount++;

        Fix aim = _player.AimVector().x;
        if (Fix.Abs(aim) < (Fix)0.2f)
            aim = _player.InputVector().x;
        _side = Fix.Abs(aim) >= (Fix)0.2f ? (aim > Fix.Zero ? 1 : -1) : (_caster.isFacingRight() ? 1 : -1);

        _width = Fix.Max(Lerp((Fix)WrathSettings.MinBoltSize, (Fix)WrathSettings.MaxBoltSize, charge), (Fix)0.2f);
        Fix rate = Fix.Max(Lerp((Fix)WrathSettings.MinChainSpeed, (Fix)WrathSettings.MaxChainSpeed, charge), (Fix)0.5f);
        _interval = Fix.One / rate;
        Fix step = _width * Fix.Max((Fix)WrathSettings.BoltSpacing, (Fix)0.1f);
        // The first bolt right next to the caster (its edge at the slime's side), then outward.
        _nextX = _caster.body.position.x + (Fix)_side * (_caster.playerPhysics.radius + _width / (Fix)2L);
        _untilNext = Fix.Zero;
        _chaining = true;
        _stepX = step;
        // Up to a little past the edge of the screen on that side (not from the caster, not scaled by the charge),
        // never past the level's camera bounds.
        Fix edge = ScreenHalfWidth() + Fix.Max((Fix)WrathSettings.OffscreenMargin, Fix.Zero);
        _endX = _side > 0 ? Fix.Min(edge, SceneBounds.Camera_XMax) : Fix.Max(-edge, SceneBounds.Camera_XMin);
    }

    private void UpdateChain(Fix dt)
    {
        // Old bolts fade out.
        for (int i = Bolts.Count - 1; i >= 0; i--)
        {
            Bolts[i].Age += dt;
            if (Bolts[i].Age > (Fix)WrathSettings.BoltDuration)
                Bolts.RemoveAt(i);
        }

        if (_chaining)
        {
            _untilNext -= dt;
            while (_untilNext <= Fix.Zero && _chaining)
            {
                // Done once a bolt would start past the end of the range.
                Fix nearEdge = _nextX - (Fix)_side * (_width / (Fix)2L);
                if ((Fix)_side * (nearEdge - _endX) > Fix.Zero)
                {
                    _chaining = false;
                    break;
                }
                var bolt = new Bolt { Index = BoltCount, X = _nextX, Width = _width, Age = Fix.Zero };
                UpdateBottom(bolt);
                Bolts.Add(bolt);
                BoltCount++;
                _nextX += (Fix)_side * _stepX;
                _untilNext += _interval;
            }
        }

        if (Bolts.Count == 0)
            return;
        foreach (Bolt bolt in Bolts)
            UpdateBottom(bolt); // platforms move
        Strike();
    }

    /// <summary>The bolt comes down from the sky to the first platform under it (one ray down its middle), or to the bottom.</summary>
    private static void UpdateBottom(Bolt bolt)
    {
        bolt.Bottom = Bottom;
        if (!WrathSettings.StoppedByPlatforms)
            return;
        Fix length = Top - Bottom;
        RaycastInformation hit = DetPhysics.Get().RaycastToClosestRoundedRect(new Vec2(bolt.X, Top), Vec2.down, length);
        if (hit && hit.nearDist <= length)
            bolt.Bottom = hit.nearPos.y;
    }

    /// <summary>Every other player's body touching a bolt's column dies.</summary>
    private void Strike()
    {
        foreach (PlayerCollision target in Players(OwnerId))
        {
            Fix radius = target.physics != null ? target.physics.radius : Fix.One;
            Vec2 p = target.body.position;
            foreach (Bolt bolt in Bolts)
            {
                if (Fix.Abs(p.x - bolt.X) > bolt.Width / (Fix)2L + radius || p.y > Top + radius || p.y < bolt.Bottom - radius)
                    continue;
                target.killPlayer(OwnerId, spawnEffect: true, ignoreInvulnerability: false, CauseOfDeath.Other);
                break;
            }
        }
    }

    private static Fix Lerp(Fix a, Fix b, Fix t) => a + (b - a) * t;

    private static int _screenScene = -1;
    private static Fix _screenHalfWidth;

    /// <summary>
    /// Half the width of the screen's view, from its center (x = 0: the camera practically never moves sideways,
    /// PlayerAverageCamera.weight is 1e-7): the scene camera's widest zoom (<c>MAX_ZOOM</c>, an orthographic size) ×
    /// 16/9. The real camera differs per machine (frame rate, window), so only these scene settings, the same
    /// everywhere, are used in the sim. Cached per scene.
    /// </summary>
    internal static Fix ScreenHalfWidth()
    {
        int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
        if (scene == _screenScene)
            return _screenHalfWidth;
        _screenScene = scene;
        PlayerAverageCamera camera = UnityEngine.Object.FindObjectOfType<PlayerAverageCamera>();
        Fix zoom = camera != null ? (Fix)camera.MAX_ZOOM : (Fix)25L;
        _screenHalfWidth = zoom * (Fix)16L / (Fix)9L;
        Plugin.Log.LogInfo($"God's Wrath: screen half width {(float)_screenHalfWidth} (camera max zoom {(float)zoom}" +
                           $"{(camera == null ? ", camera not found" : "")}; level camera bounds {(float)SceneBounds.Camera_XMin}..{(float)SceneBounds.Camera_XMax}).");
        return _screenHalfWidth;
    }

    /// <summary>Other players' active bodies, in an order that's the same on every machine.</summary>
    private static List<PlayerCollision> Players(int owner) =>
        SceneScan.All<PlayerCollision>()
            .Where(b => b != null && !b.IsDestroyed && b.gameObject.activeInHierarchy && b.body != null && b.GetPlayerId() != owner &&
                        PlayerHandler.Get().GetPlayer(b.GetPlayerId()) is Player p && p.IsAlive &&
                        (b.GetComponent<SlimeController>() is not SlimeController s || s.hasSpawned))
            .OrderBy(b => b.GetPlayerId())
            .ThenBy(b => b.body.position.x.m_rawValue)
            .ThenBy(b => b.body.position.y.m_rawValue)
            .ToList();

    private void OnDestroy()
    {
        if (Charging)
            StopCharging();
    }

    public override void ExitAbility(AbilityExitInfo info)
    {
    }

    public override Fix GetCooldown() => (Fix)WrathSettings.AbilityCooldown;

    public override bool IsInstant() => true;

    public override bool IsCastable(Player player) => !Charging && !_chaining;

    public override void UpdateCooldowns(PlayerBody playerBody)
    {
    }

    public override PlayerCollision GetPlayerCollision() => null;

    public override SlimeController GetSlimeController() => _caster;
}
