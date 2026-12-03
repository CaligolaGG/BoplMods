using System.Collections.Generic;
using System.Linq;
using BoplFixedMath;
using CaliSkills.Core;
using HarmonyLib;
using UnityEngine;

namespace CaliSkills.Abilities.Banana;

/// <summary>
/// The banana peels on the map (scene object, created with the first peel: gone with the level), one per player.
/// - Put down by the Banana peel's throw (<see cref="PutDown"/>, a postfix on ThrowItem2.Fire, in the sim): on the
///   platform the thrower stands on (it can be any side of it: a slime upside down on a ceiling puts it on the
///   ceiling), else it drops from the thrower's center, falling (<see cref="BananaSettings.FallGravity"/>) until it
///   lands on a platform, where it sticks; into the water or off the map, it's gone. A player's new peel replaces the old.
/// - Stuck to a platform it keeps its place on the platform's outline (it moves and turns with it; gone if the
///   platform is). A player whose body touches it (<see cref="BananaSettings.PeelSize"/>) slips
///   (<see cref="BananaSlip"/>); the peel is then gone (<see cref="BananaSettings.RemoveOnSlip"/>). Its owner too
///   (<see cref="BananaSettings.SlipOnOwnPeel"/>), but only after having stepped off it once: it's put down right
///   under them.
/// Sim code: Fix math, peels in owner id order, players in id/position order; the sprites are placed in LateUpdate.
/// </summary>
internal sealed class BananaPeels : MonoUpdatable
{
    private sealed class Peel
    {
        public int Owner;
        public Fix Size;
        public bool Stuck;
        public StickyRoundedRectangle Platform;
        public Fix Local;
        public Vec2 Position;
        public Vec2 Normal = Vec2.up;
        public Vec2 Velocity;

        /// <summary>The owner can slip on it (<see cref="BananaSettings.SlipOnOwnPeel"/>) only once they've stopped touching it since putting it down.</summary>
        public bool OwnerArmed;

        // Visuals.
        public SpriteRenderer Renderer;
        public SpriteRenderer SortingReference;
    }

    private static BananaPeels _instance;
    private readonly SortedDictionary<int, Peel> _peels = new();
    private readonly List<int> _ids = new();

    private void Awake()
    {
        Updater.RegisterUpdatable(this);
    }

    public override void Init()
    {
    }

    /// <summary>The Banana peel's throw puts its peel down.</summary>
    [HarmonyPatch(typeof(ThrowItem2), nameof(ThrowItem2.Fire))]
    private static class PutDown
    {
        private static void Postfix(ThrowItem2 __instance)
        {
            if (__instance.GetComponent<BananaMarker>() != null)
                Place(__instance);
        }
    }

    /// <summary>
    /// No holding the peel like a grenade: the press counts as released at once, so ThrowItem2 throws as soon as its
    /// wind-up reaches the loop (sim, synced input only).
    /// </summary>
    [HarmonyPatch(typeof(ThrowItem2), nameof(ThrowItem2.UpdateSim))]
    private static class NoHolding
    {
        private static void Prefix(ThrowItem2 __instance)
        {
            if (!__instance.hasInputtedFire && __instance.GetComponent<BananaMarker>() != null)
            {
                __instance.hasInputtedFire = true;
                __instance.FireInputTimeStamp = __instance.timePassed;
            }
        }
    }

    private static void Place(ThrowItem2 thrower)
    {
        Player owner = thrower.player;
        PlayerBody body = thrower.body;
        if (owner == null || body == null)
            return;

        var peel = new Peel
        {
            Owner = owner.Id,
            Size = Fix.Max((Fix)BananaSettings.PeelSize, (Fix)0.1f) * owner.Scale,
            Position = body.position,
            SortingReference = thrower.GetComponent<Ability>()?.GetSlimeController()?.spriteRen,
        };
        PlayerPhysics physics = thrower.physics;
        StickyRoundedRectangle ground = physics != null && physics.IsGrounded() ? physics.getAttachedGround() : null;
        if (ground != null && !ground.IsDestroyed)
            Stick(peel, ground, ground.LocalPlayerPosFromPos(body.position, Fix.Zero));

        if (_instance == null)
            _instance = new GameObject("CaliSkills.BananaPeels").AddComponent<BananaPeels>();
        _instance.Remove(owner.Id);
        _instance._peels[owner.Id] = peel;
        AudioManager.Get()?.Play("throwSmallItem");
    }

    private static void Stick(Peel peel, StickyRoundedRectangle platform, Fix local)
    {
        peel.Stuck = true;
        peel.Platform = platform;
        peel.Local = local;
        peel.Velocity = Vec2.zero;
        UpdateSurface(peel);
    }

    /// <summary>
    /// The peel's spot on its platform's outline now, and the platform's outward normal there (the platform's own
    /// surface normal: the same outline fraction with another radius is a different point, so it can't be used).
    /// </summary>
    private static void UpdateSurface(Peel peel)
    {
        Vec2 surface = peel.Platform.PositionFromLocalPlayerPos(peel.Local, Fix.Zero);
        Vec2 normal = peel.Platform.currentNormal(surface);
        peel.Position = surface;
        if (Vec2.Magnitude(normal) > (Fix)0.01f)
            peel.Normal = Vec2.NormalizedSafe(normal);
    }

