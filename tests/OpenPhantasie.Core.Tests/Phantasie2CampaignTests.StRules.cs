using OpenPhantasie.Core;
using OpenPhantasie.Data;
using Xunit;

namespace OpenPhantasie.Core.Tests;

/// <summary>
/// s231, II's ST rules that differ from I's: the elemental stays loaded (towns.md section 10), a cast after a magic drain
/// works (FORMAT.md 7.3), and the ST's target list for monster spells (encounters.md, last section).
/// </summary>
public partial class Phantasie2CampaignTests
{
    private static GameSession WithElemental(GameOptions? options = null)
    {
        var s = WithParty(members: 6, options: options);
        s.OpenGuild();
        Assert.True(s.TryAddElemental(0, out var err), err);
        s.LeaveGuild();
        return s;
    }

    [OriginalDataFact]
    public void TownEntry_II_KeepsTheElemental_AndEveryMemberAges()
    {
        var s = WithElemental();
        var elemental = s.Party.Elemental!;
        var clock = elemental.AgeClock;
        Assert.True(s.LeaveTown());
        foreach (var m in s.Party.Members)
            (m.Lifespan, m.AgeClock, m.HasAged) = (1000, 800, false);
        s.EnterTown(2);

        Assert.Same(elemental, s.Party.Elemental);
        Assert.False(s.Party.ElementalSummoned);
        Assert.Equal(2, elemental.CurrentTown);
        Assert.Equal(clock, elemental.AgeClock); // no travel time passed: no units
        Assert.Equal(6, s.Party.Members.Count);
        Assert.All(s.Party.Members, m => Assert.True(m.HasAged, m.Name)); // I skips the last one (OV1 0x19dc)
    }

    [OriginalDataFact]
    public void ApplyTownEntry_ElementalStays_GetsTheAgeUnits()
    {
        var s = WithElemental();
        var clock = s.Party.Elemental!.AgeClock;
        Aging.ApplyTownEntry(s.Party, 3, ageUnits: 5, elementalStays: true);
        Assert.Equal((clock + 5, 3), (s.Party.Elemental!.AgeClock, s.Party.Elemental.CurrentTown));
    }

    [OriginalDataFact]
    public void PartyDefeat_II_KeepsTheElementalLoaded_WithTheHpItHad()
    {
        var s = WithElemental();
        var elemental = s.Party.Elemental!;
        Assert.True(s.LeaveTown());
        s.BeginWildernessCombat(0);
        s.Combat!.AddSummonedMember(elemental);
        elemental.HpCur = 3;
        foreach (var m in s.Party.Members)
        {
            m.Level = 10; // resurrected
            m.Status = CharacterStatus.Dead;
            if (m != elemental)
                m.HpCur = 0;
        }
        s.ResolveCombatRound();
        Assert.True(s.PartyDefeatPending);
        var result = s.ResolvePartyDefeat();
        Assert.Equal(6, result.Fates.Count); // the elemental is not judged (0x12680)
        Assert.Same(elemental, s.Party.Elemental);
        Assert.False(s.Party.ElementalSummoned);
        Assert.Equal(3, elemental.HpCur);
    }

    [OriginalDataFact]
    public void CombatCast_II_AfterADrain_WorksAndMagicStopsAtZero()
    {
        var s = WithParty(members: 4);
        Assert.True(s.LeaveTown());
        s.BeginWildernessCombat(0);
        var caster = s.Party.Members[0];
        caster.SpellsKnown[SpellId.QuicknessIv] = 1;
        (caster.MagicMax, caster.MagicCur) = (20, 1); // drained after the order
        Assert.True(Magic.MagicPointCost(SpellId.QuicknessIv, SpellSlots.For(s.Options)) > 1);
        var log = new List<string>();
        var r = SpellCaster.ResolveCombatCast(s.Combat!, 0, CombatAction.CastSpell(SpellId.QuicknessIv), new SeededDosRandomSource(1), log);
        Assert.True(r.Success, r.Message);
        Assert.Equal(0, caster.MagicCur);
        Assert.DoesNotContain(log, l => l.Contains("FAILS", StringComparison.OrdinalIgnoreCase));

        Assert.False(GameTables.Load(GameId.P1).Rules.CombatMagicFloorsAtZero); // I and III: the cast fails
        Assert.False(GameTables.Load(GameId.P3).Rules.CombatMagicFloorsAtZero);
    }

    [OriginalDataTheory]
    [InlineData("manual", 99, 5)] // any living member
    [InlineData("st", 99, 4)]     // 0x9310: list[99 * 5 / 100] until the round's first monster attack
    [InlineData("st", 100, 5)]    // rand / 327 = 100: list[5]
    public void MonsterSpellTarget_II(string value, int roll, int hit)
    {
        var s = WithParty(members: 6, options: GameOptions.ForPreset(GameId.P2).With("p2.monster-spell-target", value));
        Assert.True(s.LeaveTown());
        s.BeginWildernessCombat(0);
        var party = s.Party;
        foreach (var m in party.Members)
            (m.HpMax, m.HpCur) = (50, 50);
        party.DosLiving.OrdersPhase(party.Members);
        var mage = new Monster { Name = "MAGE", HitPoints = 20, Level = 1, Specials = [1, 1, 1] };
        var rng = value == "st" ? new Words(0, W(roll), W(50)) : new Words(0, roll, 50);
        MonsterSpecials.Use(s.Combat!, s.Combat!.Ranks[0], mage, rng, []);
        Assert.Equal([hit], Enumerable.Range(0, 6).Where(i => party.Members[i].HpCur != 50));
        Assert.Equal(50 - 6, party.Members[hit].HpCur); // 50 * 12 / 100
    }

    [OriginalDataFact]
    public void MonsterSpellTarget_II_StIsTheOriginalPreset_ManualTheDefault_AndSummonWritesTheList()
    {
        Assert.Equal("manual", GameOptions.ForPreset(GameId.P2).Get("p2.monster-spell-target"));
        var original = GameOptions.ForPreset(GameId.P2, OptionPreset.Dos);
        Assert.Equal("st", original.Get("p2.monster-spell-target"));

        var s = WithElemental(original);
        Assert.True(s.LeaveTown());
        s.BeginWildernessCombat(0);
        s.Party.DosLiving.OrdersPhase(s.Party.Members);
        Assert.True(CombatSpells.SummonElemental(s.Combat!));
        Assert.Equal(6, s.Party.DosLiving.Word); // 0x840a: W + 1 = the elemental's entry
        Assert.Equal(DosLivingList.ElementalSlot, s.Party.DosLiving.Entry(6));
    }
}
