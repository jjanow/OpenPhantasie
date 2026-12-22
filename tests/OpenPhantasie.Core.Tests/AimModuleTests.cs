using OpenPhantasie.Data;

namespace OpenPhantasie.Core.Tests;

/// <summary>T5: Phantasie III's Aim as an option in I and II (docs/plan/17-cross-game-modules.md section 4).</summary>
public class AimModuleTests
{
    private const string Id = "p3.aim";
    private const string Injury = "p3.body-part-injury";

    /// <summary>The given rolls in turn (clipped to the range asked for); counts them.</summary>
    private sealed class Rolls(params int[] values) : IRandomSource
    {
        public int Used { get; private set; }

        public int Next(int minInclusive, int maxExclusive) =>
            Math.Clamp(values[Math.Min(Used++, values.Length - 1)], minInclusive, maxExclusive - 1);
    }

    private static FeatureModuleSet On(GameId game = GameId.P1) =>
        FeatureModuleSet.ForGame(game, enable: [Id], injury: SharedInjuryLoader.Shipped);

    private static CombatEncounter Fight(FeatureModuleSet modules, int attack = 160,
        CharacterClass cls = CharacterClass.Fighter, int monsterHp = 500)
    {
        var party = new Party();
        party.Members.Add(new Character
        {
            Name = "A", Status = CharacterStatus.Ok, HpCur = 90, HpMax = 90, Level = 1, Class = cls,
            Stats = new CharacterStats(10, 10, 0, 10, 10, 10),
            Skills = new CharacterSkills(attack, 40, 0, 0, 0, 0, 0, 0), WeaponDamageA = 5,
        });
        var enc = new CombatEncounter(party) { Modules = modules, FirstMonsterId = 8 };
        enc.AddRank(new Monster { Id = 8, Name = "ORC", HitPoints = monsterHp, Defense = 0, AttackPower = 40, DamageField = 5 });
        enc.Prepare();
        return enc;
    }

    private static int Order(CombatEncounter enc, CombatChoice choice) => enc.Modules.Choose(
        new CombatOrderRequest(enc.Party.Members[0], enc.Prep[0], choice, 0, 0, 0, enc.Rules, enc), new Rolls(0));

    /// <summary>The member's packed order through the first module that owns it.</summary>
    private static void Act(CombatEncounter enc, int action, IRandomSource rng, List<string> log) =>
        Assert.Contains(enc.Modules.Modules.OfType<ICombatActionModule>(), m => m.TryResolve(enc, 0, action, rng, log));

    [Fact]
    public void OffInEveryPreset_AndOnlyIAndIICanSwitchItOn()
    {
        foreach (var game in Enum.GetValues<GameId>())
        {
            Assert.False(FeatureModuleSet.ForGame(game).IsEnabled(Id));
            foreach (var preset in Enum.GetValues<OptionPreset>().Where(p => p != OptionPreset.Custom))
                Assert.DoesNotContain(Id, GameOptions.ForPreset(game, preset).Modules);
        }
        Assert.Throws<NotSupportedException>(() => GameOptions.ForPreset(GameId.P3).WithModule(Id, true)); // its own combat has it
        Assert.Throws<NotSupportedException>(() => GameOptions.ForPreset(GameId.P4).WithModule(Id, true));
    }

    [Theory]
    [InlineData(GameId.P1)]
    [InlineData(GameId.P2)]
    public void Off_ThereIsNoOrder_AndTheFightIsTheOldOne(GameId game)
    {
        var plain = FeatureModuleSet.ForGame(game);
        Assert.DoesNotContain(CombatChoice.Aim, plain.CombatChoices);
        Assert.Throws<ArgumentOutOfRangeException>(() => Order(Fight(plain), CombatChoice.Aim));
        Assert.Null(plain.AsksRank(Fight(plain), 0, CombatChoice.Aim));

        // Switched on and off again, the rules are the preset's, and every roll and line of the fights is the same.
        var back = GameOptions.ForPreset(game).WithModule(Id, true).WithModule(Injury, false);
        Assert.Equal(GameOptions.ForPreset(game).Modules, back.Modules);
        foreach (var seed in new[] { 1, 77, 2026 })
            Assert.Equal(CombatTraceGoldenTests.RunFight(seed),
                CombatTraceGoldenTests.RunFight(seed, e => e.Modules = back.CreateModules(SharedInjuryLoader.Shipped)));
    }