    public override void UpdateSim(Fix simDeltaTime)
    {
        _ids.Clear();
        _ids.AddRange(_peels.Keys);
        foreach (int id in _ids)
        {
            if (!_peels.TryGetValue(id, out Peel peel))
                continue;
            Fix dt = GameTime.FixedDeltaTime(peel.Owner, simDeltaTime);
            if (!peel.Stuck)
            {
                if (!Fall(peel, dt))
                    Remove(id);
                continue;
            }
            if (peel.Platform == null || peel.Platform.IsDestroyed || !peel.Platform.gameObject.activeInHierarchy)
            {
                Remove(id);
                continue;
            }
            UpdateSurface(peel);
            if (Trip(peel) && BananaSettings.RemoveOnSlip)
                Remove(id);
        }
    }

    /// <summary>One tick of falling straight down; sticks to the first platform it reaches. False once it's lost.</summary>
    private static bool Fall(Peel peel, Fix dt)
    {
        if (dt <= Fix.Zero)
            return true;
        Fix maxSpeed = Fix.Max((Fix)BananaSettings.MaxFallSpeed, Fix.One);
        Fix vy = Fix.Max(peel.Velocity.y - (Fix)BananaSettings.FallGravity * dt, -maxSpeed);
        peel.Velocity = new Vec2(Fix.Zero, vy);
        Fix step = -vy * dt;
        if (step > Fix.Zero)
        {
            RaycastInformation hit = DetPhysics.Get().RaycastToClosestRoundedRect(peel.Position, Vec2.down, step);
            if (hit && hit.nearDist <= step)
            {
                StickyRoundedRectangle platform = hit.pp.fixTrans != null ? hit.pp.fixTrans.GetComponent<StickyRoundedRectangle>() : null;
                if (platform == null || platform.IsDestroyed)
                    return false;
                Stick(peel, platform, platform.LocalPlayerPosFromPos(hit.nearPos, Fix.Zero));
                return true;
            }
            peel.Position += Vec2.down * step;
        }
        return peel.Position.y > SceneBounds.WaterHeight;
    }

    private Vec2 HitCenter(Peel peel) => peel.Position + peel.Normal * (peel.Size * (Fix)0.2f);

    private static Fix HitRadius(Peel peel) => peel.Size * (Fix)0.44f;

    /// <summary>
    /// The first player (id, then position order) whose body touches the peel slips (its owner only once armed). True
    /// if one did.
    /// </summary>
    private bool Trip(Peel peel)
    {
        Vec2 center = HitCenter(peel);
        Fix reach = HitRadius(peel);
        List<PlayerCollision> touching = SceneScan.All<PlayerCollision>()
            .Where(b => b != null && !b.IsDestroyed && b.gameObject.activeInHierarchy && b.body != null &&
                        PlayerHandler.Get().GetPlayer(b.GetPlayerId()) is Player p && p.IsAlive)
            .Where(b =>
            {
                Fix radius = b.physics != null ? b.physics.radius : Fix.One;
                Fix d = reach + radius;
                return Vec2.SqrMagnitude(b.body.position - center) <= d * d;
            })
            .OrderBy(b => b.GetPlayerId())
            .ThenBy(b => b.body.position.x.m_rawValue)
            .ThenBy(b => b.body.position.y.m_rawValue)
            .ToList();

        // The owner stands on it when it's put down: it only counts for them once they've stepped off it.
        bool ownerTouching = touching.Any(b => b.GetPlayerId() == peel.Owner);
        bool ownerCanSlip = peel.OwnerArmed && BananaSettings.SlipOnOwnPeel;
        if (!ownerTouching)
            peel.OwnerArmed = true;

        foreach (PlayerCollision body in touching)
        {
            if (body.GetPlayerId() == peel.Owner && !ownerCanSlip)
                continue;
            SlimeController slime = body.GetComponent<SlimeController>();
            if (slime == null && body.GetComponent<Ability>() is Ability form && form != null)
                slime = form.GetSlimeController();
            if (slime != null && BananaSlip.Apply(slime))
                return true;
        }
        return false;
    }

    private void Remove(int id)
    {
        if (!_peels.TryGetValue(id, out Peel peel))
            return;
        _peels.Remove(id);
        if (peel.Renderer != null)
            Destroy(peel.Renderer.gameObject);
    }

    // --- Visuals ---

    private void LateUpdate()
    {
        foreach (Peel peel in _peels.Values)
        {
            if (peel.Renderer == null)
            {
                peel.Renderer = new GameObject("CaliSkills.BananaPeel").AddComponent<SpriteRenderer>();
                peel.Renderer.sprite = BananaSkill.PeelSprite;
            }
            float size = (float)peel.Size;
            Vector2 normal = ((Vector2)peel.Normal).normalized;
            Vector2 center = (Vector2)peel.Position + normal * (size * BananaSkill.PeelLift);
            float angle = Mathf.Atan2(normal.y, normal.x) * Mathf.Rad2Deg - 90f;
            Transform t = peel.Renderer.transform;
            t.SetPositionAndRotation(center, Quaternion.Euler(0f, 0f, angle));
            t.localScale = new Vector3(size, size, 1f);
            SpriteRenderer reference = peel.SortingReference;
            if (reference != null)
            {
                peel.Renderer.sortingLayerID = reference.sortingLayerID;
                peel.Renderer.sortingOrder = reference.sortingOrder - 1;
            }
            if (Hitboxes.Enabled)
                Hitboxes.Circle((Vector2)HitCenter(peel), (float)HitRadius(peel), peel.Renderer);
        }
    }

    private void OnDestroy()
    {
        foreach (Peel peel in _peels.Values)
        {
            if (peel.Renderer != null)
                Destroy(peel.Renderer.gameObject);
        }
        if (_instance == this)
            _instance = null;
    }
}
