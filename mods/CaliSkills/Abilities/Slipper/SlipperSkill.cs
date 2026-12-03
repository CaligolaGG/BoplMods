using BoplFixedMath;
using CaliSkills.Core;
using UnityEngine;

namespace CaliSkills.Abilities.Slipper;

/// <summary>
/// "Mom slipper": hold to carry a slipper (the slime keeps moving, a bit faster, with an intimidating aura other
/// players can't walk into), release to throw it; it sticks to the first wall it hits and must be picked up again. The
/// longer it was held, the worse the hit: knock, stun, kill, small explosion, enormous explosion.
/// Skill vs ability: this class is the definition (name, icon, prefab, shared sprites), used once at start-up; the match
/// behaviour is <see cref="SlipperAbility"/> (+ <see cref="SlipperAura"/>, drawn by <see cref="SlipperVisuals"/>).
/// </summary>
internal sealed class SlipperSkill : Skill
{
    private static readonly string[] TierFiles =
        { "slipper_blue.png", "slipper_green.png", "slipper_yellow.png", "slipper_orange.png", "slipper_red.png" };

    /// <summary>The slipper per tier (1..5 → index 0..4), toe up, pivot at the center; null entries if not loaded.</summary>
    internal static Sprite[] TierSprites { get; } = new Sprite[5];

    /// <summary>The grenade throw's animations (gEnter/gLoop/gExit, aEnter/aLoop/aExit), or null.</summary>
    internal static AnimationData ThrowAnimations { get; private set; }

    /// <summary>The throw form's own transform scale (its sprites are drawn at this × the player's scale).</summary>
    internal static float ThrowerScale { get; private set; } = 1f;

    /// <summary>Where the grenade is held in the hand (form local, × player scale; mirrored when facing right).</summary>
    internal static Vector2 GroundedHand { get; private set; } = new(0.4f, 0.6f);

    internal static Vector2 AirHand { get; private set; } = new(0.4f, 0.6f);

    /// <summary>The grenade's explosion (tier 4 and 5), or null.</summary>
    internal static Explosion ExplosionPrefab { get; private set; }

    /// <summary>A soft grey disc 1 unit across (the aura).</summary>
    internal static Sprite AuraSprite { get; private set; }

    public override string Name => "Mom slipper";

    public override bool IsOffensive => true;

    public override System.Type SettingsType => typeof(SlipperSettings);

    public override Sprite CreateIcon(NamedSpriteList abilityList)
    {
        Sprite reference = abilityList.sprites[2].sprite;
        try
        {
            return EmbeddedAssets.LoadRoundIconLike("slipper_icon.png", reference, 0.9f);
        }
        catch (System.Exception e)
        {
            Plugin.Log.LogError($"Mom slipper icon not loaded, using a drawn one: {e.Message}");
            return SpriteFactory.LikeReference(reference, Name, (u, v) => SpriteFactory.Ball(u, v, 0.45f));
        }
    }

    public override GameObject CreatePrefab(NamedSpriteList abilityList)
    {
        for (int i = 0; i < TierFiles.Length; i++)
        {
            try
            {
                TierSprites[i] = EmbeddedAssets.LoadSprite(TierFiles[i], 1f, new Vector2(0.5f, 0.5f));
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError($"Mom slipper: {TierFiles[i]} not loaded: {e.Message}");
            }
        }
        AuraSprite = SpriteFactory.Square(128, 1f, "SlipperAura", PaintAura);
        FindGrenade(abilityList);

        var go = new GameObject(Name);
        go.transform.SetParent(SkillRegistry.PrefabRoot, worldPositionStays: false);
        go.AddComponent<FixTransform>();
        go.AddComponent<SlipperAbility>();
        go.AddComponent<SlipperVisuals>();
        return go;
    }

    private static void FindGrenade(NamedSpriteList list)
    {
        int index = list.IndexOf("Grenade");
        GameObject prefab = index >= 0 ? list.sprites[index].associatedGameObject : null;
        ThrowItem2 thrower = prefab != null ? prefab.GetComponentInChildren<ThrowItem2>(includeInactive: true) : null;
        if (thrower == null)
        {
            Plugin.Log.LogWarning("Mom slipper: Grenade not found (no throw animation, no explosions).");
            return;
        }
        ThrowAnimations = thrower.animData;
        ThrowerScale = Mathf.Max(0.01f, Mathf.Abs(thrower.transform.localScale.y));
        if (thrower.groundedDummyPositions is { Length: > 0 } g)
            GroundedHand = (Vector2)g[g.Length - 1];
        if (thrower.airealDummyPositions is { Length: > 0 } a)
            AirHand = (Vector2)a[a.Length - 1];
        GrenadeExplode explode = thrower.ItemPrefab != null ? thrower.ItemPrefab.GetComponent<GrenadeExplode>() : null;
        ExplosionPrefab = explode != null ? explode.explosion : null;
        Plugin.Log.LogInfo($"Mom slipper: grenade throw found (form scale {ThrowerScale}, explosion {(ExplosionPrefab != null)}).");
    }

    /// <summary>The slipper sprite for a tier (1..5; 0 = tier 1's).</summary>
    internal static Sprite SpriteFor(int tier) => TierSprites[Mathf.Clamp(tier, 1, 5) - 1] ?? TierSprites[0];

    private static Color32 PaintAura(float u, float v)
    {
        float d = Mathf.Sqrt(u * u + v * v) / 0.5f;
        if (d >= 1f)
            return default;
        // Light inside, a stronger rim.
        float alpha = d > 0.93f ? 1f : Mathf.Lerp(0.35f, 0.6f, d * d);
        return new Color32(255, 255, 255, (byte)(255 * alpha));
    }

    internal static Fix Lerp(Fix a, Fix b, Fix t) => a + (b - a) * t;
}
