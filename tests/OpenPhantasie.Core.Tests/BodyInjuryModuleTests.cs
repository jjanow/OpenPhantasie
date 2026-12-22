using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Core.Tests;

/// <summary>T5: Phantasie III's body-part injury as an option in I and II (docs/plan/17-cross-game-modules.md section 3).</summary>
public class BodyInjuryModuleTests
{
    private const string Id = "p3.body-part-injury";

    /// <summary>The given rolls in turn (clipped to the range asked for), then the last one again.</summary>
    private sealed class Rolls(params int[] values) : IRandomSource
    {
        private int _next;

        public int Next(int minInclusive, int maxExclusive) =>
            Math.Clamp(values[Math.Min(_next++, values.Length - 1)], minInclusive, maxExclusive - 1);
    }

    private static Character Hero(string name = "A", int hp = 90, CharacterClass cls = CharacterClass.Fighter) => new()
    {
        Name = name, Status = CharacterStatus.Ok, HpCur = hp, HpMax = 90, Level = 1, Class = cls,
        Stats = new CharacterStats(10, 10, 0, 10, 10, 10),
        Skills = new CharacterSkills(50, 40, 0, 0, 0, 0, 0, 0), WeaponDamageA = 5,
    };

    private static Character Hurt(P3BodyArea area, P3AreaState state, string name = "A")
    {
        var c = Hero(name);
        var body = new P3BodyAreas { [area] = state };
        c.BodyCondition = body.ToCondition();
        P3BodyInjuryModule.SetAwake(c);
        return c;
    }

    private static FeatureModuleSet On(params string[] more) =>
        FeatureModuleSet.ForGame(GameId.P1, enable: [Id, .. more], injury: SharedInjuryLoader.Shipped);

    private static CombatEncounter Fight(FeatureModuleSet modules, int monsterHp, params Character[] members)
    {
        var party = new Party();
        party.Members.AddRange(members);
        var enc = new CombatEncounter(party) { Modules = modules, FirstMonsterId = 8 };
        enc.AddRank(new Monster { Id = 8, Name = "ORC", HitPoints = monsterHp, Defense = 0, AttackPower = 40, DamageField = 5 });
        enc.Prepare();
        return enc;
    }

    private static Monster Orc(CombatEncounter enc) => enc.Ranks[0].Members[0];

    /// <summary>The orc's turn alone: ready, special gate, target, to-hit, then the damage and area rolls given.</summary>
    private static List<string> OrcHits(CombatEncounter enc, int damageRoll, int areaRoll) =>
        [.. new CombatResolver().ResolveRound(enc, new Rolls(0, 0, 0, 0, damageRoll, areaRoll)).Log.Select(l => l.Trim())];

    /// <summary>Member 0's THRUST on the orc: to-hit, then the damage and area rolls given (weapon 50: up to 47 damage).</summary>
    private static void Thrust(CombatEncounter enc, int damageRoll, int areaRoll)
    {
        enc.Prep[0].WeaponDamageEff = 50;
        CombatResolver.ResolvePartyMelee(enc, 0, CombatAction.Thrust(0), new Rolls(0, damageRoll, areaRoll), []);
    }

    [Fact]
    public void OffByDefault_AndTheFightIsUnchangedWithoutIt()
    {
        foreach (var game in Enum.GetValues<GameId>())
            Assert.False(FeatureModuleSet.ForGame(game).IsEnabled(Id));
        foreach (var game in new[] { GameId.P1, GameId.P2 })
            foreach (var preset in new[] { OptionPreset.Manual, OptionPreset.Dos, OptionPreset.Remaster })
                Assert.DoesNotContain(Id, GameOptions.ForPreset(game, preset).Modules);
        Assert.Throws<NotSupportedException>(() => GameOptions.ForPreset(GameId.P3).WithModule(Id, true));
        Assert.Throws<NotSupportedException>(() => GameOptions.ForPreset(GameId.P4).WithModule(Id, true));

        // The same fight, roll for roll (CombatTraceGoldenTests pins it to the original), and nobody gets a body.
        var enc = Fight(FeatureModuleSet.PhantasieI, 500, Hero(hp: 20));
        OrcHits(enc, 99, 1);
        Orc(enc).HitPoints = 60;
        Thrust(enc, 99, 1);
        Assert.True(enc.Party.Members[0].HpCur < 20 && Orc(enc).HitPoints is > 0 and < 60);
        Assert.Null(enc.Party.Members[0].BodyCondition);
        Assert.Null(Orc(enc).Body);
        Assert.Equal(CharacterStatus.Ok, enc.Party.Members[0].Status);
    }

