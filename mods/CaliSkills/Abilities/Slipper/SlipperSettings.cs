using System.ComponentModel;

namespace CaliSkills.Abilities.Slipper;

/// <summary>Mom slipper tuning (CustomRules ability stats; read live).</summary>
internal static class SlipperSettings
{
    [Description("Seconds before it can be used again (counted from the throw; the slipper must be picked up too).")]
    public static float AbilityCooldown = 3.5f;

    [Category("Holding")]
    [Description("Speed multiplier while holding the slipper.")]
    public static float SpeedBoost = 1.1f;

    [Category("Holding")]
    [Description("Radius of the intimidating aura, in slime radii.")]
    public static float AuraRadius = 14f;

    [Category("Holding")]
    [Description("How hard the aura pushes players away when the holder moves towards them (white hole style: stronger closer in).")]
    public static float AuraPush = 120f;

    [Category("Holding")]
    [Description("Slipper length, in slime diameters.")]
    public static float SlipperSize = 2.4f;

    [Category("Throw")]
    [Description("Throw speed.")]
    public static float ThrowSpeed = 45f;

    [Category("Throw")]
    [Description("Gravity on the thrown slipper.")]
    public static float ThrowGravity = 25f;

    [Category("Tiers")]
    [Description("Seconds held for tier 2 (stun).")]
    public static float StunTierTime = 1f;

    [Category("Tiers")]
    [Description("Seconds held for tier 3 (kill).")]
    public static float KillTierTime = 3f;

    [Category("Tiers")]
    [Description("Seconds held for tier 4 (small explosion).")]
    public static float ExplosionTierTime = 5f;

    [Category("Tiers")]
    [Description("Seconds held for tier 5 (enormous explosion, harmless to the thrower).")]
    public static float BigExplosionTierTime = 15f;

    [Category("Effects")]
    [Description("Knockback of a tier 1 hit.")]
    public static float Knockback = 70f;

    [Category("Effects")]
    [Description("Seconds a tier 2 hit stuns.")]
    public static float StunDuration = 2f;

    [Category("Effects")]
    [Description("Tier 4 explosion size (1 = a grenade's).")]
    public static float ExplosionSize = 1f;

    [Category("Effects")]
    [Description("Tier 5 explosion size (1 = a grenade's).")]
    public static float BigExplosionSize = 7f;
}
