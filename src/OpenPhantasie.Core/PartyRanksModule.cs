namespace OpenPhantasie.Core;

/// <summary>
/// Phantasie III's party ranks in Phantasie I and II (<see cref="FeatureModuleRegistry.PartyRanks"/>, T5;
/// <c>docs/plan/17-cross-game-modules.md</c> section 2): III's rule unchanged, <c>30 · (own rank − average rank)</c> percent
/// (<see cref="P3Combat.RankTerm"/>) on a member's hand-weapon chance and on a monster's melee chance against the member.
/// Spells, breath and thrown rocks don't use it (III: "Being at the back does not affect spells or bows"). Everyone starts
/// Front, so nothing changes until a member is moved with Change Rank in the order menu.
/// </summary>
public sealed class P3PartyRanksModule : ICombatActionModule, IHitChanceModule
{
    private static readonly CombatChoice[] MenuOrder = [CombatChoice.ChangeRank];

    public FeatureModuleDescriptor Descriptor => FeatureModuleRegistry.PartyRanks;

    /// <summary>Change Rank: not an order; the menu asks Front / Middle / Back (<see cref="GameSession.ChangeCombatRank"/>).</summary>
    public IReadOnlyList<CombatChoice> Choices => MenuOrder;

    public bool TryChoose(in CombatOrderRequest request, IRandomSource rng, out int packedAction)
    {
        packedAction = CombatAction.Cleared;
        return false;
    }

    public bool TryResolve(
        CombatEncounter encounter, int memberIndex, int packedAction, IRandomSource rng, List<string> log) => false;

    public int PartyMelee(CombatEncounter encounter, Character member, Monster target, int chance, int unit)
    {
        ArgumentNullException.ThrowIfNull(encounter);
        return chance + unit * P3CombatModule.RankTerm(member, encounter.Party);
    }

    public int MonsterMelee(CombatEncounter encounter, MonsterRank group, Character target, int chance, int unit)
    {
        ArgumentNullException.ThrowIfNull(encounter);
        return chance + unit * P3CombatModule.RankTerm(target, encounter.Party);
    }

    /// <summary>A character moving to another game starts Front again (III: new and transferred characters, D3-003).</summary>
    public static void ResetForTransfer(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (member.Phantasie3 is { } p3)
            p3.Rank = P3PartyRank.Front;
    }
}
