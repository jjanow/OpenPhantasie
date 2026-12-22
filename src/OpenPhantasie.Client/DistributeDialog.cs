using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>
/// The DOS item hand-out screen (OV1 <c>0x2bed</c>, <c>town-menus.md</c> §Distribute) over
/// <see cref="GameSession.ItemDistribution"/>: "NAME CLASS WPN ARM SHL #", the SELL row (carried gold) and the SACK row
/// (found items), one row per member, then the pooled items with "&lt;====" on the current one. The DOS menu cursor moves
/// over SELL, SACK and the members and starts on member 1; Enter gives. The manual's keys work too: 1–6 a member, 7 sell.
/// There is no cancel (DOS asks again until every item is placed); a refused pick (full member / sack) beeps in DOS.
/// A game with its own worn columns (<see cref="GameSession.HandOutWornPoints"/>; III's ovl2 <c>0x0de6</c> "SH AR BW WP")
/// shows those points in place of WPN ARM SHL.
/// <para>
/// III with the game's original screens on: DOS III's own screen (<see cref="OriginalRows"/>; ovl2 <c>0x061f</c>,
/// <c>town.md</c> section 7): the current item and the next four, the members with their status or "has 9 items.", and
/// Esc sells. It has no SACK row and no item count; those are the remaster's rows, shown with the switch off.
/// </para>
/// </summary>
public sealed class DistributeDialog : IModalDialog
{
    public static string Header => UiText.S("distribute.name_class_wpn_arm_shl");

    /// <summary>The header row for <paramref name="session"/>'s game: I's, or the worn-point columns' (III: SH AR BW WP).</summary>
    public static string HeaderFor(GameSession session) =>
        session.Campaign.HandOutWornColumns(session) is null ? Header : UiText.S("distribute.name_class_sh_ar_bw_wp");

    private static string[] ClassNames => [UiText.S("distribute.thief"), UiText.S("distribute.monk"), UiText.S("distribute.ranger"), UiText.S("distribute.fighter"), UiText.S("distribute.priest"), UiText.S("distribute.wizard")];

    /// <summary>Menu row: 0 SELL, 1 SACK, 2.. members (DOS <c>[0x1674]</c>, starts at 2).</summary>
    public int Cursor { get; private set; } = 2;

    private string _note = "";

    /// <summary>s231: an arrow moved the cursor since the screen opened (I Amiga's requester draws it from then on).</summary>
    public bool CursorShown { get; private set; }

    /// <summary>s231: answers given (I Amiga's tone after each, h23 <c>+0xbf8</c>).</summary>
    public int Answers { get; private set; }

    /// <summary>s231: I Amiga's requester 18 draws the screen: a refusal goes to the message line (it has no row there).</summary>
    public bool AmigaRequester { get; set; }

    internal static string ClassName(Character m) => (uint)m.Class < ClassNames.Length ? ClassNames[(int)m.Class] : "?";

    internal static string ItemName(GameDataRepository data, int id) => data.Items.FirstOrDefault(it => it.Id == id)?.Name ?? $"#{id}";

    public bool IsOpen { get; private set; }

    /// <summary>DOS III's own screen is shown (<see cref="OriginalRows"/>).</summary>
    public bool Original { get; private set; }

    public string Help => Original ? UiText.S("distribute.p3_help") : UiText.S("distribute.up_down_enter_give_1_6");

    /// <param name="original">The game's original screens are on: a game whose hand-out is DOS III's shows that screen.</param>
    public string? Open(GameSession session, bool foundOnly = false, bool original = false)
    {
        if (session.BeginItemDistribution(foundOnly) is not { IsDone: false })
            return UiText.S("distribute.nothing_to_distribute");
        IsOpen = true;
        Original = original && session.Campaign.HandOutUsableRows;
        Cursor = 2;
        CursorShown = false;
        _note = "";
        return null;
    }

