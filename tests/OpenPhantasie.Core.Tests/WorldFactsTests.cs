using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Core.Tests;

/// <summary>Phase 09 T1: the world facts of I, II and III come from <c>rules.json</c>'s <c>world</c> block.</summary>
public class WorldFactsTests
{
    private static RulesProfile Rules(GameId game) =>
        RulesProfileLoader.Load(Path.Combine(GameDataRepository.DefaultPathFor(game), RulesProfileLoader.FileName));

    public static TheoryData<GameId> Games => new(GameId.P1, GameId.P2, GameId.P3);

    [Theory]
    [MemberData(nameof(Games))]
    public void TheBuiltInFacts_AreTheFiles(GameId game)
    {
        var file = Rules(game).World!;
        var code = game switch
        {
            GameId.P1 => WorldFacts.PhantasieI,
            GameId.P2 => WorldFacts.PhantasieII,
            _ => WorldFacts.PhantasieIII,
        };
        Assert.Equal(code.HomeTown, file.HomeTown);
        Assert.Equal(code.TransportTowns, file.TransportTowns);
        Assert.Equal(code.UnnamedTransportTowns, file.UnnamedTransportTowns);
        Assert.Equal(code.TownAliases, file.TownAliases);
        Assert.Equal(code.LastOceanRegion, file.LastOceanRegion);
        Assert.Equal(code.ItemLevels, file.ItemLevels);
        Assert.Equal(code.NoTreasureMonsters, file.NoTreasureMonsters);
        Assert.Equal(code.BlackKnightLevel, file.BlackKnightLevel);
    }

    [OriginalDataFact]
    public void ACampaign_PlaysTheFactsItIsGiven()
    {
        ICampaign c = new Phantasie1Campaign(new WorldFacts
        {
            HomeTown = 4, TransportTowns = [4, 5], UnnamedTransportTowns = [5], LastOceanRegion = 3,
            TownAliases = new Dictionary<int, int> { [70] = 5 }, ItemLevels = new Dictionary<int, int> { [120] = 2 },
            NoTreasureMonsters = [8], BlackKnightLevel = 6,
        });
        Assert.Equal(4, c.StartTownId);
        Assert.Equal([4, 5], c.TransportTowns);
        Assert.True(c.IsUnnamedTransportTown(5));
        Assert.Equal(5, c.OverworldTownAliases[70]);
        Assert.NotEqual(c.BlockedMessage(3), c.BlockedMessage(4));
        Assert.True(c.MayDropItem(120, 2));
        Assert.False(c.MayDropItem(120, null));
        Assert.True(c.MayDropItem(137, null));
        Assert.True(c.WithholdsDungeonTreasure(8));
        Assert.True(c.IsBlackKnightSpot(6));
    }

    [Fact]
    public void BadFacts_AreRefused() =>
        Assert.Throws<ArgumentException>(() => (WorldFacts.PhantasieI with { UnnamedTransportTowns = [40] }).Validate());

    [OriginalDataFact]
    public void AStoppedEvent_IsSavedAsItsGamesOwnType()
    {
        var session = GameSessionFactory.Create(GameDataRepository.LoadPhantasie1(), new SeededDosRandomSource(2));
        session.EnterDungeon(9, 15, 0);
        StoppedEvent[] stops =
        [
            new DungeonScriptStop { Feature = 7, NextOp = 12, CellX = 3, Choice = 2 },
            new P3StoppedProgram { Square = 9, NextOp = 40, TextWait = true, Caller = new P3StoppedProgram { Square = 4, AtMenu = true } },
        ];
        foreach (var stop in stops)
        {
            var snap = session.CaptureSnapshot();
            snap.Dungeon!.StoppedEvent = stop;
            var back = SessionCodec.ReadJson(SessionCodec.WriteJson(snap)).Dungeon!.StoppedEvent!;
            Assert.IsType(stop.GetType(), back);
            Assert.Equivalent(stop, back, strict: true);
        }
    }
}
