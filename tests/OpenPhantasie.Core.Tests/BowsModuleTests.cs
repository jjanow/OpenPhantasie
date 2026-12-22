using System.Text.Json;
using OpenPhantasie.Data;

namespace OpenPhantasie.Core.Tests;

/// <summary>T5: Phantasie III's bows as an option in I and II (docs/plan/17-cross-game-modules.md section 5).</summary>
public class BowsModuleTests
{
    private const string Id = "p3.bows";
    private const string Injury = "p3.body-part-injury";
    private static readonly BowTables Tables = SharedBowsLoader.Shipped!;

    /// <summary>The given rolls in turn (clipped to the range asked for); counts them.</summary>
    private sealed class Rolls(params int[] values) : IRandomSource
    {
        public int Used { get; private set; }

        public int Next(int minInclusive, int maxExclusive) =>
            Math.Clamp(values[Math.Min(Used++, values.Length - 1)], minInclusive, maxExclusive - 1);
    }

    private static FeatureModuleSet On(GameId game = GameId.P1, params string[] more) =>
        FeatureModuleSet.ForGame(game, enable: [Id, .. more], injury: SharedInjuryLoader.Shipped, bows: Tables);

    private static Character Archer(int points = 10, int skill = 60) => new()
    {
        Name = "A", Status = CharacterStatus.Ok, HpCur = 90, HpMax = 90, Level = 1, Class = CharacterClass.Thief,
        Stats = new CharacterStats(20, 10, 20, 10, 10, 10), Skills = new CharacterSkills(160, 40, 0, 0, 0, 0, 0, 0),
        WeaponDamageA = 5, FireBow = skill, WornBow = points == 0 ? 0 : BowItems.IdOf(points),
    };

    private static CombatEncounter Fight(FeatureModuleSet modules, Character member, int defense = 20, int monsterHp = 500)
    {
        var party = new Party();
        party.Members.Add(member);
        var enc = new CombatEncounter(party) { Modules = modules, FirstMonsterId = 8 };
        foreach (var name in new[] { "ORC", "GHOUL", "TROLL" })
            enc.AddRank(new Monster { Id = 8, Name = name, HitPoints = monsterHp, Defense = defense, Armor = 9, AttackPower = 40, DamageField = 5 });
        enc.Prepare();
        return enc;
    }

    private static int Order(CombatEncounter enc, int rank = 0) => enc.Modules.Choose(
        new CombatOrderRequest(enc.Party.Members[0], enc.Prep[0], CombatChoice.FireBow, rank, 0, 0, enc.Rules, enc), new Rolls(0));

    private static void Act(CombatEncounter enc, int action, IRandomSource rng, List<string>? log = null) =>
        Assert.Contains(enc.Modules.Modules.OfType<ICombatActionModule>(), m => m.TryResolve(enc, 0, action, rng, log ?? []));

    private static GameOptions Rules(GameId game, bool on = true) => GameOptions.ForPreset(game).WithModule(Id, on);

    private static GameSession Session(GameId game, bool on = true, int members = 1, int seed = 5)
    {
        var s = GameSessionFactory.Create(GameDataRepository.Load(GameDataRepository.DefaultPathFor(game)),
            new SeededDosRandomSource(seed));
        s.StartNewGame(on ? Rules(game) : null);
        s.OpenGuild();
        for (var i = 0; i < members; i++)
        {
            var c = s.RollNewMember(Race.Human, i == 0 ? CharacterClass.Thief : CharacterClass.Fighter);
            Assert.True(s.TryEnrollNewMember(c, "M" + i, out var error), error);
            Assert.True(s.TryAddToParty(c, out error), error);
        }
        s.LeaveGuild();
        return s;
    }

    // ---- The module and its data ----------------------------------------------------------------------------------------

