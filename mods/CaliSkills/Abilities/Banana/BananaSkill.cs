using BoplFixedMath;
using CaliSkills.Abilities.Omae;
using CaliSkills.Core;
using UnityEngine;

namespace CaliSkills.Abilities.Banana;

/// <summary>
/// "Banana peel": a copy of the vanilla Grenade ability (ThrowItem2: hold, release to do the throw motion) with a peel
/// drawn in the hand. The throw puts a peel down (<see cref="BananaPeels"/>): on the platform the slime stands on (any
/// side, upside down too), or, in the air, it drops and sticks to the first platform it lands on. Another player who
/// touches it slips (<see cref="BananaSlip"/>). One peel per player: a new one replaces the old.
/// Skill vs ability: this class is the definition (name, icon, prefab), used once at start-up; the match logic is in
/// <see cref="BananaPeels"/> (placed by a postfix on ThrowItem2.Fire) and <see cref="BananaSlip"/>.
/// </summary>
internal sealed class BananaSkill : Skill
{
    private Ability _ability;

    /// <summary>The peel lying on a platform (Assets/banana_peel.png): 1 unit wide, pivot at its bottom.</summary>
    internal static Sprite PeelSprite { get; private set; }

    /// <summary>How far above the surface the sprite's pivot goes, as a fraction of its width (0 for the picture).</summary>
    internal static float PeelLift { get; private set; }

    /// <summary>Where the drawn fallback peel's bottom is, as a fraction of its size below its center.</summary>
    private const float DrawnPeelBottom = 0.38f;

    /// <summary>Diameter of the round icon picture, as a fraction of a vanilla icon's width.</summary>
    private const float IconFill = 0.9f;

    /// <summary>The slip sound (Assets/banana_slip.wav, the user's "BananaSlip_floraphonic.mp3" as 16-bit mono), or null.</summary>
    internal static AudioClip SlipSound { get; private set; }

    public override string Name => "Banana peel";

    // Nobody dies from a peel.
    public override bool IsOffensive => false;

    public override System.Type SettingsType => typeof(BananaSettings);

    public override void OnSettingsChanged() => ApplyBakedSettings();

    public override Sprite CreateIcon(NamedSpriteList abilityList)
    {
        Sprite reference = abilityList.sprites[2].sprite;
        try
        {
            return EmbeddedAssets.LoadRoundIconLike("banana_icon.png", reference, IconFill);
        }
        catch (System.Exception e)
        {
            Plugin.Log.LogError($"Banana peel icon not loaded, using the drawn one: {e.Message}");
            return SpriteFactory.LikeReference(reference, Name, PaintIcon);
        }
    }

    /// <summary>The user's banana peel picture (white background cut out), <paramref name="width"/> units wide; null if it can't be loaded.</summary>
    private static Sprite LoadPeel(float width, Vector2 pivot)
    {
        try
        {
            return EmbeddedAssets.LoadSprite("banana_peel.png", width, pivot);
        }
        catch (System.Exception e)
        {
            Plugin.Log.LogError($"Banana peel picture not loaded, using the drawn one: {e.Message}");
            return null;
        }
    }

    public override GameObject CreatePrefab(NamedSpriteList abilityList)
    {
        try
        {
            SlipSound = EmbeddedAssets.LoadWav("banana_slip.wav");
        }
        catch (System.Exception e)
        {
            Plugin.Log.LogWarning($"Banana peel: slip sound not loaded: {e.Message}");
        }

        // The picture's lowest points (the flap tips) sit a little above its bottom edge.
        PeelSprite = LoadPeel(1f, new Vector2(0.5f, 0.05f));
        PeelLift = 0f;
        if (PeelSprite == null)
        {
            PeelSprite = SpriteFactory.Square(256, 1f, "BananaPeel", (u, v) => Peel(u, v) ?? default);
            PeelLift = DrawnPeelBottom;
        }

        GameObject grenadePrefab = abilityList.sprites[abilityList.IndexOf("Grenade")].associatedGameObject;
        GameObject skill = Object.Instantiate(grenadePrefab, SkillRegistry.PrefabRoot);
        skill.name = Name;
        _ability = skill.GetComponent<Ability>();

        // Keep the hold-release flow and the throwing motion: no throw force, no recoil, no explosion.
        ThrowItem2 thrower = skill.GetComponent<ThrowItem2>();
        thrower.minThrowForce = Fix.Zero;
        thrower.maxThrowForce = Fix.Zero;
        thrower.knockback = Fix.Zero;
        thrower.isExplosiveGrenade = false;
        float grenadeSize = (float)(thrower.ItemPrefab.GetComponent<DPhysicsCircle>()?.radius ?? Fix.One) * 2.6f;
        // The item in the hand is invisible and removes itself once released (like Omae's); the peel is put down by
        // BananaPeels instead.
        thrower.ItemPrefab = CreateHandItemPrefab(thrower.ItemPrefab);

        // Child 0: the aim indicator (not needed: the peel goes where the slime is). Child 1: the grenade drawn in the
        // hand during the wind-up → a peel, at the grenade's size (the dummy's transform may be scaled).
        HideRenderers(thrower.transform.GetChild(0));
        SpriteRenderer handDummy = thrower.transform.GetChild(1).GetComponentInChildren<SpriteRenderer>(includeInactive: true);
        if (handDummy != null)
        {
            float dummyScale = Mathf.Abs(handDummy.transform.lossyScale.x / Mathf.Max(0.0001f, skill.transform.lossyScale.x));
            float handSize = grenadeSize / Mathf.Max(0.0001f, dummyScale);
            handDummy.sprite = LoadPeel(handSize, new Vector2(0.5f, 0.5f)) ??
                               SpriteFactory.Square(128, handSize, "BananaPeelHand", (u, v) => Peel(u, v) ?? default);
        }

        skill.AddComponent<BananaMarker>();
        ApplyBakedSettings();
        return skill;
    }