    [OriginalDataFact]
    public void TheShippedOdds_AreIIIsTable()
    {
        using var p3 = System.Text.Json.JsonDocument.Parse(File.ReadAllText(
            Path.Combine(GameDataRepository.SharedDataPath, "..", "phantasie3", Phantasie3RuleTables.FileName)));
        var rows = p3.RootElement.GetProperty("body").GetProperty("hit_location_rows").EnumerateArray()
            .Select(r => r.GetProperty("cumulative").EnumerateArray().Select(v => v.GetInt32()).ToArray());
        var shared = SharedInjuryLoader.Shipped!;
        Assert.Equal(rows, shared.HitLocations.Rows.Select(r => r.ToArray()));
        Assert.Equal([67, 68], shared.Monsters[GameId.P1].Tall.Order());
        Assert.Equal([67, 68], shared.Monsters[GameId.P2].Tall.Order());
    }

    [Theory] // area roll 1 = the head on III's melee row; damage roll 0 = 1 point, 99 = 9 or 10
    [InlineData(4, 0, P3AreaState.Okay, CharacterStatus.Ok)] // 3 left / 1: a small hit rolls nothing
    [InlineData(3, 0, P3AreaState.Injured, CharacterStatus.Ok)]
    [InlineData(2, 0, P3AreaState.Broken, CharacterStatus.Out)]
    [InlineData(15, 99, P3AreaState.Gone, CharacterStatus.Dead)] // HP left, but no head
    public void AMemberIsHurt_ByTheSizeOfTheHit(int hp, int damageRoll, P3AreaState state, CharacterStatus status)
    {
        var enc = Fight(On(), 500, Hero(hp: hp));
        Orc(enc).DamageField = 15;
        OrcHits(enc, damageRoll, 1);
        var hero = enc.Party.Members[0];
        Assert.Equal(state, P3BodyAreas.Of(hero)[P3BodyArea.Head]);
        Assert.Equal(status, hero.Status);
        Assert.Equal(status == CharacterStatus.Dead, hero.HpCur == 0);
    }

    [OriginalDataFact]
    public void ABrokenLeg_IsDown_AndTheLinesReadInOrder()
    {
        var enc = Fight(On(), 500, Hero(hp: 2));
        Assert.Equal("A'S RIGHT LEG IS BROKEN", OrcHits(enc, 0, 35)[^1]);
        Assert.Equal(CharacterStatus.Down, enc.Party.Members[0].Status);
        var log = OrcHits(enc, 0, 1); // the last HP: the head goes, then the death line
        Assert.Equal("A'S HEAD IS GONE", log[^2]);
        Assert.Contains("DIES", log[^1]);
    }

    [Theory]
    [InlineData(DamageSource.MonsterSpecial)]
    [InlineData(DamageSource.PartySpell)]
    [InlineData(DamageSource.Trap)]
    [InlineData(DamageSource.PartyRock)]
    public void OnlyMeleeInjures(DamageSource source)
    {
        var enc = Fight(On(), 500, Hero(hp: 20));
        var member = enc.Party.Members[0];
        var module = new P3BodyInjuryModule(SharedInjuryLoader.Shipped);
        DamageHit Hit(DamageSource s) => new() { Encounter = enc, Party = enc.Party, Source = s, Rng = new Rolls(1), Member = member, Amount = 11 };
        Assert.False(module.AfterHpLoss(Hit(source), 20, []));
        Assert.Null(member.BodyCondition);
        Assert.True(module.AfterHpLoss(Hit(DamageSource.MonsterMelee), 20, []));
    }

    [Fact]
    public void AMonsterLosingItsHead_DiesAndPays_AndATallOneIsHitLow()
    {
        var enc = Fight(On(), 60, Hero());
        Thrust(enc, 99, 1);
        Assert.False(Orc(enc).IsAlive);

        enc = Fight(On(), 60, Hero());
        enc.FirstMonsterId = 67; // STORM GIANT: III's tall row starts at 0 % head, 5 % torso, 17 % right leg
        Thrust(enc, 99, 6);
        Assert.Equal(P3AreaState.Gone, Orc(enc).Body![P3BodyArea.RightLeg]);
        Assert.True(Orc(enc).IsAlive);
    }

