namespace OpenPhantasie.Core;

/// <summary>
/// Phantasie III's spell list on the shared caster (T4): #1–12, 17–52 and 54 are I's spells (<c>FORMAT.md</c> §4.2) and
/// cast as I's, except Fireflash I–IV (#5–8), which <see cref="P3CombatModule"/> casts itself in a III fight (D3-075); III's own — #13–16 Arrow Flame I / P. Arrow Flame I / Arrow Flame II / P. Arrow Flame II (I's slots were
/// Strength I–IV), #53 (empty), #55 / #56 Accuracy / Party Accuracy and #57 Divine Aid (never castable,
/// <c>dungeon-events.md</c> §6) — do nothing on it: in a III fight <see cref="P3CombatModule"/> casts Arrow Flame #13–16
/// and Accuracy #55 / #56 itself (III's spell layout, <see cref="SpellSlots.PhantasieIII"/>: index = DOS slot, so
/// Accuracy costs 3 MP and Party Accuracy 4); outside a fight they are combat-only. Healing also cures body areas
/// (<see cref="P3BodyAreas.HealingCurePoints"/>).
/// </summary>
public static class P3Spells
{
    /// <summary>#55 Accuracy (0-based; DOS slot 54, root <c>0xca34</c>).</summary>
    public const int Accuracy = 54;

    /// <summary>#56 Party Accuracy (0-based; DOS slot 55, root <c>0xca46</c>).</summary>
    public const int PartyAccuracy = 55;

    /// <summary>0-based indices of III's own spells (spell number − 1).</summary>
    public static IReadOnlySet<int> OwnSpells { get; } = new HashSet<int> { 12, 13, 14, 15, 52, Accuracy, PartyAccuracy, 56 };

    /// <summary>True when <paramref name="rules"/> play III and <paramref name="spellIndex"/> is one of III's own spells.</summary>
    public static bool NotOnTheSharedCaster(GameOptions? rules, int spellIndex) =>
        rules?.Game == GameId.P3 && OwnSpells.Contains(spellIndex);

    /// <summary>Resurrection's CON floor in III (root <c>0x18b6</c>).</summary>
    public const int ResurrectionConFloor = 3;

    /// <summary>
    /// III's Resurrection (#44, root <c>0x18b6</c>) on the picked <paramref name="raised"/>, with no roll: HP 1, magic
    /// full, all six body areas Okay, CON − <c>rnd(2)</c> with a floor of 3 (III loses no CON at death, unlike I; the
    /// manual agrees).
    /// </summary>
    public static void AfterResurrection(GameOptions? rules, Character raised, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(raised);
        if (rules?.Game != GameId.P3)
            return;
        raised.HpCur = 1;
        raised.MagicCur = raised.MagicMax;
        raised.BodyCondition = new P3BodyAreas().ToCondition();
        raised.Status = CharacterStatus.Ok;
        raised.Stats = raised.Stats with
        {
            Con = Math.Max(ResurrectionConFloor, raised.Stats.Con - P3Dice.Rnd(rng, 2)),
        };
    }

    /// <summary>
    /// After a Healing I–IV cast in III (and in I / II with <c>p3.body-part-injury</c>; nobody has a body without it): the target's body areas take the tier's cure points (root <c>0x194d</c>, manual
    /// D3-031 order, D3-014 tier IV), and its status follows the body.
    /// </summary>
    public static void CureBody(GameOptions? rules, Character target, int spellIndex)
    {
        if (spellIndex > SpellId.HealingIv)
            return;
        P3BodyInjuryModule.Cure(target,
            P3BodyAreas.HealingCurePoints(spellIndex + 1, rules ?? GameOptions.ManualPhantasieI), rules);
    }

    /// <summary>
    /// III's Use Item on a potion (DOS root <c>0x94a5</c>, Amiga <c>0xec76</c>; <c>body-areas.md</c>): a Dead member refuses
    /// it and it is kept (string 417); Healing 1–10 gives n² HP and cures the body as Healing I–IV do (1–3, 4–6, 7–9, 10);
    /// Magic 1–10 gives 3n. Then the list closes up over it (I leaves a gap).
    /// </summary>
    public static MagicResult UsePotion(Character owner, Character target, int slot, GameOptions rules)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(target);
        if ((uint)slot >= (uint)owner.InventoryItemIds.Count)
            return MagicResult.Fail(GameText.S("core.magic.no_item_in_slot"));
        var id = owner.InventoryItemIds[slot];
        if (!Magic.IsPotion(id))
            return MagicResult.Fail(GameText.S("core.magic.not_a_potion"));
        if (target.Status == CharacterStatus.Dead)
            return MagicResult.Fail(GameText.S("core.p3.cannot_train")); // the same line as Training's refusal
        owner.InventoryItemIds.RemoveAt(slot);
        if (Magic.IsHealingPotion(id))
        {
            var gained = Magic.ApplyHealing(target, Magic.PotionHealingAmount(id));
            P3BodyInjuryModule.Cure(target, P3BodyAreas.PotionCurePoints(id - 100, rules), rules);
            return MagicResult.Ok(GameText.S("core.p3.potion_health_improves"), hpRestored: gained);
        }
        var restored = Math.Min(Math.Max(0, target.MagicMax - target.MagicCur), Magic.PotionMagicAmount(id));
        target.MagicCur += restored;
        return MagicResult.Ok(GameText.S("core.p3.potion_magic_restores"), mpRestored: restored);
    }
}
