using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Core.Tests;

/// <summary>P3 "Reset the game" (user s203 / s204, <c>docs/plan/16-reset-game.md</c>): Purge and Keep, I–IV.</summary>
public class GameResetTests
{
    private static GameOptions Rules(string treasury) => GameOptions.ForPreset(GameId.P1).With("treasury", treasury);

    private static SessionSnapshot SaveAndRead(SessionSnapshot s) => SessionCodec.ReadJson(SessionCodec.WriteJson(s));

    /// <summary>A played I game: Alpha (in the party, 100 purse gold, 30 sack gold) and Bravo in the Guild, a sack item.</summary>
    private static (GameDataRepository Data, SessionSnapshot Save) PlayedI(string treasury = "off")
    {
        var data = GameDataRepository.LoadPhantasie1();
        var s = GameSessionFactory.Create(data, new SeededDosRandomSource(7));
        s.StartNewGame(Rules(treasury));
        s.OpenGuild();
        var a = s.CreateAndEnroll("Alpha", Race.Human, CharacterClass.Fighter);
        s.CreateAndEnroll("Bravo", Race.Elf, CharacterClass.Priest);
        Assert.True(s.TryAddToParty(a, out _));
        s.LeaveGuild();
        a.GoldInBank = 50;
        a.Level = 7;
        s.Party.GoldCarried = 100;
        s.Sack.Gold = 30;
        Assert.True(s.Sack.TryAdd(1));
        return (data, SaveAndRead(s.CaptureSnapshot()));
    }

    // ---- DOS I's region rule (OV1 0x4914) ---------------------------------------------------------------------------

    [Fact]
    public void DosResetCells_Unfogs_RearmsX8_AndFogs()
    {
        byte[] cells = [17, 18, 120 + 18, 120 + 27, 0, 120 + 100, 119];
        GameSession.DosResetCells(cells);
        Assert.Equal(new byte[] { 137, 137, 137, 147, 120, 220, 239 }, cells);
    }

    [OriginalDataFact]
    public void DosResetFog_LeavesPristineDataAndOut1Alone()
    {
        var data = GameDataRepository.LoadPhantasie1();
        var s = GameSessionFactory.Create(data, new SeededDosRandomSource(1));
        s.StartNewGame();
        var before = s.CaptureSnapshot().Wilderness!.RegionTiles!;
        var here = s.CurrentOverworldRegion;
        Assert.Equal("OUT1.DAT", here.FileName, ignoreCase: true);
        here.Tiles[0] = 18; // a spent fight in OUT1: DOS leaves blocks 0 / 4 as they are
        s.ApplyDosResetFog();
        var after = s.CaptureSnapshot().Wilderness!.RegionTiles!;
        Assert.Equal(18, after[here.RegionId][0]);
        foreach (var (id, tiles) in before)
            if (id != here.RegionId)
                Assert.Equal(tiles, after[id]); // pristine DOS data: every other cell fogged, no x8
    }

    // ---- I–III --------------------------------------------------------------------------------------------------------

    [OriginalDataFact]
    public void Purge_IsANewGameUnderTheSavesRules()
    {
        var (data, save) = PlayedI("trip");
        var reset = GameReset.ResetSession(save, data, ResetMode.Purge, dosFog: true);
        Assert.All(reset.RosterSlots, c => Assert.Null(c));
        Assert.Empty(reset.PartySlotIndices);
        Assert.Equal(0, reset.PartyGold);
        Assert.DoesNotContain(reset.Sack.ItemIds, i => i != 0);
        Assert.Equal(1, reset.CurrentTownId); // Pelnor
        Assert.Equal("trip", reset.Options!.ToOptions(GameId.P1).Values["treasury"]);
    }

    [OriginalDataFact]
    public void Keep_TreasuryOff_DepositsTheTripGold_AndDissolvesTheParty()
    {
        var (data, save) = PlayedI();
        var reset = GameReset.ResetSession(save, data, ResetMode.Keep, dosFog: true);
        var kept = reset.RosterSlots.OfType<Character>().ToList();
        Assert.Equal(["Alpha", "Bravo"], kept.Select(c => c.Name));
        var alpha = kept[0];
        Assert.Equal(7, alpha.Level);
        Assert.Equal(50 + 130, alpha.GoldInBank); // purse 100 + sack gold 30, one share (the only member)
        Assert.All(kept, c => Assert.False(c.InParty));
        Assert.All(kept, c => Assert.Equal(1, c.CurrentTown));
        Assert.Empty(reset.PartySlotIndices);
        Assert.Equal(0, reset.PartyGold);
        Assert.DoesNotContain(reset.Sack.ItemIds, i => i != 0); // the sack resets, as DOS zeroes SACK.DAT
        Assert.Equal(save.RosterSlots.Length, reset.RosterSlots.Length); // slot for slot (Guild numbers kept)
    }