    public IReadOnlyList<string> Lines(GameSession session, GameDataRepository data)
    {
        var party = session.Party;
        string Mark(int row) => row == Cursor ? ">" : " ";
        var lines = new List<string>
        {
            HeaderFor(session),
            $"{Mark(0)}{"SELL",-22}{UiOverlays.ShownGold(session),10}",
            $"{Mark(1)}{"SACK",-31}{session.Sack.ItemCount}",
        };
        for (var i = 0; i < party.Members.Count; i++)
        {
            var m = party.Members[i];
            var name = m.Name.Length > 9 ? m.Name[..9] : m.Name;
            var cls = (uint)m.Class < ClassNames.Length ? ClassNames[(int)m.Class][..3] : "?";
            var worn = session.HandOutWornPoints(m) is { } points
                ? string.Concat(points.Select(p => $"{p,4}"))
                : $"{m.WeaponDamageB,4}{m.ArmorSoak,4}{m.ShieldSoak,4}";
            lines.Add($"{Mark(i + 2)}{i + 1,-2}{name,-11}{cls,-4}{worn}{CarriedItems.Count(m),4}");
        }
        lines.Add(_note.Length > 0 ? _note : "---------------------------------");
        // Every item still to hand out (s99): the panel scrolls when the list runs past the screen.
        var pool = session.ItemDistribution?.Remaining ?? [];
        string Name(int id) => data.Items.FirstOrDefault(it => it.Id == id)?.Name ?? $"#{id}";
        if (session.Campaign.HandOutUsableRows) // III (s208): DOS ovl2 0x061f's "Distributing: Pts: Usable?" rows
        {
            var gear = session.Gear;
            lines.AddRange(ItemDistribution.UsableHeader(party.Members.Count));
            lines.AddRange(pool.Select((id, k) =>
                ItemDistribution.UsableLine(id, Name(id), party, gear) + (k == 0 ? " <====" : "")));
            return lines;
        }
        lines.AddRange(pool.Select((id, k) =>
            ItemDistribution.ItemLine(id, Name(id), party, session.Gear) + (k == 0 ? " <====" : "")));
        return lines;
    }

    /// <summary>A colour of DOS III's hand-out (CGA 1 green, 2 red, 3 yellow).</summary>
    public enum Ink { Green, Red, Yellow }

    /// <summary>One text run: its column (DOS x − 2) and colour.</summary>
    public readonly record struct Run(int Column, string Text, Ink Ink);

    /// <summary>One row of the screen: its line (DOS y − 3), its runs, and the menu row it is (a <see cref="Cursor"/> value) or null.</summary>
    public sealed record OriginalRow(int Line, IReadOnlyList<Run> Runs, int? Menu = null);

    /// <summary>Items DOS III lists after the current one (ovl2 <c>0x07b0</c>).</summary>
    public const int ItemsAhead = 4;

    /// <summary>The lines of DOS III's screen with <paramref name="members"/> characters (header to the sale line).</summary>
    public static int OriginalLines(int members) => members + 11;