    private void ApplyBakedSettings()
    {
        if (_ability != null)
            _ability.Cooldown = (Fix)BananaSettings.AbilityCooldown;
    }

    private static void HideRenderers(Transform root)
    {
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(includeInactive: true))
            renderer.enabled = false;
    }

    /// <summary>ThrowItem2 needs an item to hold and release: an invisible tiny one that never explodes.</summary>
    private static BoplBody CreateHandItemPrefab(BoplBody grenadePrefab)
    {
        BoplBody item = Object.Instantiate(grenadePrefab, SkillRegistry.PrefabRoot);
        item.name = "BananaHandItem";
        foreach (MonoBehaviour behaviour in item.GetComponents<MonoBehaviour>())
        {
            if (behaviour is IGrenadeDetonation)
                Object.DestroyImmediate(behaviour);
        }
        item.GetComponent<Grenade>().timedExplosion = false;
        for (int i = item.transform.childCount - 1; i >= 0; i--)
            Object.DestroyImmediate(item.transform.GetChild(i).gameObject);
        SpriteAnimator animator = item.GetComponent<SpriteAnimator>();
        if (animator != null)
            Object.DestroyImmediate(animator);
        SpriteRenderer sprite = item.GetComponent<SpriteRenderer>();
        if (sprite != null)
            sprite.enabled = false;
        DPhysicsCircle circle = item.GetComponent<DPhysicsCircle>();
        if (circle != null)
            circle.radius = (Fix)0.05f;
        // Same behaviour as Omae's hand item: gone as soon as it's released.
        item.gameObject.AddComponent<OmaeHandItem>();
        return item;
    }

    // --- Drawing ---

    private static readonly Color32 Outline = new(70, 45, 15, 255);
    private static readonly Color32 Yellow = new(250, 214, 60, 255);
    private static readonly Color32 YellowLight = new(255, 236, 130, 255);
    private static readonly Color32 Brown = new(120, 80, 30, 255);
    private static readonly Color32 Background = new(120, 200, 120, 255);
    private static readonly Color32 IconRing = new(30, 30, 40, 255);

    /// <summary>
    /// Drawn fallback peel (if the picture can't be loaded) lying on the ground (bottom at <see cref="DrawnPeelBottom"/>
    /// below the center): three flaps drooping from the stem, brown tips. Null outside.
    /// </summary>
    internal static Color32? Peel(float u, float v)
    {
        float best = float.MaxValue;
        float along = 0f;
        bool light = false;
        // (center x, center y, half length, half width, angle in degrees)
        Flap(-0.2f, -0.27f, 0.25f, 0.075f, -18f, false);
        Flap(0.2f, -0.27f, 0.25f, 0.075f, 18f, false);
        Flap(0.03f, -0.1f, 0.21f, 0.075f, 80f, true);
        Flap(0f, -0.29f, 0.16f, 0.09f, 0f, true);
        if (best >= 1f)
            return null;
        if (best > 0.78f)
            return Outline;
        if (along > 0.8f)
            return Brown;
        return light ? YellowLight : Yellow;

        void Flap(float cx, float cy, float rx, float ry, float degrees, bool inner)
        {
            float a = degrees * Mathf.Deg2Rad;
            float dx = u - cx, dy = v - cy;
            float x = dx * Mathf.Cos(a) + dy * Mathf.Sin(a);
            float y = -dx * Mathf.Sin(a) + dy * Mathf.Cos(a);
            float d = Mathf.Sqrt(x * x / (rx * rx) + y * y / (ry * ry));
            if (d < best)
            {
                best = d;
                along = Mathf.Abs(x) / rx;
                light = inner;
            }
        }
    }

    private static Color32 PaintIcon(float u, float v)
    {
        Color32? peel = Peel(u / 0.85f, (v + 0.06f) / 0.85f);
        if (peel.HasValue)
            return peel.Value;
        float d = Mathf.Sqrt(u * u + v * v);
        if (d < 0.47f)
            return d > 0.45f ? IconRing : Background;
        return default;
    }
}

/// <summary>Marks the Banana peel's ThrowItem2 (the Fire postfix in <see cref="BananaPeels"/> looks for it).</summary>
public class BananaMarker : MonoBehaviour
{
}
