using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;

namespace CaliSkills.Abilities.Slipper;

/// <summary>
/// The intimidating aura of slimes holding a Mom slipper: other slimes can't walk into it. A prefix on
/// <see cref="PlayerPhysics.Move"/> (the slime's own movement from its stick/arrows) for slimes touching an aura:
/// on a platform, movement along it towards the aura's center is cancelled (input and grounded speed); in the air, the
/// horizontal input and self-imposed speed towards it are. Pushes, knockbacks, jumps and gravity still apply, and
/// ability forms (dash, roll...) aren't slimes, so movement abilities still get in. Sim code (Fix math).
/// </summary>
internal static class SlipperAura
{
    /// <summary>Slimes holding a slipper now, in the order they started (the same on every machine).</summary>
    private static readonly List<SlipperAbility> Holders = new();

    internal static void Add(SlipperAbility holder)
    {
        if (!Holders.Contains(holder))
            Holders.Add(holder);
    }

    internal static void Remove(SlipperAbility holder) => Holders.Remove(holder);

    [HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.Move))]
    private static class BlockWalkingIn
    {
        private static void Prefix(PlayerPhysics __instance, ref Vec2 inputVector)
        {
            if (Holders.Count == 0)
                return;
            SlimeController slime = __instance.GetComponent<SlimeController>();
            if (slime == null)
                return;
            int id = slime.GetPlayerId();
            PlayerBody body = slime.body;
            for (int i = Holders.Count - 1; i >= 0; i--)
            {
                SlipperAbility holder = Holders[i];
                if (holder == null || holder.IsDestroyed)
                {
                    Holders.RemoveAt(i);
                    continue;
                }
                if (!holder.Holding || holder.OwnerId == id || holder.Caster == null || holder.Caster.IsDestroyed)
                    continue;
                Vec2 toCenter = holder.AuraCenter - body.position;
                Fix reach = holder.AuraRadius + __instance.radius;
                if (Vec2.SqrMagnitude(toCenter) >= reach * reach)
                    continue;

                StickyRoundedRectangle ground = __instance.IsGrounded() ? __instance.getAttachedGround() : null;
                if (ground != null && !ground.IsDestroyed)
                {
                    Vec2 normal = Vec2.NormalizedSafe(ground.currentNormal(body));
                    var tangent = new Vec2(normal.y, -normal.x);
                    Fix inward = Vec2.Dot(tangent, toCenter);
                    if (__instance.groundedSpeed * inward > Fix.Zero)
                        __instance.groundedSpeed = Fix.Zero;
                    if (Vec2.Dot(inputVector, tangent) * inward > Fix.Zero)
                        inputVector = Vec2.zero;
                }
                else
                {
                    if (inputVector.x * toCenter.x > Fix.Zero)
                        inputVector = new Vec2(Fix.Zero, inputVector.y);
                    Vec2 own = body.selfImposedVelocity;
                    if (own.x * toCenter.x > Fix.Zero)
                        body.selfImposedVelocity = new Vec2(Fix.Zero, own.y);
                }
            }
        }
    }
}