    [Fact]
    public void OffInEveryPreset_AndOnlyIAndIICanSwitchItOn()
    {
        foreach (var game in Enum.GetValues<GameId>())
        {
            Assert.False(FeatureModuleSet.ForGame(game).IsEnabled(Id));
            foreach (var preset in Enum.GetValues<OptionPreset>().Where(p => p != OptionPreset.Custom))
                Assert.DoesNotContain(Id, GameOptions.ForPreset(game, preset).Modules);
        }
        Assert.Throws<NotSupportedException>(() => GameOptions.ForPreset(GameId.P3).WithModule(Id, true));
        Assert.Throws<NotSupportedException>(() => GameOptions.ForPreset(GameId.P4).WithModule(Id, true));
        Assert.Contains(CombatChoice.Toss, On(GameId.P2).CombatChoices); // II's rocks stay beside it
        Assert.Contains(CombatChoice.FireBow, On(GameId.P2).CombatChoices);
    }

    [Fact]
    public void OnButNotOrdered_AFightIsTheOldOne()
    {
        foreach (var seed in new[] { 1, 77, 2026 })
            Assert.Equal(CombatTraceGoldenTests.RunFight(seed), CombatTraceGoldenTests.RunFight(seed, e => e.Modules = On()));
    }

    [OriginalDataFact]
    public void TheBows_HaveTheirOwnIds_AndNoCountHoldsThem()
    {
        Assert.Equal(20, Tables.Bows.Count);
        Assert.Equal(20, Tables.Bows.Select(b => b.Name).Distinct().Count());
        Assert.All(Tables.Bows, b => Assert.InRange(b.Name.Length, 1, 10)); // the Distribute and Armory columns
        foreach (var game in new[] { GameId.P1, GameId.P2 })
        {
            var on = Session(game);
            Assert.Equal(181, on.CampaignAccess.Items.Count);
            Assert.Equal("bow", on.CampaignAccess.Items.Get(BowItems.IdOf(20))!.Kind);
            Assert.Null(on.CampaignAccess.Items.Get(200));
            Assert.Null(on.CampaignAccess.Items.Get(221));
            Assert.Equal(4, on.Equipment.Slots.Count);
            var off = Session(game, on: false);
            Assert.Null(off.CampaignAccess.Items.Get(BowItems.IdOf(20)));
            Assert.Same(off.Rules.Equipment, off.Equipment);
            Assert.Null(off.CurrentTown!.BowStock);
            Assert.All(off.Roster.Occupied, c => Assert.Equal(0, c.FireBow));
        }
        for (var i = 0; i < 100; i++) // no shifted treasure can become a bow
            Assert.Null(TreasureDrop.Drop(180, shift: true, null, 181, new Rolls(i)) is { } v && v > 180 ? v : null);
    }

    [OriginalDataFact]
    public void PointsAndRequirements_AreIIIs_AndPricesTheGamesOwn()
    {
        var iii = GameDataRepository.Load(GameDataRepository.DefaultPathFor(GameId.P3));
        Assert.All(Tables.Bows, b =>
        {
            Assert.Equal((b.Points, b.Requirement), (iii.GetItem(40 + b.Points).Points, iii.GetItem(40 + b.Points).MinStr));
            Assert.NotEqual(iii.GetItem(40 + b.Points).Name, b.Name, StringComparer.OrdinalIgnoreCase); // our own names
        });
        foreach (var game in new[] { GameId.P1, GameId.P2 })
        {
            var data = GameDataRepository.Load(GameDataRepository.DefaultPathFor(game));
            Assert.All(Tables.Bows, b => Assert.Equal(
                data.Items.First(i => i.Id is >= 41 and <= 100 && i.Points == b.Points).ValueFactor, b.ValueFactor));
            // The shop limit: the restock lists' best weapon.
            Assert.Equal(Tables.ShopMaxPoints, data.Towns.SelectMany(t => t.RestockItems)
                .Where(ItemRules.IsWeapon).Max(id => ItemRules.CombatGate(id).Points));
        }
        // The loot share: bows among the weapons of III's monster treasure lists.
        var weapons = iii.Monsters.SelectMany(m => m.TreasureItems).Where(ItemRules.IsWeapon).ToList();
        Assert.Equal(Tables.LootShare, (weapons.Count(id => id <= 60), weapons.Count));
    }

    // ---- The shot -------------------------------------------------------------------------------------------------------

