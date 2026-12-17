using CaliSkills.Core;
using UnityEngine;

namespace CaliSkills.Abilities.Wrath;

/// <summary>
/// "God's Wrath": hold to charge (the Gust's casting slime, a small thunderbolt in hand), release to call a chain of
/// lightning bolts from the sky, one after the other from the caster to the edge of the screen on the aimed side; they
/// kill every other slime they hit. The longer the hold, the bigger and faster the bolts.
/// Skill vs ability: this class is the definition (name, icon, prefab, shared assets found in the game), used once at
/// start-up; the match behaviour is <see cref="WrathAbility"/>, drawn by <see cref="WrathVisuals"/>.
/// </summary>
internal sealed class WrathSkill : Skill
{
    /// <summary>The Gust's slime animations ("castAir", "exit"; QuickSpell.animData), or null.</summary>
    internal static AnimationData CastAnimations { get; private set; }

    internal static float CastScale { get; private set; } = 1f;

    internal static Vector2 CastOffset { get; private set; }

    /// <summary>The Tesla coil's lightning (SimpleSparkNode.lightningPrefab), only read for its look; or null.</summary>
    internal static GameObject LightningPrefab { get; private set; }

    /// <summary>The lightning's length at x scale 1 (SimpleSparkNode.lightningLineLength).</summary>
    internal static float LightningBaseLength { get; private set; } = 1f;

    /// <summary>A small yellow thunderbolt (the one in the hand; the bolts too if the Tesla's isn't found), 1 unit tall.</summary>
    internal static Sprite BoltSprite { get; private set; }

    internal static AudioClip LoadingSound { get; private set; }

    internal static AudioClip ClapSound { get; private set; }

    public override string Name => "God's Wrath";

    public override bool IsOffensive => true;

    public override System.Type SettingsType => typeof(WrathSettings);

    public override Sprite CreateIcon(NamedSpriteList abilityList)
    {
        return SpriteFactory.LikeReference(abilityList.sprites[2].sprite, Name, PaintIcon);
    }

    /// <summary>The icon: the thunderbolt on a dark stormy disc with an outline.</summary>
    private static Color32 PaintIcon(float u, float v)
    {
        float d = Mathf.Sqrt(u * u + v * v);
        if (d >= 0.47f)
            return default;
        if (d > 0.445f)
            return new Color32(25, 30, 45, 255);
        Color32 bolt = PaintBolt(u / 0.82f, v / 0.82f);
        if (bolt.a > 0)
            return bolt;
        // Storm sky: dark blue-purple, lighter towards the top.
        float t = Mathf.Clamp01(0.5f + v);
        return new Color32((byte)(40 + 40 * t), (byte)(45 + 50 * t), (byte)(90 + 70 * t), 255);
    }

    public override GameObject CreatePrefab(NamedSpriteList abilityList)
    {
        LoadingSound = TryWav("wrath_loading.wav");
        ClapSound = TryWav("wrath_clap.wav");
        BoltSprite = SpriteFactory.Square(128, 1f, "WrathBolt", PaintBolt);
        FindGust(abilityList);
        FindTesla(abilityList);

        var go = new GameObject(Name);
        go.transform.SetParent(SkillRegistry.PrefabRoot, worldPositionStays: false);
        go.AddComponent<FixTransform>();
        go.AddComponent<WrathAbility>();
        go.AddComponent<WrathVisuals>();
        return go;
    }

    private static AudioClip TryWav(string file)
    {
        try
        {
            return EmbeddedAssets.LoadWav(file);
        }
        catch (System.Exception e)
        {
            Plugin.Log.LogWarning($"God's Wrath: {file} not loaded: {e.Message}");
            return null;
        }
    }

    private static void FindGust(NamedSpriteList list)
    {
        int index = list.IndexOf("Gust");
        GameObject prefab = index >= 0 ? list.sprites[index].associatedGameObject : null;
        QuickSpell spell = prefab != null ? prefab.GetComponentInChildren<QuickSpell>(includeInactive: true) : null;
        if (spell == null || spell.animData == null)
        {
            Plugin.Log.LogWarning("God's Wrath: Gust not found, the slime keeps its own look while charging.");
            return;
        }
        CastAnimations = spell.animData;
        CastScale = Mathf.Max(0.01f, Mathf.Abs(spell.transform.localScale.y));
        CastOffset = (Vector2)spell.EnterAbilityOffset;
        Plugin.Log.LogInfo($"God's Wrath: Gust animations found (form scale {CastScale}).");
    }

    private static void FindTesla(NamedSpriteList list)
    {
        foreach (NamedSprite entry in list.sprites)
        {
            PlaceSparkNode place = entry.associatedGameObject != null
                ? entry.associatedGameObject.GetComponentInChildren<PlaceSparkNode>(includeInactive: true)
                : null;
            SimpleSparkNode node = place != null && place.plantablePrefab != null
                ? place.plantablePrefab.GetComponent<SimpleSparkNode>()
                : null;
            if (node == null || node.lightningPrefab == null)
                continue;
            LightningPrefab = node.lightningPrefab;
            LightningBaseLength = Mathf.Max(0.01f, (float)node.lightningLineLength);
            Plugin.Log.LogInfo($"God's Wrath: Tesla coil lightning found ({LightningPrefab.name}, base length {LightningBaseLength}, " +
                               $"children {LightningPrefab.transform.childCount}).");
            return;
        }
        Plugin.Log.LogWarning("God's Wrath: Tesla coil lightning not found, the bolts are drawn.");
    }

    /// <summary>A zigzag thunderbolt, yellow with a dark outline ((u, v) in -0.5..0.5).</summary>
    private static Color32 PaintBolt(float u, float v)
    {
        // The bolt polygon (classic ⚡), in -0.5..0.5.
        Vector2[] poly =
        {
            new(0.08f, 0.46f), new(-0.22f, 0.02f), new(-0.02f, 0.02f), new(-0.12f, -0.46f),
            new(0.22f, 0.06f), new(0.02f, 0.06f), new(0.16f, 0.46f),
        };
        float d = Distance(poly, new Vector2(u, v), out bool inside);
        if (inside)
            return d < 0.025f ? new Color32(60, 40, 0, 255) : new Color32(255, 236, 80, 255);
        return d < 0.012f ? new Color32(60, 40, 0, 255) : default;
    }

    private static float Distance(Vector2[] poly, Vector2 p, out bool inside)
    {
        inside = false;
        float best = float.MaxValue;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[j], b = poly[i];
            if ((b.y > p.y) != (a.y > p.y) && p.x < (a.x - b.x) * (p.y - b.y) / (a.y - b.y) + b.x)
                inside = !inside;
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }
}
