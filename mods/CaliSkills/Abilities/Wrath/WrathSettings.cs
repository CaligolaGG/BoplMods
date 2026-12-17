using System.ComponentModel;

namespace CaliSkills.Abilities.Wrath;

/// <summary>God's Wrath tuning (CustomRules ability stats; read live).</summary>
internal static class WrathSettings
{
    [Description("Seconds before it can be used again (counted from when the last bolt has struck).")]
    public static float AbilityCooldown = 4.5f;

    [Category("Charge")]
    [Description("Seconds of holding for the strongest wrath (biggest, fastest bolts).")]
    public static float MaxHoldTime = 5f;

    [Category("Bolts")]
    [Description("Bolt width (units) with a tap.")]
    public static float MinBoltSize = 2f;

    [Category("Bolts")]
    [Description("Bolt width (units) at the full charge.")]
    public static float MaxBoltSize = 8f;

    [Category("Bolts")]
    [Description("Bolts per second with a tap.")]
    public static float MinChainSpeed = 3.5f;

    [Category("Bolts")]
    [Description("Bolts per second at the full charge.")]
    public static float MaxChainSpeed = 6f;

    [Category("Bolts")]
    [Description("How far past the edge of the screen the chain goes on, in units (the same whatever the charge).")]
    public static float OffscreenMargin = 8f;

    [Category("Bolts")]
    [Description("Bolts stop at the first platform below the sky (players under a platform are safe).")]
    public static bool StoppedByPlatforms = true;

    [Category("Bolts")]
    [Description("Distance between two bolts, in bolt widths (1 = side by side).")]
    public static float BoltSpacing = 1f;

    [Category("Bolts")]
    [Description("Seconds each bolt stays (and kills).")]
    public static float BoltDuration = 0.3f;
}