    [Fact]
    public void AShot_HitsAnyRank_OnTheSkillLessHalfTheDefence_ForUpToTwicePointsPlusFour()
    {
        // skill 60, defence 20: 50 %. Rolls: the hit (one living monster draws no pick), the damage.
        foreach (var (hit, damage, taken) in new[] { (49, 0, 1), (49, 23, 24), (50, 23, 0) })
        {
            var enc = Fight(On(), Archer());
            Assert.True(enc.Modules.AsksRank(enc, 0, CombatChoice.FireBow));
            var action = Order(enc, rank: 2);
            Assert.False(CombatAction.TryDecodeCast(action, out _, out _));
            var rng = new Rolls(hit, damage);
            Act(enc, action, rng);
            Assert.Equal(500 - taken, enc.Ranks[2].Members[0].HitPoints); // armor 9 takes nothing off, as in III
            Assert.Equal(taken == 0 ? 1 : 2, rng.Used);
            Assert.Equal((500, 500), (enc.Ranks[0].Members[0].HitPoints, enc.Ranks[1].Members[0].HitPoints));
        }
        Assert.Equal(1, P3BowsModule.Chance(10, 100));
        Assert.Equal(80, P3BowsModule.Chance(60, -40)); // a negative defence helps, as for I's blows
    }

    [Fact]
    public void PartyRanks_DoNotMatter()
    {
        var archer = Archer();
        archer.P3.Rank = P3PartyRank.Back;
        var enc = Fight(On(GameId.P1, "p3.party-ranks"), archer);
        enc.Party.Members.Add(Archer(0));
        enc.Prepare();
        Act(enc, Order(enc), new Rolls(49, 3));
        Assert.Equal(496, enc.Ranks[0].Members[0].HitPoints);
    }

    [Fact]
    public void WithNoBow_ItIsAThrust()
    {
        var enc = Fight(On(), Archer(points: 0));
        Assert.Equal(CombatAction.Thrust(0), Order(enc, rank: 2));
        Assert.False(enc.Modules.AsksRank(enc, 0, CombatChoice.FireBow));
    }

    [Theory]
    [InlineData(P3BodyArea.LeftArm)]
    [InlineData(P3BodyArea.LeftLeg)]
    [InlineData(P3BodyArea.RightLeg)]
    public void AHurtLimb_MakesItAThrust_AlsoAfterTheOrder(P3BodyArea area)
    {
        var archer = Archer();
        var enc = Fight(On(GameId.P1, Injury), archer);
        var action = Order(enc, rank: 1);
        var body = new P3BodyAreas { [area] = P3AreaState.Broken };
        archer.BodyCondition = body.ToCondition();
        Assert.Equal(CombatAction.Thrust(0), Order(enc, rank: 1));
        Act(enc, action, new Rolls(0, 99));
        Assert.Equal(500, enc.Ranks[1].Members[0].HitPoints);
        Assert.True(enc.Ranks[0].Members[0].HitPoints < 500); // the thrust, at the first rank
    }

    [Fact]
    public void WithInjuries_AnArrowUsesIIIsBowRow()
    {
        // Of 1000 arrows that all injure, the head takes 69 % and the torso 11 %.
        var rng = new SeededRandomSource(3);
        int head = 0, torso = 0;
        for (var i = 0; i < 1000; i++)
        {
            var enc = Fight(On(GameId.P1, Injury), Archer(points: 20, skill: 250), monsterHp: 12);
            Act(enc, Order(enc), rng);
            var body = enc.Ranks[0].Members[0].Body;
            if (body is null) continue;
            if (body[P3BodyArea.Head] != P3AreaState.Okay) head++;
            else if (body[P3BodyArea.Torso] != P3AreaState.Okay) torso++;
        }
        Assert.InRange(head, 500, 720);
        Assert.InRange(torso, 50, 160);
    }

    // ---- The skill -----------------------------------------------------------------------------------------------------