    [Fact]
    public void OutActorsLoseTheirTurn_OnBothSides()
    {
        var enc = Fight(On(), 100, Hurt(P3BodyArea.Head, P3AreaState.Broken), Hero("B"));
        Assert.Equal(CharacterStatus.Out, enc.Party.Members[0].Status);
        Orc(enc).Body = new P3BodyAreas { [P3BodyArea.Torso] = P3AreaState.Broken };
        enc.SetAction(0, CombatAction.Thrust(0));
        var log = new CombatResolver().ResolveRound(enc, new Rolls(0)).Log; // 0: everyone who may act does
        Assert.Empty(log);
        Assert.Equal(CharacterStatus.Out, enc.Party.Members[0].Status);
    }

    [Fact]
    public void Chances_FollowIIIsManualRules()
    {
        var enc = Fight(On(), 500, Hurt(P3BodyArea.LeftLeg, P3AreaState.Broken), Hero("B"));
        var set = new P3BodyInjuryModule(SharedInjuryLoader.Shipped);
        Assert.Equal(10, set.PartyMelee(enc, enc.Party.Members[0], Orc(enc), 50, 1)); // a Down attacker: −40
        Assert.Equal(6 * 40, set.MonsterMelee(enc, enc.Ranks[0], enc.Party.Members[0], 6 * 20, 6)); // a Down target: doubled
        Assert.Equal(6 * 95, set.MonsterMelee(enc, enc.Ranks[0], enc.Party.Members[0], 6 * 60, 6)); // … up to 95 %
        Orc(enc).Body = new P3BodyAreas { [P3BodyArea.RightLeg] = P3AreaState.Gone };
        Assert.Equal(6 * 10, set.MonsterMelee(enc, enc.Ranks[0], enc.Party.Members[1], 6 * 50, 6));
        Assert.Equal(90, set.PartyMelee(enc, enc.Party.Members[1], Orc(enc), 45, 1));
        Orc(enc).StatusFlags |= MonsterStatusFlags.Asleep; // sleep keeps I's rule
        Assert.Equal(45, set.PartyMelee(enc, enc.Party.Members[1], Orc(enc), 45, 1));
    }

    [Fact]
    public void AUselessRightArm_OnlyParries()
    {
        var enc = Fight(On("p2.rock-throwing"), 500, Hurt(P3BodyArea.RightArm, P3AreaState.Broken));
        var member = enc.Party.Members[0];
        foreach (var choice in new[] { CombatChoice.Attack, CombatChoice.Cast, CombatChoice.Toss })
        {
            Assert.Equal(CombatAction.Parry, enc.Modules.Choose(new(member, enc.Prep[0], choice, 0, 0, 0), new Rolls(40)));
            Assert.Equal(CombatAction.Cleared, enc.Modules.Choose(new(member, enc.Prep[0], choice, 0, 0, 0), new Rolls(41)));
            Assert.False(enc.Modules.AsksRank(enc, 0, choice));
        }
        enc.SetAction(0, CombatAction.Thrust(0)); // ordered before the arm broke: the blow is lost
        new CombatResolver().ResolveRound(enc, new Rolls(0));
        Assert.Equal(500, Orc(enc).HitPoints);
    }

    [Fact]
    public void Waking_GivesTheBodysStatusBack()
    {
        var party = new Party();
        party.Members.AddRange([Hurt(P3BodyArea.LeftLeg, P3AreaState.Gone), Hero("B")]);
        foreach (var m in party.Members)
            m.Status = CharacterStatus.Sleep;
        Assert.Equal(2, CombatEncounter.WakeParty(party));
        Assert.Equal([CharacterStatus.Down, CharacterStatus.Ok], party.Members.Select(m => m.Status));
        Assert.Equal(2, party.LivingMembers.Count()); // a share of the loot, the Mystic … as anyone OK
    }

    [Fact]
    public void HealingPotionsAndInns_MendTheBody()
    {
        var m = Hurt(P3BodyArea.Head, P3AreaState.Broken);
        P3Spells.CureBody(GameOptions.ManualPhantasieI, m, SpellId.HealingI); // 1 point: not enough for a Break
        Assert.Equal(CharacterStatus.Out, m.Status);
        P3Spells.CureBody(GameOptions.ManualPhantasieI, m, SpellId.HealingI + 1);
        Assert.Equal(CharacterStatus.Ok, m.Status);

        m = Hurt(P3BodyArea.LeftLeg, P3AreaState.Broken);
        m.InventoryItemIds.Clear();
        m.InventoryItemIds.Add(104); // Healing Potion 4 = tier 2
        Magic.UsePotion(m, m, 0);
        Assert.Equal(CharacterStatus.Ok, m.Status);

        var party = new Party();
        party.Members.AddRange([Hurt(P3BodyArea.LeftLeg, P3AreaState.Broken), Hurt(P3BodyArea.LeftLeg, P3AreaState.Gone, "B")]);
        TownMenus.Rest(party, new SeededDosRandomSource(1));
        Assert.Equal([CharacterStatus.Ok, CharacterStatus.Down], party.Members.Select(x => x.Status)); // 1 Break, never a Gone
    }

