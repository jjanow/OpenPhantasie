using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>
/// QoL SAVE SLOTS (<c>docs/plan/12-save-slots.md</c>, <see cref="GameSettings.SaveSlots"/>): the shell's side of the slot
/// picker (<see cref="SaveSlotScreen"/>). Save and Load in every game open it when the game's switch is on (IV off: its
/// original's Save page on the same three slots, <see cref="P4DungeonScreen.OriginalSlots"/>); picking a game
/// on the main menu opens it on NEW GAME and the game's saves when any slot holds one. The autosave on leaving town keeps
/// writing the game's one save (the AUTO slot) and never asks.
/// </summary>
public partial class Game1
{
    private readonly SaveSlotScreen _slotScreen = new();

    /// <summary>Opens the picker on <paramref name="game"/>'s slots (Save: the numbered ones; Load / Start: all).</summary>
    private void OpenSaveSlots(GameId game, SaveSlotMode mode)
    {
        var slots = SaveSlotRouting.Offered(ClientSettings.DataDirectory, game, mode);
        _slotScreen.Open(game, mode, SaveSlots.Describe(slots), PlaceNamer(game));
    }

    /// <summary>
    /// A game picked on the main menu (after its title splash): with SAVE SLOTS on and a save in any slot, the picker on
    /// NEW GAME and the saves; else a new game, as before.
    /// </summary>
    private void StartOrOfferSaves(GameId game)
    {
        if (SaveSlotRouting.OffersSaves(ClientSettings.DataDirectory, game, _settings.Game(game).SaveSlots))
        {
            OpenSaveSlots(game, SaveSlotMode.Start);
            return;
        }
        StartNew(game);
    }

    private void StartNew(GameId game)
    {
        if (game == GameId.P4)
            StartNewPhantasie4();
        else
            StartGame(game);
    }

    /// <summary>IV's save of slot <paramref name="slot"/> (1–3; IV always has its original's three, either way the switch is).</summary>
    private static string P4SlotPath(int slot) => SaveSlotRouting.P4SlotPath(ClientSettings.DataDirectory, slot);

    /// <summary>The picker closed: runs its pick (Esc on Save says nothing was saved).</summary>
    private void RunSaveSlotPick()
    {
        var game = _slotScreen.Game;
        var mode = _slotScreen.Mode;
        var pick = _slotScreen.TakePick();
        var slot = pick?.Slot;
        switch (SaveSlotRouting.Pick(game, mode, pick, _p4 is not null, _session is not null))
        {
            case SlotPickAction.NotSavedP4:
                _p4!.Note = UiText.S("saveslots.not_saved");
                break;
            case SlotPickAction.NotSaved:
                SetFeedback(UiText.S("saveslots.not_saved"), HelpForMode(_session!.Mode));
                break;
            case SlotPickAction.WriteP4:
                WriteP4Save(slot!.Path, slot);
                break;
            case SlotPickAction.Write:
                WriteSave(slot!.Path, slot);
                break;
            case SlotPickAction.LoadP4:
                LoadP4From(slot!.Path);
                break;
            case SlotPickAction.Load:
                LoadFrom(slot!.Path);
                break;
            case SlotPickAction.OpenReset:
                OpenResetFor(slot!);
                break;
            case SlotPickAction.StartNew:
                StartNew(game);
                break;
            case SlotPickAction.StartP4Slot:
                LoadSavedPhantasie4(slot!.Number);
                break;
            case SlotPickAction.StartThenLoad:
                StartGame(game); // as F9 after a new game: the save's own rules replace the new game's
                LoadFrom(slot!.Path);
                _startedForLoad = _continueDialog.IsOpen; // Esc there goes back to the picker (BackFromStartedLoad)
                break;
            case SlotPickAction.UseSource:
                _withSource?.Invoke(slot!.Path);
                break;
        }
    }

    /// <summary>A new game was built only to load a slot picked on the main menu, and the load still asks (D-069).</summary>
    private bool _startedForLoad;

    /// <summary>What reads the save picked in the picker's Source mode.</summary>
    private Action<string>? _withSource;