    [Fact]
    public void TheSkill_StartsAndGrowsByIIIsFormula_AndNeverDrops()
    {
        var elf = Archer(skill: 0);
        elf.Race = Race.Elf;
        // seed 2·1 + 4·20 + 20 + 10 + 30 + 15 = 157
        Assert.Equal(108, P3BowsModule.StartValue(elf));
        P3BowsModule.EnsureSkill(elf);
        Assert.Equal(108, elf.FireBow);
        elf.Level = 2;
        P3BowsModule.Grow(elf);
        Assert.Equal(108 / 2 + 159 - 49, elf.FireBow);
        elf.Stats = elf.Stats with { Dex = 3, Str = 3 };
        var before = elf.FireBow;
        P3BowsModule.Grow(elf);
        Assert.Equal(before, elf.FireBow);
        elf.Stats = elf.Stats with { Dex = 60 };
        P3BowsModule.Grow(elf);
        Assert.Equal(250, elf.FireBow);
    }

    [OriginalDataTheory]
    [InlineData(GameId.P1)]
    [InlineData(GameId.P2)]
    public void CreationAndTraining_SetIt_AndASaveKeepsIt(GameId game)
    {
        var s = Session(game);
        var thief = s.Party.Members[0];
        Assert.Equal(P3BowsModule.StartValue(thief), thief.FireBow);
        thief.Experience = 1_000_000_000;
        s.Party.GoldCarried = 60_000;
        var before = thief.FireBow;
        s.Train(thief);
        Assert.Equal(2, thief.Level);
        Assert.True(thief.FireBow > before);

        CarriedItems.Put(thief, BowItems.IdOf(1));
        s.ReadyBestEquipment(thief);
        Assert.Equal(BowItems.IdOf(1), thief.WornBow);
        s.CurrentTown!.SetStock(BowItems.IdOf(9), 3);
        var loaded = Session(game, on: false);
        loaded.ApplySnapshot(SessionCodec.ReadJson(SessionCodec.WriteJson(s.CaptureSnapshot())));
        Assert.True(loaded.FeatureModules.IsEnabled(Id));
        var back = loaded.Party.Members[0];
        Assert.Equal((thief.FireBow, thief.WornBow), (back.FireBow, back.WornBow));
        Assert.Contains(BowItems.IdOf(1), back.InventoryItemIds);
        Assert.Equal(3, loaded.CurrentTown!.GetStock(BowItems.IdOf(9)));
    }

    // ---- Items in the town ----------------------------------------------------------------------------------------------

    [OriginalDataTheory]
    [InlineData(GameId.P1)]
    [InlineData(GameId.P2)]
    public void ABow_IsBoughtWornComparedTradedAndSold(GameId game)
    {
        var s = Session(game, members: 2);
        var (thief, other) = (s.Party.Members[0], s.Party.Members[1]);
        thief.Stats = other.Stats = thief.Stats with { Str = 15, Dex = 15 };
        var (bow, weapon) = (BowItems.IdOf(10), thief.WornWeapon);
        s.CurrentTown!.SetStock(bow, 1);
        Assert.Contains(bow, s.CurrentTown.ListedItemIds);
        s.Party.GoldCarried = 5000;
        Assert.Equal(TownTransactionKind.Ok, s.Buy(thief, bow).Kind);
        Assert.Equal((bow, weapon), (thief.WornBow, thief.WornWeapon)); // beside the hand weapon
        Assert.Equal(0, s.CurrentTown.GetStock(bow));
        Assert.Equal(WornItems.Bow, s.CompareGear(thief, bow)!.Slot.Id);
        Assert.Contains("10", string.Join(' ', s.DescribeItem(bow)));
        Assert.Equal(0, thief.Treasures);
        Assert.Contains(": 10 B 12", ItemDistribution.ItemLine(bow, "WAR BOW", s.Party, s.Gear));
        Assert.False(ItemRules.IsUsable(bow, thief.Stats with { Str = 8, Dex = 9 })); // needs 18 on STR + DEX
        Assert.True(ItemRules.IsUsable(bow, thief.Stats with { Str = 8, Dex = 10 }));

        if (s.StashAccessible)
        {
            Assert.Equal(InventoryRefusal.None, s.TryTransferItem(thief, thief.InventoryItemIds.IndexOf(bow), other));
            Assert.Equal(0, thief.WornBow);
        }
        else
            other = thief;
        var hand = s.BeginItemDistribution()!;
        while (hand.Current is int id)
            Assert.True(hand.Give(id == bow ? DistributeTarget.Sell : DistributeTarget.Sack, out _));
        Assert.Equal(0, other.WornBow);
        Assert.Equal(1, s.CurrentTown.GetStock(bow));
    }

