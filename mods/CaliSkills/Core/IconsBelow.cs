using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CaliSkills.Core;

/// <summary>
/// Moves a slime's ability icons under it while something is drawn over its head (God's Wrath's bolt), like Chad mode
/// does: the game's own arrangement (each icon's fixed offset, applied every frame by <see cref="FollowTransform"/>),
/// moved down together until the top icon is below the slime's bottom (by 0.6 icon width). Visual only.
/// </summary>
internal static class IconsBelow
{
    private static readonly HashSet<SlimeController> Slimes = new();

    internal static void Set(SlimeController slime, bool below)
    {
        if (slime == null)
            return;
        if (below)
            Slimes.Add(slime);
        else
            Slimes.Remove(slime);
    }

    [HarmonyPatch(typeof(FollowTransform))]
    private static class Layout
    {
        private static readonly AccessTools.FieldRef<FollowTransform, Vector3> OffsetOf =
            AccessTools.FieldRefAccess<FollowTransform, Vector3>("PositionOffset");

        [HarmonyPostfix]
        [HarmonyPatch(nameof(FollowTransform.AlignPosition))]
        private static void AfterAlign(FollowTransform __instance) => Place(__instance);

        [HarmonyPostfix]
        [HarmonyPatch(nameof(FollowTransform.AlignPositionInstantly))]
        private static void AfterAlignInstantly(FollowTransform __instance) => Place(__instance);

        private static void Place(FollowTransform follow)
        {
            if (Slimes.Count == 0)
                return;
            AbilityReadyIndicator indicator = follow.GetComponent<AbilityReadyIndicator>();
            if (indicator == null)
                return;
            SlimeController slime = null;
            foreach (SlimeController candidate in Slimes)
            {
                if (candidate != null && !candidate.IsDestroyed && candidate.AbilityReadyIndicators != null &&
                    System.Array.IndexOf(candidate.AbilityReadyIndicators, indicator) >= 0)
                {
                    slime = candidate;
                    break;
                }
            }
            SpriteRenderer renderer = indicator.GetSpriteRen();
            if (slime == null || renderer == null || renderer.sprite == null)
                return;
            float width = renderer.sprite.bounds.size.x * (0.7f + indicator.extraScale);
            float top = float.MinValue;
            foreach (AbilityReadyIndicator other in slime.AbilityReadyIndicators)
            {
                FollowTransform otherFollow = other != null ? other.GetComponent<FollowTransform>() : null;
                if (otherFollow != null)
                    top = Mathf.Max(top, OffsetOf(otherFollow).y);
            }
            float radius = (float)slime.playerPhysics.radius;
            float shift = Mathf.Min(0f, -(radius + 0.6f * width) - top);
            Vector3 offset = OffsetOf(follow);
            Vector3 target = (Vector2)slime.body.position + new Vector2(offset.x, offset.y + shift);
            target.z = follow.transform.position.z;
            Rigidbody2D body = follow.GetComponent<Rigidbody2D>();
            if (body != null)
            {
                body.position = target;
                body.MovePosition(target);
            }
            follow.transform.position = target;
        }
    }
}