    [Fact]
    public void ARaisedMember_IsWhole_AndATransferredOneToo()
    {
        var m = Hurt(P3BodyArea.Head, P3AreaState.Gone);
        P3BodyInjuryModule.Raise(m);
        Assert.Equal(CharacterStatus.Ok, m.Status);
        Assert.True(P3BodyAreas.Of(m).AllOkay);

        var hurt = Hurt(P3BodyArea.LeftLeg, P3AreaState.Broken);
        hurt.SpellsKnown = new int[55];
        var moved = TransferIIToI.Convert(hurt);
        Assert.Null(moved.BodyCondition);
        Assert.Equal(CharacterStatus.Ok, moved.Status);
    }

    [Fact]
    public void AnOutMember_CannotTrainOrLearn()
    {
        Assert.False(TownMenus.CanTrain(Hurt(P3BodyArea.Torso, P3AreaState.Broken), out _));
        Assert.Equal(-1, TownMenus.SpellLearnCount(Hurt(P3BodyArea.Torso, P3AreaState.Broken)));
        Assert.NotEqual(-1, TownMenus.SpellLearnCount(Hurt(P3BodyArea.LeftLeg, P3AreaState.Broken)));
    }

    [Fact]
    public void RanksAndInjury_AddTheRankTermFirst()
    {
        var back = Hero("B");
        back.P3.Rank = P3PartyRank.Back;
        var ids = On("p3.party-ranks").Modules.Select(m => m.Descriptor.Id).ToList();
        Assert.True(ids.IndexOf("p3.party-ranks") < ids.IndexOf(Id)); // set order = the order the chance passes through
        foreach (var (roll, hits) in new[] { (39, true), (40, false) }) // THRUST 50 %: (50 − 30) · 2, not 2 · 50 − 30
        {
            var enc = Fight(On("p3.party-ranks"), 500, back, Hero());
            Orc(enc).Body = new P3BodyAreas { [P3BodyArea.LeftLeg] = P3AreaState.Broken };
            CombatResolver.ResolvePartyMelee(enc, 0, CombatAction.Thrust(0), new Rolls(roll), []);
            Assert.Equal(hits, Orc(enc).HitPoints < 500);
        }
    }

    [OriginalDataFact]
    public void ASaveKeepsTheModule_AndTheBodies()
    {
        var data = GameDataRepository.LoadPhantasie1();
        var session = GameSessionFactory.Create(data, new SeededDosRandomSource(3));
        session.StartNewGame(GameOptions.ForPreset(GameId.P1).WithModule(Id, true));
        session.OpenGuild();
        var hero = session.CreateAndEnroll("Hurt", Race.Human, CharacterClass.Fighter);
        Assert.True(session.TryAddToParty(hero, out _));
        session.DepartGuildToWilderness();
        session.BeginCombat(data.Monsters.First().Id);
        session.Combat!.Ranks[0].Members[0].Body = new P3BodyAreas { [P3BodyArea.LeftArm] = P3AreaState.Broken };
        hero.BodyCondition = new P3BodyAreas { [P3BodyArea.LeftLeg] = P3AreaState.Broken }.ToCondition();
        P3BodyInjuryModule.SetAwake(hero);

        var loaded = GameSessionFactory.Create(data, new SeededDosRandomSource(1));
        loaded.ApplySnapshot(SessionCodec.ReadJson(SessionCodec.WriteJson(session.CaptureSnapshot())));
        Assert.True(loaded.FeatureModules.IsEnabled(Id));
        Assert.Equal(P3AreaState.Broken, loaded.Combat!.Ranks[0].Members[0].Body![P3BodyArea.LeftArm]);
        Assert.Equal(CharacterStatus.Down, loaded.Party.Members[0].Status);
        loaded.Combat.Ranks[0].Members[0].HitPoints = 2; // the loaded session's module has its data: a hit injures
        CombatResolver.ResolvePartyMelee(loaded.Combat, 0, CombatAction.Thrust(0), new Rolls(0, 0, 100), []);
    }
}
