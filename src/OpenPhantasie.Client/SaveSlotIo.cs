using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>What <see cref="SaveSlotIo.Load"/> did with a I–III save file.</summary>
public enum SlotLoadKind
{
    /// <summary>There is no such file.</summary>
    NoFile,

    /// <summary>D-069 <c>dos</c> (the file's own rules): the saved party is loaded, nothing to ask.</summary>
    Loaded,

    /// <summary>D-069 (manual): <see cref="SlotLoad.File"/> waits for the Guild number (or the party list).</summary>
    Asks,

    /// <summary>A save of an older remaster version: refused.</summary>
    Old,

    /// <summary>The file can't be read or doesn't fit the game: <see cref="SlotLoad.Error"/>.</summary>
    Failed,
}

/// <summary>The outcome of <see cref="SaveSlotIo.Load"/>.</summary>
public sealed record SlotLoad(SlotLoadKind Kind, SessionSnapshot? File = null, string Error = "");

/// <summary>
/// The file work behind the save slots (<c>docs/plan/12-save-slots.md</c>) and Reset the game: what <see cref="SaveSlotRouting"/>
/// decided, done on the files. No graphics device; <see cref="Game1"/> shows the outcome. A write or reset returns null when
/// it worked, else the reason.
/// </summary>
public static class SaveSlotIo
{
    /// <summary>
    /// Writes I–III's running game to <paramref name="path"/> (its folder is made when missing), then what goes with it
    /// (<paramref name="also"/>: the shell's own files), whose failure counts too.
    /// </summary>
    public static string? Write(string path, GameSession session, Action? also = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Try(() =>
        {
            SessionCodec.WriteJsonFile(InFolder(path), session.CaptureSnapshot());
            also?.Invoke();
        });
    }

    /// <summary>Writes IV's campaign to <paramref name="path"/>.</summary>
    public static string? WriteP4(string path, Phantasie4Campaign game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return Try(() => Phantasie4SaveCodec.WriteJsonFile(InFolder(path), game.Capture()));
    }

    /// <summary>
    /// F9 in I–III: reads <paramref name="path"/> and, when its rules ask nothing (D-069 <c>dos</c>), loads its party into
    /// <paramref name="session"/> and runs <paramref name="loaded"/>; else the caller asks which character to call up.
    /// </summary>
    public static SlotLoad Load(string path, GameSession session, Action? loaded = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!File.Exists(path))
            return new(SlotLoadKind.NoFile);
        try
        {
            var file = SessionCodec.ReadJsonFile(path);
            if (!GameSession.ContinuesWithoutAsking(file, session.Game))
                return new(SlotLoadKind.Asks, file);
            session.ContinueSavedParty(file);
            loaded?.Invoke();
            return new(SlotLoadKind.Loaded, file);
        }
        catch (OldSaveFormatException)
        {
            return new(SlotLoadKind.Old);
        }
        catch (Exception ex) // whatever is wrong with the file, the running game goes on and says so
        {
            return new(SlotLoadKind.Failed, Error: ex.Message);
        }
    }

    /// <summary>IV's campaign restored from <paramref name="path"/>, or null with the reason.</summary>
    public static Phantasie4Campaign? LoadP4(string path, IRandomSource rng, out string error)
    {
        Phantasie4Campaign? game = null;
        error = Try(() => game = Phantasie4World.RestoreCampaign(Phantasie4SaveCodec.ReadJsonFile(path), rng)) ?? "";
        return game;
    }

    /// <summary>Resets the save in <paramref name="slot"/> (<see cref="GameReset"/>): the file is rewritten, or left alone when it can't be read.</summary>
    public static string? Reset(SaveSlot slot, ResetMode mode)
    {
        ArgumentNullException.ThrowIfNull(slot);
        return Try(() =>
        {
            if (slot.Game == GameId.P4)
                GameReset.ResetPhantasie4(slot.Path, mode);
            else
                GameReset.ResetSession(slot.Path, GameDataRepository.DefaultPathFor(slot.Game), mode, GameReset.DosFogFor(slot.Game));
        });
    }

    private static string InFolder(string path)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } dir)
            Directory.CreateDirectory(dir);
        return path;
    }

    private static string? Try(Action work)
    {
        try
        {
            work();
            return null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or KeyNotFoundException
                                       or InvalidOperationException or UnauthorizedAccessException
                                       or System.Text.Json.JsonException or OldSaveFormatException)
        {
            return ex.Message;
        }
    }
}