    [OriginalDataTheory]
    [InlineData(GameId.P1)]
    [InlineData(GameId.P2)]
    public void Armories_StockBowsLikeWeapons_NeverTheBest(GameId game)
    {
        var s = Session(game);
        var seen = new HashSet<int>();
        // First stock: the bows with the points of the town's own weapons.
        Assert.Equal(5, s.CurrentTown!.GetStock(BowItems.IdOf(1))); // KNIFE x5
        for (var visit = 0; visit < 600; visit++)
        {
            s.TownExitAverageLevel = visit / 37;
            s.EnterTown(1 + visit % 12);
            var stocked = s.CurrentTown!.ListedItemIds.Where(BowItems.IsBow).Select(BowItems.PointsOf).ToList();
            Assert.True(stocked.All(p => p <= 15));
            seen.UnionWith(stocked);
            if (visit < 80) Assert.True(stocked.All(p => p <= 9)); // no more than the level lets in, or the weapons there
        }
        Assert.Equal(Enumerable.Range(1, 15), seen.Order());
        if (game == GameId.P1)
        {
            s.EnterTown(8); // PHANTASIA sells nothing
            Assert.DoesNotContain(s.CurrentTown!.ListedItemIds, BowItems.IsBow);
        }
    }

    // ---- Treasure ------------------------------------------------------------------------------------------------------

    [Fact]
    public void MonsterTreasure_OnlyAHandWeaponMayBeABow_InIIIsShare()
    {
        var module = On().Bows!;
        Assert.Equal(BowItems.IdOf(10), module.Loot(60, new Rolls(0)));      // HVY MACE, 10 points
        Assert.Equal(BowItems.IdOf(1), module.Loot(41, new Rolls(1)));       // the STICK has none: the first bow
        Assert.Equal(60, module.Loot(60, new Rolls(2)));
        foreach (var id in new[] { 5, 25, 105, 137, 150, 172, 92, 97, 98, 99, 100 }) // no weapon, or better than any loot bow
        {
            var rng = new Rolls(0);
            Assert.Equal(id, module.Loot(id, rng));
            Assert.Equal(0, rng.Used);
        }
        var many = new SeededRandomSource(8);
        Assert.InRange(Enumerable.Range(0, 37_000).Count(_ => BowItems.IsBow(module.Loot(60, many))), 1850, 2150);
        Assert.All(Enumerable.Range(41, 60), id => Assert.True(BowItems.PointsOf(module.Loot(id, new Rolls(0))) <= 18));
    }

    [OriginalDataTheory]
    [InlineData(GameId.P1, 8, 25, 25, 36, 19)]
    [InlineData(GameId.P1, 9, 30, 23, 178, 20)]
    [InlineData(GameId.P2, 6, 5, 19, 161, 19)]
    [InlineData(GameId.P2, 7, 13, 24, 176, 20)]
    public void TheTwoBestBows_LieBesideADungeonFind_OncePerSave(GameId game, int level, int x, int y, int item, int points)
    {
        List<int> Finds(GameSession s, bool keep)
        {
            foreach (var (dir, dx, dy) in new[]
                     {
                         (CardinalDirection.South, 0, 1), (CardinalDirection.North, 0, -1),
                         (CardinalDirection.East, 1, 0), (CardinalDirection.West, -1, 0),
                     })
            {
                try
                {
                    s.EnterDungeon(level, x - dx, y - dy, loadSaved: false);
                }
                catch (InvalidOperationException) // a wall on that side
                {
                    continue;
                }
                s.MoveDungeon(dir);
                if (s.DungeonEventPrompt is not null)
                    s.AnswerDungeonEvent(1);
                if (s.PendingTreasure.Count > 0)
                    break;
            }
            var found = new List<int>();
            while (s.PendingTreasure.Count > 0)
            {
                found.Add(s.PendingTreasure[0]);
                s.AnswerTreasure(keep);
            }
            return found;
        }

        var bow = BowItems.IdOf(points);
        var plain = Finds(Session(game, on: false), keep: true);
        Assert.Contains(item, plain);
        var on = Session(game);
        List<int> with = [.. plain];
        with.Insert(with.IndexOf(item) + 1, bow);
        Assert.Equal(with, Finds(on, keep: false)); // left there: it still lies there
        Assert.Equal(with, Finds(on, keep: true));
        Assert.Contains(bow, on.Sack.ItemIds);

        var loaded = Session(game);
        loaded.ApplySnapshot(SessionCodec.ReadJson(SessionCodec.WriteJson(on.CaptureSnapshot())));
        Assert.Equal([points], loaded.TakenBowFinds);
        Assert.Equal(plain, Finds(loaded, keep: true)); // the game's own finds come back with the level, the bow does not
    }

