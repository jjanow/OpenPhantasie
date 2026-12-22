namespace OpenPhantasie.Core;

/// <summary>
/// Phantasie III's Aim in Phantasie I and II (<see cref="FeatureModuleRegistry.Aim"/>, T5;
/// <c>docs/plan/17-cross-game-modules.md</c> section 4). III's rule with the values of D3-013: an attack percentage
/// (<c>@250</c>) of 150 or more, else a THRUST; one swing with the chance and the damage of one ATTACK swing (half the attack
/// percentage; III's damage modifier is ATTACK's too). What it buys is the hit location: III's Aim row, 57 % head or torso
/// (<see cref="DamageHit.Aimed"/>), so the module comes with <see cref="P3BodyInjuryModule"/>.
/// </summary>
public sealed class P3AimModule : ICombatActionModule
{
    private static readonly CombatChoice[] MenuOrder = [CombatChoice.Aim];

    /// <summary>III's packed Aim at rank 1; clear of every order I and II pack.</summary>
    public static readonly int Packed = P3CombatModule.Pack(new P3ActionChoice(P3Action.Aim, 1));

    public FeatureModuleDescriptor Descriptor => FeatureModuleRegistry.Aim;

    public IReadOnlyList<CombatChoice> Choices => MenuOrder;

    public bool TryChoose(in CombatOrderRequest request, IRandomSource rng, out int packedAction)
    {
        packedAction = CombatAction.Cleared;
        if (request.Choice != CombatChoice.Aim)
            return false;
        packedAction = request.Prep.WeaponHitEff < P3Combat.SlashMinimum ? CombatAction.Thrust(0) : Packed;
        return true;
    }

    public bool TryResolve(
        CombatEncounter encounter, int memberIndex, int packedAction, IRandomSource rng, List<string> log)
    {
        if (packedAction != Packed)
            return false;
        CombatResolver.ResolvePartyMelee(encounter, memberIndex, CombatAction.Attack(0), rng, log, aimed: true);
        return true;
    }

    /// <summary>Always at rank 1 (III), for a Thief too.</summary>
    public bool? AsksRank(CombatEncounter encounter, int memberIndex, CombatChoice choice) =>
        choice == CombatChoice.Aim ? false : null;
}
