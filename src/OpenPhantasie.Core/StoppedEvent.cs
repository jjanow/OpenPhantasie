namespace OpenPhantasie.Core;

/// <summary>
/// A dungeon event stopped at a question or a page, as the campaign that stopped it left it: the shared loop only keeps and
/// saves it (<see cref="GameSession.PendingStoppedEvent"/>, <c>DungeonSnapshot.StoppedEvent</c>) and hands it back to
/// <see cref="ICampaign.ResumeDungeonScript"/>. Each game has its own type: <see cref="DungeonScriptStop"/> (I, II) and
/// <see cref="P3StoppedProgram"/> (III).
/// </summary>
public abstract class StoppedEvent
{
    /// <summary>The event waits at a page for a key (<see cref="GameSession.DungeonPage"/>), not at an item or a menu.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public virtual bool AtPage => false;
}

/// <summary>
/// I's and II's event script stopped at op 6 (<see cref="DungeonScriptEnd.OfferItem"/>): the interpreter's locals.
/// Plain settable properties, so a save taken at the KEEP IT? prompt can hold it.
/// </summary>
public sealed class DungeonScriptStop : StoppedEvent
{
    public byte Feature { get; set; }

    /// <summary>Buffer offset of the next op; <see cref="OpsDone"/> = ops run so far (≥ <see cref="DungeonScript.MaxOps"/>: none left).</summary>
    public int NextOp { get; set; }
    public int OpsDone { get; set; }

    /// <summary><c>[0x64e6]</c> for the end check (op 5/17 with <c>a = 0</c> before the give).</summary>
    public int PendingMonster { get; set; }
    public bool SurpriseFirstRound { get; set; } = SurpriseFlags.Normal.FirstRound;
    public int SurpriseMonsterHold { get; set; } = SurpriseFlags.Normal.MonsterHold;

    /// <summary>The event cell (op 16 traps it), the event message, the menu choice and the script id.</summary>
    public int CellX { get; set; }
    public int CellY { get; set; }
    public int MessageId { get; set; }
    public int Choice { get; set; }
    public int ScriptId { get; set; }
}
