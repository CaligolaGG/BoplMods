using System.ComponentModel;

namespace CaliSkills.Abilities.Banana;

/// <summary>
/// Tuning values for the Banana peel skill. These are the defaults: change them here and rebuild, or, with CustomRules,
/// as the lobby host in the rules menu (Abilities → right-click the skill; see Core/CustomRulesStats.cs). Every public
/// static float/int/bool field is a stat there, with its [Description] as hint. Every player uses the host's values.
/// </summary>
internal static class BananaSettings
{
    [Description("Seconds before the banana peel can be used again.")]
    public static float AbilityCooldown = 1f;

    [Category("Peel")]
    [Description("Size of the banana peel (units, scales with your size): how close a player must come to slip on it.")]
    public static float PeelSize = 3f;

    [Category("Peel")]
    [Description("Whether you can slip on your own peel too (once you've stepped off it after putting it down).")]
    public static bool SlipOnOwnPeel = true;

    [Category("Peel")]
    [Description("Whether a peel is gone once someone slipped on it (off: it stays until you put down a new one).")]
    public static bool RemoveOnSlip = true;

    [Category("Peel")]
    [Description("How fast a peel put down in the air falls (units per second², the same for everyone).")]
    public static float FallGravity = 150f;

    [Category("Peel")]
    [Description("Fastest a falling peel goes (units per second).")]
    public static float MaxFallSpeed = 60f;

    [Category("Slip")]
    [Description("Seconds a player spins after slipping: no moving, jumping or abilities meanwhile.")]
    public static float SpinDuration = 1.5f;

    [Category("Slip")]
    [Description("Knockback a slipping player gives the players it bumps into (like a pinball hit; 0 = none).")]
    public static float SlipKnockback = 80f;

    [Category("Slip")]
    [Description("Slowest a slipping player slides along the platform (units per second; faster if they were already faster).")]
    public static float MinSlideSpeed = 50f;
}