    [OriginalDataFact]
    public void Keep_TreasuryOn_TheTreasuryStaysAsItIs_AndTheTripGoldJoinsIt()
    {
        var (data, save) = PlayedI("trip");
        save.Treasury = new TreasurySnapshot { Balance = 1001, Trip = 4 }; // odd: a share-out over two would lose a coin
        var banks = save.RosterSlots.OfType<Character>().Sum(c => (long)c.GoldInBank); // not swept yet in the save
        var reset = GameReset.ResetSession(save, data, ResetMode.Keep, dosFog: true);
        var kept = reset.RosterSlots.OfType<Character>().ToList();
        Assert.Equal(2, kept.Count);
        Assert.All(kept, c => Assert.Equal(0, c.GoldInBank));
        Assert.Equal(1001 + 130 + banks, reset.Treasury!.Balance);
        Assert.Equal(4, reset.Treasury.Trip);
    }

    [OriginalDataTheory]
    [InlineData("off")]
    [InlineData("trip")]
    public void Keep_AParkedPartysTripGoldAndXp_GoToItsOwnMembers(string treasury)
    {
        var (data, save) = PlayedI(treasury);
        var bravo = Array.FindIndex(save.RosterSlots, c => c?.Name == "Bravo");
        var (bank, xp) = (save.RosterSlots[bravo]!.GoldInBank, save.RosterSlots[bravo]!.Experience);
        var balance = save.Treasury?.Balance ?? 0;
        var banks = save.RosterSlots.OfType<Character>().Sum(c => (long)c.GoldInBank);
        save.OtherParties =
        [
            new SessionSnapshot { PartySlotIndices = [bravo], PartyGold = 7, Sack = new() { Gold = 4, Experience = 9 } },
        ];
        var reset = GameReset.ResetSession(save, data, ResetMode.Keep, dosFog: true);
        Assert.Equal(xp + 9, reset.RosterSlots[bravo]!.Experience);
        if (treasury == "off")
            Assert.Equal(bank + 11, reset.RosterSlots[bravo]!.GoldInBank);
        else
            Assert.Equal(balance + banks + 130 + 11, reset.Treasury!.Balance);
    }

    [Theory]
    [InlineData(10, new long[] { 100, 100, 100 }, new long[] { 4, 3, 3 }, 0)] // the odd coin to the first
    [InlineData(10, new long[] { 1, 100, 100 }, new long[] { 1, 5, 4 }, 0)] // what one can't hold goes to the others
    [InlineData(10, new long[] { 1, 2, 3 }, new long[] { 1, 2, 3 }, 4)] // only what nobody can hold is lost
    [InlineData(10, new long[0], new long[0], 10)]
    public void ExactShares_LoseNothingThatFits(long amount, long[] room, long[] expected, long left)
    {
        var got = new long[room.Length];
        Assert.Equal(left, ExactShares.Give(amount, room.Length, (i, share) =>
        {
            var fits = Math.Min(share, room[i] - got[i]);
            got[i] += fits;
            return share - fits;
        }));
        Assert.Equal(expected, got);
    }

