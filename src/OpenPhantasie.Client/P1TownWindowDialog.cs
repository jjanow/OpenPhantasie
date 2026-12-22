using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>I Amiga's town windows with a moment of their own in the remaster (s231, FORMAT.md "Requesters and holds, s231").</summary>
public enum P1TownWindowKind
{
    /// <summary>Requester 6, "WHO WILL SHOP?" (h8 <c>+0x76</c>): each time the Armory opens and for another shopper.</summary>
    Shop,

    /// <summary>Requester 5, the Mystic (h8 <c>+0xd84</c> → h23 <c>+0x7b2</c>).</summary>
    Mystic,

    /// <summary>Requester 15, the Inn's report with DISTRIBUTE and EXIT INN (h8 <c>+0x6be</c> → h26 <c>+0xaea</c>).</summary>
    Inn,

    /// <summary>Requester 7, "EACH SHARE IS:" (h8 <c>+0x16d6</c> → h29 <c>+0x76c</c>): the town entry's report of D-037's split.</summary>
    Share,
}

/// <summary>
/// s231: the open one of I Amiga's town windows, as a dialog: it owns the keys, the Client draws it with
/// <see cref="P1TownWindows"/>. An answer closes it and waits in <see cref="TakeAnswer"/>: the shopper's slot or
/// <see cref="Cancel"/>; the Inn's <see cref="Distribute"/> or <see cref="Cancel"/> (EXIT INN); the Mystic's Cancel (O.K.).
/// The Amiga takes the mouse only; the cursor is the remaster's, for keys and the pad.
/// </summary>
public sealed class P1TownWindowDialog : IModalDialog
{
    public const int Cancel = -1;
    public const int Distribute = 1;

    private int? _answer;
    private int _choices;

    public P1TownWindowKind Kind { get; private set; }

    public bool IsOpen { get; private set; }

    /// <summary>The filled rows (members; the Mystic's score, tier and "THE GODS." line).</summary>
    public IReadOnlyList<string> Rows { get; private set; } = [];

    /// <summary>Shop: the member row; Inn: 0 DISTRIBUTE, 1 EXIT INN.</summary>
    public int Cursor { get; private set; }

    /// <summary>An arrow moved the cursor in this window: it is drawn from then on (the Amiga draws none).</summary>
    public bool CursorShown { get; private set; }

    public string Help => Kind switch
    {
        P1TownWindowKind.Shop => UiText.S("p1town.shop_help"),
        P1TownWindowKind.Mystic or P1TownWindowKind.Share => UiText.S("p1town.mystic_help"),
        _ => UiText.S("p1town.inn_help"),
    };

    public void Open(P1TownWindowKind kind, IReadOnlyList<string> rows, int cursor = 0)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Kind = kind;
        Rows = rows;
        _choices = kind switch { P1TownWindowKind.Shop => rows.Count, P1TownWindowKind.Mystic or P1TownWindowKind.Share => 1, _ => 2 };
        Cursor = Math.Clamp(cursor, 0, Math.Max(0, _choices - 1));
        CursorShown = false;
        _answer = null;
        IsOpen = true;
    }

    /// <summary>Closes without an answer (a load, the main menu).</summary>
    public void Close()
    {
        IsOpen = false;
        _answer = null;
    }

    /// <summary>An answer is given and not taken yet: its tone and effect are still to come.</summary>
    public bool AnswerWaiting => _answer is not null;

    /// <summary>The answer given since the last call, once.</summary>
    public int? TakeAnswer()
    {
        var a = _answer;
        _answer = null;
        return a;
    }

    public string? HandleKeys(IEnumerable<Keys> newKeys, GameSession session)
    {
        foreach (var key in newKeys)
        {
            int? answer = null;
            if (key is Keys.Up or Keys.Left or Keys.Down or Keys.Right)
            {
                if (_choices > 1)
                {
                    Cursor = Math.Clamp(Cursor + (key is Keys.Up or Keys.Left ? -1 : 1), 0, _choices - 1);
                    CursorShown = true;
                }
            }
            else if (key is Keys.Escape or Keys.Back or Keys.E)
                answer = Cancel;
            else if (key is Keys.Enter or Keys.Space)
                answer = Kind switch
                {
                    P1TownWindowKind.Shop => _choices > 0 ? Cursor : Cancel,
                    P1TownWindowKind.Inn when Cursor == 0 => Distribute,
                    _ => Cancel,
                };
            else if (Kind == P1TownWindowKind.Inn && key == Keys.D)
                answer = Distribute;
            else if (Kind == P1TownWindowKind.Shop && DialogKeys.Digit(key) is var d and >= 1 && d <= _choices)
                answer = d - 1;
            if (answer is not { } given)
                continue;
            _answer = given;
            IsOpen = false;
            return null;
        }
        return null;
    }

    public IReadOnlyList<string> Lines(GameSession session, GameDataRepository data) => Rows;
}
