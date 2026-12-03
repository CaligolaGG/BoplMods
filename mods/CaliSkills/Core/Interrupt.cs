using CaliSkills.Abilities.Banana;
using CaliSkills.Abilities.Chickenator;
using CaliSkills.Abilities.Run;

namespace CaliSkills.Core;

/// <summary>
/// Effects that take a slime's control away (a Chickenator chicken, a slip on a Banana peel) first stop whatever it
/// was doing: <see cref="StopAll"/> ends a vanilla ability form and Run at once; the other skills of this pack stop
/// on their next tick because their "caster usable" checks ask <see cref="IsLocked"/>.
/// </summary>
internal static class Interrupt
{
    /// <summary>The slime is a chicken or slipping on a banana peel: skills it was using stop.</summary>
    internal static bool IsLocked(SlimeController slime) => ChickenCurse.IsChicken(slime) || BananaSlip.IsSlipping(slime);

    /// <summary>Ends the slime's ability form (if any) and its Run, before a control-taking effect starts.</summary>
    internal static void StopAll(SlimeController slime)
    {
        if (slime == null || slime.IsDestroyed)
            return;
        EndForm(slime);
        // Run puts back the exact speed it saved when it started: stopped before the effect changes the speed.
        if (slime.abilities == null)
            return;
        foreach (AbilityMonoBehaviour ability in slime.abilities)
        {
            if (ability is RunAbility run && run != null && !run.IsDestroyed)
                run.StopFromOtherAbility();
        }
    }

    /// <summary>
    /// A slime in a vanilla ability form (Bow, Rocket, Roll, Grenade...) leaves it through the form's own exit (its main
    /// <see cref="IAbilityComponent"/>.ExitAbility: the form tidies up, e.g. drops a held grenade, and gives the slime
    /// back where the form was, as when the ability ends by itself or leaves the map).
    /// </summary>
    internal static void EndForm(SlimeController slime)
    {
        if (slime == null || slime.IsDestroyed || !slime.isInAbility || slime.abilities == null)
            return;
        foreach (AbilityMonoBehaviour ability in slime.abilities)
        {
            if (ability is not Ability form || form == null || form.IsDestroyed || !form.gameObject.activeSelf)
                continue;
            IAbilityComponent main = form.GetComponent<IAbilityComponent>();
            if (main == null)
                continue;
            main.ExitAbility(default);
            return;
        }
    }
}