    [OriginalDataFact]
    public void ResetSession_WritesOverTheSameFile()
    {
        var (_, save) = PlayedI();
        var path = Path.Combine(Path.GetTempPath(), $"reset-{Guid.NewGuid():N}.json");
        try
        {
            SessionCodec.WriteJsonFile(path, save);
            GameReset.ResetSession(path, GameDataRepository.DefaultPathFor(GameId.P1), ResetMode.Purge, dosFog: false);
            Assert.All(SessionCodec.ReadJsonFile(path).RosterSlots, c => Assert.Null(c));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [OriginalDataFact]
    public void Keep_PaysThePendingXpPool_OneShareEach()
    {
        var (data, save) = PlayedI();
        save.Sack.Experience = 101;
        var before = save.RosterSlots.OfType<Character>().First().Experience;
        var reset = GameReset.ResetSession(save, data, ResetMode.Keep, dosFog: true);
        var kept = reset.RosterSlots.OfType<Character>().ToList();
        Assert.Equal(before + 101, kept[0].Experience); // Alpha is the only member
        Assert.Equal(0, reset.Sack.Experience);
    }

    [OriginalDataFact]
    public void Keep_WithNoParty_SharesTheTripGoldOverTheRoster()
    {
        var (data, save) = PlayedI();
        save.PartySlotIndices = [];
        var banks = save.RosterSlots.OfType<Character>().Select(c => c.GoldInBank).ToList();
        var kept = GameReset.ResetSession(save, data, ResetMode.Keep, dosFog: true).RosterSlots.OfType<Character>().ToList();
        Assert.Equal(banks[0] + 65, kept[0].GoldInBank); // 130 over two characters
        Assert.Equal(banks[1] + 65, kept[1].GoldInBank);
    }

    [OriginalDataTheory]
    [InlineData(GameId.P2)]
    [InlineData(GameId.P3)]
    public void Keep_IIAndIII_RoundTripAndLoad(GameId game)
    {
        var data = GameDataRepository.Load(GameDataRepository.DefaultPathFor(game));
        var s = GameSessionFactory.Create(data, new SeededDosRandomSource(7));
        s.StartNewGame(GameOptions.ForPreset(game));
        s.OpenGuild();
        var a = s.CreateAndEnroll("ALPHA", Race.Human, CharacterClass.Fighter);
        Assert.True(s.TryAddToParty(a, out _));
        s.LeaveGuild();
        s.Party.GoldCarried = 40;
        var save = SaveAndRead(s.CaptureSnapshot());

        var reset = SaveAndRead(GameReset.ResetSession(save, data, ResetMode.Keep, dosFog: false));
        var kept = Assert.Single(reset.RosterSlots.OfType<Character>());
        Assert.Equal("ALPHA", kept.Name);
        Assert.False(kept.InParty);
        Assert.Empty(reset.PartySlotIndices);

        var loaded = GameSessionFactory.Create(data, new SeededDosRandomSource(8));
        loaded.StartNewGame(GameOptions.ForPreset(game));
        loaded.ContinueSavedParty(reset); // the Client's load path (D-069 dos: the saved party)
        Assert.Contains(loaded.Roster.Occupied, c => c.Name == "ALPHA");
    }

    /// <summary>
    /// II's ST "START NEW GAME FROM SCRATCH" (UTILIT2.PRG 0xb2c, 16-reset-game.md section 1): every region's grid back from
    /// MAPS.INT (OUT1 / OUT2 open, the other 15 all fogged), TWNS.DAT / GUILD.DAT / DNG*.SAV / SACK.DAT deleted. The
    /// remaster's II grids are MAPS.INT's, so a reset in either mode gives that world whatever the save had lifted.
    /// </summary>
    [OriginalDataTheory]
    [InlineData(ResetMode.Purge)]
    [InlineData(ResetMode.Keep)]
    public void II_Reset_RestoresTheShippedWorld(ResetMode mode)
    {
        var data = GameDataRepository.Load(GameDataRepository.DefaultPathFor(GameId.P2));
        var s = GameSessionFactory.Create(data, new SeededDosRandomSource(7));
        s.StartNewGame(GameOptions.ForPreset(GameId.P2));
        var fresh = SaveAndRead(s.CaptureSnapshot());
        s.OpenGuild();
        var a = s.CreateAndEnroll("ALPHA", Race.Human, CharacterClass.Fighter);
        Assert.True(s.TryAddToParty(a, out _));
        s.LeaveGuild();
        Assert.True(s.Sack.TryAdd(1));
        var town = s.Towns.Values.First();
        town.Stock[1] += 3;
        var save = SaveAndRead(s.CaptureSnapshot());
        foreach (var tiles in save.Wilderness!.RegionTiles!.Values)
            for (var i = 0; i < tiles.Length; i++)
                tiles[i] = (byte)OverworldRegion.Normalize(tiles[i]); // the whole world explored

        var reset = SaveAndRead(GameReset.ResetSession(save, data, mode, dosFog: false));

        var world = reset.Wilderness!.RegionTiles!;
        Assert.Equal(17, world.Count);
        foreach (var (id, tiles) in fresh.Wilderness!.RegionTiles!)
        {
            Assert.Equal(tiles, world[id]);
            // MAPS.INT's pattern [C]: regions 1 and 2 have no fog, the others are fogged in every cell.
            Assert.All(world[id], b => Assert.Equal(id is 1 or 2, b < OverworldRegion.FogOffset));
        }
        var resetTown = Assert.Single(reset.Towns, t => t.Id == town.Id);
        Assert.Equal(fresh.Towns.Single(t => t.Id == town.Id).Stock, resetTown.Stock);
        Assert.NotEqual(fresh.Sack.ItemIds, save.Sack.ItemIds);
        Assert.Equal(fresh.Sack.ItemIds, reset.Sack.ItemIds);
        Assert.Null(reset.DungeonSave);
        Assert.Equal(mode == ResetMode.Keep ? 1 : 0, reset.RosterSlots.OfType<Character>().Count(c => c.Name == "ALPHA"));
    }

    // ---- IV -------------------------------------------------------------------------------------------------------------

    private static P4CampaignSnapshot PlayedIV(GameOptions o, out P4Party fresh, TreasurySnapshot? treasury = null)
    {
        var game = Phantasie4World.NewGame(o, new SeededRandomSource(3));
        var p = game.Party;
        p.Roster[2] = new P4Member { Name = "STAY", Town = 4, GuildSlot = 2, Account = 10 };
        p.Roster[0] = new P4Member { Name = "OLD", Town = 4, GuildSlot = 0, Account = 1, Level = 1 };
        var member = p.Roster[0]!.Clone();
        member.Level = 9; // the party copy is the newer record
        p.Members.Add(member);
        p.Gold = 40;
        p.Treasury = Treasury.From(treasury);
        p.Pack[0] = 5;
        p.StoryFlags[3] = 1;
        p.HallDescendants[1] = 7;
        var save = game.Capture();
        fresh = Phantasie4World.NewGame(o, new SeededRandomSource(4)).Party;
        return save;
    }

    [OriginalDataFact]
    public void IV_Keep_WritesMembersBack_DepositsThePurse_ResetsTheRest()
    {
        var o = GameOptions.ForPreset(GameId.P4);
        var save = PlayedIV(o, out var party);
        GameReset.ResetPhantasie4(save, party, o, Phantasie4World.NewGame(o, new SeededRandomSource(5)).Tables.Towns,
            ResetMode.Keep);
        Assert.Empty(party.Members);
        Assert.Equal(9, party.Roster[0]!.Level);
        Assert.Equal(41, party.Roster[0]!.Account); // 1 + the whole purse
        Assert.Equal(10, party.Roster[2]!.Account);
        Assert.All(party.Roster.OfType<P4Member>(), m => Assert.Equal(P4TownLoop.Pendragon, m.Town));
        Assert.Equal(0, party.Gold);
        Assert.Equal(5, party.Pack[0]); // the pack is party storage (Distribute's P): it comes over
        Assert.Equal(0, party.StoryFlags[3]);
        Assert.Equal(7, party.HallDescendants[1]); // the Hall stays
    }

    [OriginalDataFact]
    public void IV_Keep_TreasuryOn_TheTreasuryStaysAsItIs()
    {
        var o = GameOptions.ForPreset(GameId.P4).With("treasury", "trip");
        var save = PlayedIV(o, out var party, new TreasurySnapshot { Balance = 1001, Trip = 4 });
        GameReset.ResetPhantasie4(save, party, o, Phantasie4World.NewGame(o, new SeededRandomSource(5)).Tables.Towns,
            ResetMode.Keep);
        Assert.Equal(1001 + 40 + 11, party.Treasury.Balance); // the purse and the two accounts (1 + 10) join it
        Assert.Equal(4, party.Treasury.Trip);
        Assert.All(party.Roster.OfType<P4Member>(), m => Assert.Equal(0, m.Account));
    }

    [OriginalDataFact]
    public void IV_ResetFile_LoadsAgain()
    {
        var o = GameOptions.ForPreset(GameId.P4);
        var save = PlayedIV(o, out _);
        var path = Path.Combine(Path.GetTempPath(), $"reset-p4-{Guid.NewGuid():N}.json");
        try
        {
            Phantasie4SaveCodec.WriteJsonFile(path, save);
            GameReset.ResetPhantasie4(path, ResetMode.Keep);
            var game = Phantasie4World.RestoreCampaign(Phantasie4SaveCodec.ReadJsonFile(path), new SeededRandomSource(9));
            Assert.Equal(P4Place.Town, game.Place);
            Assert.Equal(9, game.Party.Roster[0]!.Level);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [OriginalDataFact]
    public void IV_Purge_KeepsOnlyTheHall()
    {
        var o = GameOptions.ForPreset(GameId.P4);
        var save = PlayedIV(o, out var party);
        GameReset.ResetPhantasie4(save, party, o, Phantasie4World.NewGame(o, new SeededRandomSource(5)).Tables.Towns,
            ResetMode.Purge);
        Assert.All(party.Roster, m => Assert.Null(m));
        Assert.Equal(7, party.HallDescendants[1]);
    }
}
