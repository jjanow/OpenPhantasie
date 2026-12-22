using OpenPhantasie.Core;

namespace OpenPhantasie.Core.Tests;

/// <summary>T5: Phantasie III's party ranks as an option in I and II (docs/plan/17-cross-game-modules.md section 2).</summary>
public class PartyRanksModuleTests
{
    private const string Id = "p3.party-ranks";

    /// <summary>Always rolls <paramref name="value"/>, clipped to the range asked for.</summary>
    private sealed class FixedRoll(int value) : IRandomSource
    {
        public int Next(int minInclusive, int maxExclusive) => Math.Clamp(value, minInclusive, maxExclusive - 1);
    }

    private static Character Hero(string name, P3PartyRank rank, int attack = 50)
    {
        var c = new Character
        {
            Name = name, Status = CharacterStatus.Ok, HpCur = 90, HpMax = 90, Level = 1,
            Stats = new CharacterStats(10, 10, 0, 10, 10, 10),
            Skills = new CharacterSkills(attack, 0, 0, 0, 0, 0, 0, 0), WeaponDamageA = 5,
        };
        if (rank != P3PartyRank.Front)
            c.P3.Rank = rank;
        return c;
    }

    private static CombatEncounter Fight(FeatureModuleSet modules, params Character[] members)
    {
        var party = new Party();
        party.Members.AddRange(members);
        var enc = new CombatEncounter(party) { Modules = modules };
        enc.AddRank(new Monster { Name = "ORC", HitPoints = 500, Defense = 0, AttackPower = 40, DamageField = 5 });
        enc.Prepare();
        return enc;
    }

    [Fact]
    public void OffByDefault_InEveryGame_AndOnlyIAndIICanSwitchItOn()
    {
        foreach (var game in Enum.GetValues<GameId>())
            Assert.False(FeatureModuleSet.ForGame(game).IsEnabled(Id));
        foreach (var game in new[] { GameId.P1, GameId.P2 })
        {
            foreach (var preset in new[] { OptionPreset.Manual, OptionPreset.Dos, OptionPreset.Remaster })
                Assert.DoesNotContain(Id, GameOptions.ForPreset(game, preset).Modules);
            Assert.Equal(CombatChoice.ChangeRank, GameOptions.ForPreset(game).WithModule(Id, true).CreateModules().CombatChoices[^1]);
        }
        Assert.Throws<NotSupportedException>(() => GameOptions.ForPreset(GameId.P3).WithModule(Id, true)); // its own combat has them
        Assert.Throws<NotSupportedException>(() => GameOptions.ForPreset(GameId.P4).WithModule(Id, true));
    }

    [Fact]
    public void OneRank_GivesTheSameFightAsWithoutTheModule()
    {
        foreach (var seed in new[] { 1, 77, 2026 })
            Assert.Equal(CombatTraceGoldenTests.RunFight(seed),
                CombatTraceGoldenTests.RunFight(seed, e => e.Modules = FeatureModuleSet.ForGame(GameId.P1, enable: [Id])));
    }

    [Theory]
    [InlineData(P3PartyRank.Front, 79, true)] // average (2 + 0) / 2 = 1: +30 on a 50 % THRUST
    [InlineData(P3PartyRank.Front, 80, false)]
    [InlineData(P3PartyRank.Back, 19, true)] // −30
    [InlineData(P3PartyRank.Back, 20, false)]
    public void PartyMelee_TakesTheRankTerm(P3PartyRank rank, int roll, bool hits)
    {
        var other = rank == P3PartyRank.Front ? P3PartyRank.Back : P3PartyRank.Front;
        var enc = Fight(FeatureModuleSet.ForGame(GameId.P1, enable: [Id]), Hero("A", rank), Hero("B", other));
        CombatResolver.ResolvePartyMelee(enc, 0, CombatAction.Thrust(0), new FixedRoll(roll), []);
        Assert.Equal(hits, enc.Ranks[0].Members[0].HitPoints < 500);
    }

    [Fact]
    public void WithoutTheModule_AStoredRankDoesNothing()
    {
        var enc = Fight(FeatureModuleSet.PhantasieI, Hero("A", P3PartyRank.Front), Hero("B", P3PartyRank.Back));
        CombatResolver.ResolvePartyMelee(enc, 0, CombatAction.Thrust(0), new FixedRoll(50), []);
        Assert.Equal(500, enc.Ranks[0].Members[0].HitPoints);
        CombatResolver.ResolvePartyMelee(enc, 1, CombatAction.Thrust(0), new FixedRoll(49), []);
        Assert.True(enc.Ranks[0].Members[0].HitPoints < 500);
    }

    [Fact]
    public void MonsterMelee_TakesTheMembersRankTerm_InPercent()
    {
        var module = new P3PartyRanksModule();
        var enc = Fight(FeatureModuleSet.ForGame(GameId.P1, enable: [Id]), Hero("A", P3PartyRank.Front), Hero("B", P3PartyRank.Back));
        Assert.Equal(100 + 6 * 30, module.MonsterMelee(enc, enc.Ranks[0], enc.Party.Members[0], 100, CombatMath.MonsterMetricPerPercent));
        Assert.Equal(100 - 6 * 30, module.MonsterMelee(enc, enc.Ranks[0], enc.Party.Members[1], 100, CombatMath.MonsterMetricPerPercent));
    }

    [Fact]
    public void Transfer_StartsEveryoneFront()
    {
        var hero = Hero("A", P3PartyRank.Back);
        hero.SpellsKnown = new int[55];
        Assert.Equal(P3PartyRank.Front, TransferIIToI.Convert(hero).P3.Rank);
        Assert.Equal(P3PartyRank.Back, hero.P3.Rank);
    }
}
