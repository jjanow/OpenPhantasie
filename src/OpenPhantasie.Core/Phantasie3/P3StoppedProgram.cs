namespace OpenPhantasie.Core;

/// <summary>III's event program stopped at an item, a menu or a text page: the square and where it carries on.</summary>
public sealed class P3StoppedProgram : StoppedEvent
{
    /// <summary>The event square the program belongs to.</summary>
    public byte Square { get; set; }

    /// <summary>Offset of the next op (none when ≤ 0).</summary>
    public int NextOp { get; set; }

    /// <summary>
    /// The program that ran this one as a sub-square (op 22) and carries on once it ends, or null. Chains as deep as the
    /// sub-squares go.
    /// </summary>
    public P3StoppedProgram? Caller { get; set; }

    /// <summary>
    /// The program stopped at an event text that waits for a key (<see cref="GameSession.DungeonPage"/>); the
    /// acknowledgement runs on from <see cref="NextOp"/>, then <see cref="Caller"/>.
    /// </summary>
    public bool TextWait { get; set; }

    /// <summary>The program waits while a menu is answered: the answer's own program runs first, then this one.</summary>
    public bool AtMenu { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public override bool AtPage => TextWait;
}