    [Fact]
    public void OnButNotOrdered_TheFightIsTheInjuryModulesOwn()
    {
        foreach (var seed in new[] { 1, 77, 2026 })
            Assert.Equal(
                CombatTraceGoldenTests.RunFight(seed, e => e.Modules =
                    FeatureModuleSet.ForGame(GameId.P1, enable: [Injury], injury: SharedInjuryLoader.Shipped)),
                CombatTraceGoldenTests.RunFight(seed, e => e.Modules = On()));
    }

    [Fact]
    public void InjuryComesAndGoesWithIt()
    {
        var on = GameOptions.ForPreset(GameId.P2).WithModule(Id, true);
        Assert.Contains(Injury, on.Modules);
        Assert.DoesNotContain(Id, on.WithModule(Injury, false).Modules);
        Assert.Contains(Injury, on.WithModule(Id, false).Modules);
        Assert.DoesNotContain(Id, GameOptions.Restore(GameId.P1, "custom", null, ["p1.combat-orders", Id]).Modules);
        Assert.Contains(Id, GameOptions.Restore(GameId.P1, "custom", null, on.Modules).Modules);
        Assert.True(On().IsEnabled(Injury));
        Assert.False(FeatureModuleSet.ForGame(GameId.P1, enable: [Id], disable: [Injury]).IsEnabled(Id));
    }

    [Theory] // D3-013: from 150, else a THRUST; never a rank question
    [InlineData(149, CharacterClass.Fighter, false)]
    [InlineData(150, CharacterClass.Fighter, true)]
    [InlineData(150, CharacterClass.Thief, true)]
    public void AimNeeds150(int attack, CharacterClass cls, bool aims)
    {
        var enc = Fight(On(), attack, cls);
        Assert.Equal(CombatChoice.Aim, enc.Modules.CombatChoices[^1]);
        Assert.False(enc.Modules.AsksRank(enc, 0, CombatChoice.Aim));
        Assert.Equal(aims ? P3AimModule.Packed : CombatAction.Thrust(0), Order(enc, CombatChoice.Aim));
    }

    [OriginalDataTheory] // attack 160 / 2 = 80 %
    [InlineData(79, true)]
    [InlineData(80, false)]
    public void OneSwing_AtHalfTheAttackPercentage(int roll, bool hits)
    {
        var enc = Fight(On());
        var log = new List<string>();
        Act(enc, P3AimModule.Packed, new Rolls(roll, 50, 1), log);
        Assert.Equal(hits, enc.Ranks[0].Members[0].HitPoints < 500);
        Assert.Single(log, l => l.Contains(hits ? "HITS" : "MISSES"));
    }

    [Fact]
    public void TheDamageIsOneAttackSwings()
    {
        int Damage(int action)
        {
            var enc = Fight(On());
            Act(enc, action, new Rolls(0, 99, 99), []); // ATTACK's second swing misses
            return 500 - enc.Ranks[0].Members[0].HitPoints!.Value;
        }
        Assert.Equal(Damage(CombatAction.Attack(0)), Damage(P3AimModule.Packed));
        Assert.True(Damage(P3AimModule.Packed) < Damage(CombatAction.Thrust(0)));
    }

    [Fact]
    public void TheHitLocation_IsIIIsAimRow()
    {
        // Area roll 40: the head on the Aim row (40 %), a leg or an arm on the melee row.
        P3AreaState Head(int action)
        {
            var enc = Fight(On(), monsterHp: 30);
            enc.Prep[0].WeaponDamageEff = 50;
            Act(enc, action, new Rolls(0, 16, 40), []);
            return enc.Ranks[0].Members[0].Body![P3BodyArea.Head];
        }
        Assert.NotEqual(P3AreaState.Okay, Head(P3AimModule.Packed));
        Assert.Equal(P3AreaState.Okay, Head(CombatAction.Thrust(0)));
    }

    [Fact]
    public void AnArmBrokenSinceTheOrder_LosesTheBlow()
    {
        var enc = Fight(On());
        enc.Party.Members[0].BodyCondition = new P3BodyAreas { [P3BodyArea.RightArm] = P3AreaState.Broken }.ToCondition();
        enc.Prep[0].PackedAction = P3AimModule.Packed;
        new CombatResolver().ResolveRound(enc, new Rolls(0));
        Assert.Equal(500, enc.Ranks[0].Members[0].HitPoints);
        var whole = Fight(On());
        whole.Prep[0].PackedAction = P3AimModule.Packed;
        new CombatResolver().ResolveRound(whole, new Rolls(0));
        Assert.True(whole.Ranks[0].Members[0].HitPoints < 500); // the round loop runs the order
        Assert.NotEqual(P3AimModule.Packed, Order(enc, CombatChoice.Aim)); // and the next order is PARRY
    }
}
