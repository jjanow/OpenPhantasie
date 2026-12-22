using OpenPhantasie.Client;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client.Tests;

/// <summary>
/// The files behind the save slots and Reset (<see cref="SaveSlotIo"/>): written, read back, refused, reset. In a temp
/// folder of its own, never the player's data folder.
/// </summary>
public sealed class SaveSlotIoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "phantasie-slot-io-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private static GameSession NewI(OptionPreset preset, string? hero = null)
    {
        var s = GameSessionFactory.Create(ClientSessions.Data, new SeededDosRandomSource(4));
        s.StartNewGame(GameOptions.ForPreset(GameId.P1, preset));
        if (hero is not null)
        {
            s.OpenGuild();
            Assert.True(s.TryAddToParty(s.CreateAndEnroll(hero, Race.Human, CharacterClass.Fighter), out _));
            s.LeaveGuild();
        }
        return s;
    }

    [OriginalDataFact]
    public void ISave_IsWrittenIntoANewFolder_AndLoadsByItsOwnRules()
    {
        var path = SaveSlots.PathOf(_dir, GameId.P1, 3);
        Assert.Equal(SlotLoadKind.NoFile, SaveSlotIo.Load(path, NewI(OptionPreset.Manual)).Kind);

        Assert.Null(SaveSlotIo.Write(path, NewI(OptionPreset.Dos, "ALPHA")));
        var running = NewI(OptionPreset.Manual);
        Assert.Equal(SlotLoadKind.Loaded, SaveSlotIo.Load(path, running).Kind); // D-069 dos: nothing asked
        Assert.Equal("ALPHA", Assert.Single(running.Party.Members).Name);

        Assert.Null(SaveSlotIo.Write(path, NewI(OptionPreset.Manual, "BRAVO")));
        var asked = SaveSlotIo.Load(path, running);
        Assert.Equal(SlotLoadKind.Asks, asked.Kind); // manual: which character?
        Assert.Contains(asked.File!.RosterSlots, c => c?.Name == "BRAVO");
        Assert.Equal("ALPHA", Assert.Single(running.Party.Members).Name); // the running game waits for the answer
    }

    [OriginalDataFact]
    public void ABrokenFile_IsRefusedWithAReason_AndTheGameGoesOn()
    {
        Directory.CreateDirectory(_dir);
        var path = SaveSlots.PathOf(_dir, GameId.P1, 1);
        File.WriteAllText(path, "not a save");
        var s = NewI(OptionPreset.Manual, "ALPHA");
        var load = SaveSlotIo.Load(path, s);
        Assert.Equal(SlotLoadKind.Failed, load.Kind);
        Assert.NotEmpty(load.Error);
        Assert.Equal("ALPHA", Assert.Single(s.Party.Members).Name);

        Assert.Null(SaveSlotIo.LoadP4(path, new SeededRandomSource(1), out var error));
        Assert.NotEmpty(error);
        Assert.NotNull(SaveSlotIo.Reset(new SaveSlot(GameId.P1, 1, path), ResetMode.Keep));
        Assert.Equal("not a save", File.ReadAllText(path)); // a reset that can't read the save writes nothing
    }

    [OriginalDataFact]
    public void AWriteThatFails_SaysWhy()
    {
        Directory.CreateDirectory(_dir);
        var blocked = Path.Combine(_dir, "a-file");
        File.WriteAllText(blocked, "");
        Assert.NotNull(SaveSlotIo.Write(Path.Combine(blocked, "savegame.json"), NewI(OptionPreset.Manual)));
    }

    [OriginalDataFact]
    public void IVSave_IsWrittenReadBackAndReset()
    {
        var slot = new SaveSlot(GameId.P4, 2, SaveSlots.PathOf(_dir, GameId.P4, 2));
        var game = Phantasie4World.NewGame(GameOptions.ForPreset(GameId.P4), new SeededRandomSource(3));
        game.Party.Gold = 77;
        Assert.Null(SaveSlotIo.WriteP4(slot.Path, game));
        Assert.Equal(77, SaveSlotIo.LoadP4(slot.Path, new SeededRandomSource(1), out var error)!.Party.Gold);
        Assert.Equal("", error);
        Assert.Null(SaveSlotIo.Reset(slot, ResetMode.Purge));
        Assert.Equal(0, SaveSlotIo.LoadP4(slot.Path, new SeededRandomSource(1), out _)!.Party.Gold);
    }

    [OriginalDataFact]
    public void ISave_IsResetInPlace()
    {
        var slot = new SaveSlot(GameId.P1, 2, SaveSlots.PathOf(_dir, GameId.P1, 2));
        var s = NewI(OptionPreset.Dos, "ALPHA");
        s.Party.GoldCarried = 5;
        Assert.Null(SaveSlotIo.Write(slot.Path, s));
        Assert.Null(SaveSlotIo.Reset(slot, ResetMode.Keep));
        var kept = SessionCodec.ReadJsonFile(slot.Path);
        Assert.Contains(kept.RosterSlots, c => c?.Name == "ALPHA");
        Assert.Empty(kept.PartySlotIndices);
        Assert.Equal(0, kept.PartyGold);
    }
}