    // ---- Other saves ---------------------------------------------------------------------------------------------------

    [OriginalDataFact]
    public void ADosSave_LeavesTheBowsOut_AndSaysSo()
    {
        var s = Session(GameId.P1);
        var thief = s.Party.Members[0];
        CarriedItems.Put(thief, BowItems.IdOf(3));
        thief.WornBow = BowItems.IdOf(3);
        s.Sack.TryAdd(BowItems.IdOf(7));
        s.Sack.TryAdd(60);
        var result = DosSaveConverter.Export(s.CaptureSnapshot(),
            id => GameDataRepository.Load(GameDataRepository.DefaultPathFor(GameId.P1)).CreateTownState(id));
        Assert.Contains(result.Warnings, w => w.Message.Contains("2 bow", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Warnings, w => w.Kind == DosSaveWarningKind.Clamp);
        var back = DosSaveConverter.Import(result.Files!, GameDataRepository.Load(GameDataRepository.DefaultPathFor(GameId.P1)));
        Assert.DoesNotContain(back.Snapshot.RosterSlots.OfType<Character>().SelectMany(c => c.InventoryItemIds), BowItems.IsBow);
        Assert.Contains(60, back.Snapshot.Sack.ItemIds);
        Assert.Equal(BowItems.IdOf(3), thief.WornBow); // the running game keeps its own

        var off = DosSaveConverter.Export(Session(GameId.P1, on: false).CaptureSnapshot(),
            id => GameDataRepository.Load(GameDataRepository.DefaultPathFor(GameId.P1)).CreateTownState(id));
        Assert.DoesNotContain(off.Warnings, w => w.Message.Contains("bow", StringComparison.OrdinalIgnoreCase));
    }

    [OriginalDataTheory]
    [InlineData(GameId.P1, GameId.P2)]
    [InlineData(GameId.P2, GameId.P1)]
    public void ATransfer_KeepsTheWornBow_OnlyIntoASaveWithBows(GameId from, GameId to)
    {
        var source = Session(from);
        var thief = source.Party.Members[0];
        CarriedItems.Put(thief, BowItems.IdOf(6));
        thief.WornBow = BowItems.IdOf(6);
        thief.FireBow = 140;
        foreach (var on in new[] { true, false })
        {
            var target = GameSessionFactory.Create(GameDataRepository.Load(GameDataRepository.DefaultPathFor(to)),
                new SeededDosRandomSource(2));
            target.StartNewGame(on ? Rules(to) : null);
            if (to == GameId.P2)
                target.TransferFromPhantasieI(source.Roster.Slots);
            else
                target.TransferFromPhantasieII(source.Roster.Slots);
            var c = target.Roster.Occupied.Single();
            Assert.Equal(on ? (BowItems.IdOf(6), 140) : (0, 0), (c.WornBow, c.FireBow));
            Assert.Equal(on ? 1 : 0, c.InventoryItemIds.Count(BowItems.IsBow));
        }

        // Someone from a game without bows gets the start value.
        var stranger = Session(from, on: false);
        var admits = GameSessionFactory.Create(GameDataRepository.Load(GameDataRepository.DefaultPathFor(to)), new SeededDosRandomSource(2));
        admits.StartNewGame(Rules(to));
        if (to == GameId.P2) admits.TransferFromPhantasieI(stranger.Roster.Slots);
        else admits.TransferFromPhantasieII(stranger.Roster.Slots);
        var newcomer = admits.Roster.Occupied.Single();
        Assert.Equal(P3BowsModule.StartValue(newcomer), newcomer.FireBow);
    }
}