    /// <summary>
    /// The Continue dialog closed after a main-menu load: when nothing was loaded, the new game built for it goes and the
    /// picker is back where the player came from. True = the session is gone.
    /// </summary>
    private bool BackFromStartedLoad(bool loaded)
    {
        var back = SaveSlotRouting.BackToMenu(_startedForLoad, _continueDialog.IsOpen, loaded);
        if (!_continueDialog.IsOpen)
            _startedForLoad = false;
        if (!back)
            return false;
        var game = _session!.Game;
        ReturnToMainMenu();
        OpenSaveSlots(game, SaveSlotMode.Start);
        return true;
    }

    /// <summary>
    /// Runs <paramref name="then"/> with the save of <paramref name="from"/> a transfer starts on: picked on the slot picker
    /// when several slots hold one, else the only one (<see cref="ClientSettings.ReadSavePathFor"/>). Esc starts nothing.
    /// </summary>
    private void WithSourceSave(GameId from, Action<string> then)
    {
        var choice = SaveSlotRouting.SourceChoice(ClientSettings.DataDirectory, from, _settings.Game(from).SaveSlots);
        if (choice.Count == 0)
        {
            then(ClientSettings.ReadSavePathFor(from));
            return;
        }
        _withSource = then;
        _slotScreen.Open(from, SaveSlotMode.Source, SaveSlots.Describe(choice), PlaceNamer(from));
    }

    /// <summary>Writes IV's campaign to <paramref name="path"/> (<paramref name="slot"/>: the slot it is, for the note).</summary>
    private void WriteP4Save(string path, SaveSlot? slot)
    {
        if (SaveSlotIo.WriteP4(path, _p4!.Game) is { } error)
        {
            _p4.Note = UiText.F("saveslots.save_failed_x", error); // IV's table has no game.* ids
            return;
        }
        _p4.Note = slot is null ? UiText.S("p4.dungeon.saved") : UiText.F("saveslots.saved_x", SaveSlotScreen.Label(slot));
        _p4.ShowNowSaving(_assets?.Pack?.CommandPanels);
    }

    /// <summary>F9's load of IV's save at <paramref name="path"/> onto the running IV screen.</summary>
    private void LoadP4From(string path)
    {
        if (SaveSlotIo.LoadP4(path, new SeededRandomSource(Environment.TickCount), out var error) is { } saved)
            _p4!.Replace(saved);
        else
            _p4!.Note = UiText.F("p4.dungeon.load_failed_x", error);
    }

    /// <summary>
    /// Names a slot's town for the picker when the game's names are at hand: I–III's towns from the running game's data
    /// (or, from the main menu, the game's data read for it), IV's from the running campaign's tables. Null = its number.
    /// </summary>
    private Func<SavePlace, int?, string?> PlaceNamer(GameId game)
    {
        if (game == GameId.P4)
        {
            var ids = _p4?.Game.Tables.Service.TownNameIds ?? P4TownNameIds();
            var names = UiText.For(GameId.P4); // over the main menu another game's table (or none) is current
            return (place, n) => place == SavePlace.Town && ids is not null && n is int i && i > 0 && i < ids.Count
                ? names.Get(ids[i]) : null;
        }
        var data = _session?.Game == game ? _data : TryLoadData(game);
        return (place, n) => place == SavePlace.Town && data is not null && n is int id && data.Towns.Any(t => t.Id == id)
            ? data.GetTown(id).Name : null;
    }

    /// <summary>IV's town name ids from its rule tables (the main menu has no campaign running); null when they can't be read.</summary>
    public static IReadOnlyList<string>? P4TownNameIds()
    {
        try
        {
            return Phantasie4RuleTables.Load(Path.Combine(GameDataRepository.DefaultPathFor(GameId.P4), Phantasie4RuleTables.FileName))
                .Tables.Service.TownNameIds;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                       or System.Text.Json.JsonException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static GameDataRepository? TryLoadData(GameId game)
    {
        try
        {
            return GameDataRepository.Load(GameDataRepository.DefaultPathFor(game));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                       or System.Text.Json.JsonException or KeyNotFoundException)
        {
            return null;
        }
    }
}
