using OpenPhantasie.Data;
using static OpenPhantasie.Core.Tests.Phantasie3CampaignTests;

namespace OpenPhantasie.Core.Tests;

/// <summary>
/// III's Down members and the body's status (<c>combat-round.md</c> "Party actor", <c>body-areas.md</c> section 3): a Down
/// member casts, the injury line comes before "dies", and the night watch wakes a member to the body's status.
/// </summary>
public class P3BodyStatusFixTests
{
    /// <summary>Always the same roll, clipped to the range asked for.</summary>
    private sealed class Fixed(int value) : IRandomSource
    {
        public int Next(int minInclusive, int maxExclusive) => Math.Clamp(value, minInclusive, maxExclusive - 1);
    }

    private sealed class NoItems : IItemCatalog
    {
        public ItemCatalogEntry? Get(int itemId) => null;
        public int Count => 0;
    }

    private static P3Fight NewFight() => new()
    {
        HitLocations = SharedInjuryLoader.Shipped!.HitLocations, Items = new NoItems(), // III's own rows
    };

    private static void Hurt(Character c, P3BodyArea area, P3AreaState state)
    {
        c.BodyCondition = new P3BodyAreas { [area] = state }.ToCondition();
        P3BodyInjuryModule.SetAwake(c);
    }

    private static Character Healer(GameSession s)
    {
        var c = s.Party.Members[1];
        c.SpellsKnown[SpellId.HealingI] = 1;
        c.MagicCur = c.MagicMax = 20;
        return c;
    }

    [OriginalDataFact]
    public void ADownMember_Casts_AnOutOneDoesNot()
    {
        var s = WithParty();
        var healer = Healer(s);
        Hurt(healer, P3BodyArea.LeftLeg, P3AreaState.Broken);
        Assert.Equal(CharacterStatus.Down, healer.Status);
        var r = SpellCaster.CastOutOfCombat(s.Party, healer, SpellId.HealingI, s.Party.Members[0], new SeededDosRandomSource(1),
            CastLocation.Town, rules: s.Options);
        Assert.True(r.Success, r.Message);
        Assert.True(healer.MagicCur < 20);

        Hurt(healer, P3BodyArea.Head, P3AreaState.Broken);
        Assert.Equal(CharacterStatus.Out, healer.Status);
        Assert.Equal(-1, Magic.TrySpendMp(healer, SpellId.HealingI, out _, SpellSlots.PhantasieIII));
    }

    [OriginalDataTheory] // root 0x8d8a and the manual: "may not cast a spell ... if his Right Arm is Broken or Gone"
    [InlineData(P3BodyArea.RightArm, P3AreaState.Injured, true)]
    [InlineData(P3BodyArea.RightArm, P3AreaState.Broken, false)]
    [InlineData(P3BodyArea.RightArm, P3AreaState.Gone, false)]
    [InlineData(P3BodyArea.LeftArm, P3AreaState.Gone, true)]
    [InlineData(P3BodyArea.LeftLeg, P3AreaState.Gone, true)]
    [InlineData(P3BodyArea.Head, P3AreaState.Broken, false)]
    public void OutsideAFight_TheRightArmDecides(P3BodyArea area, P3AreaState state, bool casts)
    {
        var s = WithParty();
        var healer = Healer(s);
        Hurt(healer, area, state);
        var r = s.CastSpell(healer, SpellId.HealingI, s.Party.Members[0]);
        Assert.Equal(casts, r.Success);
        Assert.Equal(casts, healer.MagicCur < 20);
        if (!casts)
            Assert.Equal(GameText.S("core.p3.cannot_train"), r.Message);
    }

    [Fact]
    public void ADownMember_CastsInAFight()
    {
        var caster = new Character
        {
            Name = "C", Class = CharacterClass.Priest, HpCur = 20, HpMax = 20, MagicCur = 20, MagicMax = 20,
            Stats = new CharacterStats(10, 10, 10, 10, 10, 10), SpellsKnown = new int[57],
        };
        caster.SpellsKnown[SpellId.HealingI] = 1;
        Hurt(caster, P3BodyArea.RightLeg, P3AreaState.Gone);
        var party = new Party { Death = Phantasie3DeathRule.Instance };
        party.Members.Add(caster);
        var enc = new CombatEncounter(party)
        {
            Rules = GameOptions.ForPreset(GameId.P3), Modules = FeatureModuleSet.ForGame(GameId.P3), CampaignState = NewFight(),
        };
        enc.AddRank(new Monster { Id = 0, Name = "Wild Cat", HitPoints = 50 });
        enc.Prepare();
        Assert.Equal(CharacterStatus.Down, caster.Status);
        var r = SpellCaster.ResolveCombatCast(enc, 0, CombatAction.CastHealing(SpellId.HealingI, 0), new Fixed(0), []);
        Assert.True(r.Success, r.Message);
        Assert.True(caster.MagicCur < 20);
    }

    [Fact]
    public void AKillingHit_PrintsTheInjuryBeforeDies()
    {
        var hero = new Character
        {
            Name = "HERO", HpCur = 3, HpMax = 20, Stats = new CharacterStats(10, 10, 10, 10, 10, 10),
            BodyCondition = new P3BodyAreas().ToCondition(),
        };
        var party = new Party { Death = Phantasie3DeathRule.Instance };
        party.Members.Add(hero);
        var fight = NewFight();
        var enc = new CombatEncounter(party)
        {
            Rules = GameOptions.ForPreset(GameId.P3), Modules = FeatureModuleSet.ForGame(GameId.P3), CampaignState = fight,
        };
        enc.AddRank(new Monster { Id = 0, Name = "Wild Cat", HitPoints = 50 });
        enc.Prepare();
        var log = new List<string>();
        P3CombatModule.HitMember(enc, fight, hero, 10, new Fixed(0), log);
        Assert.Equal((CharacterStatus.Dead, 0), (hero.Status, hero.HpCur));
        Assert.Equal(3, log.Count); // takes damage, the injury, dies (root 0xbbb6)
        Assert.Equal(GameText.F("core.combat.x_takes_x_damage", "HERO", 10), log[0]);
        Assert.Equal(GameText.F("core.combat.x_dies", "HERO"), log[2]);
    }

    [OriginalDataFact]
    public void TheNightWatch_WakesADownMemberDown()
    {
        var s = WithParty();
        foreach (var m in s.Party.Members)
            m.Skills = m.Skills with { Listen = 200 }; // always hears
        Hurt(s.Party.Members[0], P3BodyArea.LeftLeg, P3AreaState.Broken);
        Phantasie3Campaign.NightWatch(s);
        Assert.Equal(CharacterStatus.Down, s.Party.Members[0].Status);
        Assert.All(s.Party.Members.Skip(1), m => Assert.Equal(CharacterStatus.Ok, m.Status));
    }
}