    /// <summary>
    /// DOS III's hand-out (ovl2 <c>0x061f…0x0de6</c>, <c>town.md</c> section 7) for the panel: the item rows (the current one
    /// yellow, up to four more red, a green Y or red N per member), the member rows (number, name, class, then the worn
    /// points and status, or "has 9 items." over the points), "Esc = Sell Item" and the sale price. A name longer than
    /// DOS's eight letters moves the columns after it to the right.
    /// </summary>
    public IReadOnlyList<OriginalRow> OriginalRows(GameSession session, GameDataRepository data)
    {
        var party = session.Party.Members;
        var pool = session.ItemDistribution?.Remaining ?? [];
        var gear = session.Gear;
        var rows = new List<OriginalRow>
        {
            new(0, [new(1, GameText.S("core.p3.handout_header"), Ink.Yellow)]),
            new(1, [.. party.Select((_, i) => new Run(24 + 2 * i, $"{i + 1}", Ink.Yellow))]),
        };
        for (var k = 0; k < Math.Min(pool.Count, 1 + ItemsAhead); k++)
        {
            var id = pool[k];
            var equipment = id is >= 1 and <= 100;
            var ink = k == 0 ? Ink.Yellow : Ink.Red;
            var runs = new List<Run>
            {
                new(2, data.Items.FirstOrDefault(it => it.Id == id)?.Name ?? $"#{id}", ink),
                new(20, equipment ? gear.Points(id).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : GameText.S("core.p3.handout_no_points"), ink),
            };
            for (var i = 0; i < party.Count; i++)
                runs.Add(!equipment || gear.CanUse(party[i], id)
                    ? new(24 + 2 * i, GameText.S("core.p3.handout_usable"), Ink.Green)
                    : new(24 + 2 * i, GameText.S("core.p3.handout_unusable"), Ink.Red));
            rows.Add(new(2 + k, runs));
        }
        var shift = Math.Max(0, party.Max(m => m.Name.Length) - 7);
        var header = GameText.S("ui.p3.handout_players");
        var cut = header.IndexOf(' ') + 1; // "Player:" stays over the names, the rest moves with its columns
        rows.Add(new(8, [new(2, header[..cut], Ink.Yellow), new(2 + cut + shift, header[cut..], Ink.Yellow)]));
        for (var i = 0; i < party.Count; i++)
        {
            var m = party[i];
            var runs = new List<Run>
            {
                new(0, $"{i + 1}", Ink.Yellow), new(2, m.Name, Ink.Yellow), new(10 + shift, UiText.Name(m.Class), Ink.Yellow),
            };
            if (CarriedItems.IsFull(m)) // 0x0de6: +0x26 >= 9
                runs.Add(new(18 + shift, GameText.S("ui.p3.handout_full"), Ink.Yellow));
            else
                runs.AddRange((session.HandOutWornPoints(m) ?? []).Select((p, c) => new Run(18 + 3 * c + shift, $"{p}", Ink.Yellow)));
            runs.Add(new(30 + shift, UiText.S($"p3combat.window_status.{(int)P3Fight.StatusOf(m)}"), Ink.Yellow));
            rows.Add(new(9 + i, runs, i + 2));
        }
        rows.Add(new(9 + party.Count, [new(2, GameText.S("ui.p3.handout_sell"), Ink.Yellow)], 0));
        if (session.ItemDistribution is { Current: int current } d)
            rows.Add(new(OriginalLines(party.Count) - 1, [new(10, GameText.S("ui.p3.handout_price"), Ink.Yellow), new(31, $"{d.SalePrice(current)}", Ink.Yellow)]));
        return rows;
    }

    /// <summary>The menu rows top to bottom: the members (2 ..), then Sell (0); wraps, as DOS's menus.</summary>
    private int StepOriginal(bool down, int rows)
    {
        var members = rows - 2;
        var at = Cursor == 0 ? members : Cursor - 2;
        at = (at + (down ? 1 : members)) % (members + 1);
        return at == members ? 0 : at + 2;
    }

    public string? HandleKeys(IEnumerable<Keys> newKeys, GameSession session)
    {
        var rows = session.Party.Members.Count + 2;
        foreach (var key in newKeys)
        {
            CursorShown |= key is Keys.Up or Keys.Down;
            DistributeTarget? pick = null;
            if (Original && key is Keys.Up or Keys.Down)
                Cursor = StepOriginal(key == Keys.Down, rows);
            else if (Original && key == Keys.Escape)
                pick = DistributeTarget.Sell; // "Esc = Sell Item"
            else if (key == Keys.Up)
                Cursor = Math.Max(0, Cursor - 1);
            else if (key == Keys.Down)
                Cursor = Math.Min(rows - 1, Cursor + 1);
            else if (key is Keys.Enter or Keys.Space)
                pick = new DistributeTarget(Cursor - 2);
            else if (DialogKeys.Digit(key) is var d and >= 1)
                pick = d == 7 ? DistributeTarget.Sell
                    : d == 8 && AmigaRequester ? DistributeTarget.Sack // s231: its SACK button
                    : d <= session.Party.Members.Count ? DistributeTarget.Member(d - 1) : null;
            if (pick is not { } target)
                continue;
            if (AmigaRequester && target.IsMember && target.Value < session.Party.Members.Count
                && CarriedItems.IsFull(session.Party.Members[target.Value]))
                continue; // s231, seen live: a member with nine items has a blank row, picking it does nothing
            var ok = session.GiveDistributedItem(target);
            Answers++;
            _note = ok ? "" : session.LastMessage; // DOS beeps and asks again
            if (session.ItemDistribution is null)
            {
                IsOpen = false;
                return UiText.S("distribute.done");
            }
            if (!ok && AmigaRequester)
                return _note;
            return null;
        }
        return null;
    }
}
