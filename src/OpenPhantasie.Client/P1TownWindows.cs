using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>
/// s231: I Amiga's town windows as drawing steps (pack <c>map_requesters.windows</c>, <see cref="TownWindowLayout"/>):
/// requester 6 "WHO WILL SHOP?", 5 the Mystic, 15 the Inn's report, 18 the Inn's item hand-out. Pure, as
/// <see cref="P1MapRequesters"/>. A button's <see cref="RequesterHit.Index"/> is <see cref="ButtonIndex"/> + its place.
/// </summary>
public static class P1TownWindows
{
    public const string Shop = "who_will_shop", Mystic = "mystic", Inn = "inn_report", HandOut = "hand_out", EachShare = "each_share";

    public const int ButtonIndex = 100;

    private static string Cut(string s, int n) => s.Length > n ? s[..n] : s;

    /// <summary>A member's row on requester 6 (h24 <c>+0xd2</c> <c>"  %-10.9s%-9.8s%-8.7s%-5s"</c>: name, race, class, status).</summary>
    public static string ShopRow(Character m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return UiText.F("p1town.shop_row", Cut(m.Name, 9), Cut(InspectDialog.Named(InspectDialog.RaceNames, (int)m.Race), 8),
            Cut(InspectDialog.Named(InspectDialog.ClassNames, (int)m.Class), 7), InspectDialog.Named(InspectDialog.StatusNames, (int)m.Status));
    }

    /// <summary>The Inn's row (h26 <c>+0x9d6</c>): an OK member rests, with MAGIC INCREASES when <paramref name="raised"/>; any other rests in peace.</summary>
    public static string InnRow(Character m, bool raised)
    {
        ArgumentNullException.ThrowIfNull(m);
        return m.Status != CharacterStatus.Ok ? UiText.F("p1town.resting_in_peace", Cut(m.Name, 9))
            : UiText.F("p1town.is_resting", Cut(m.Name, 9), raised ? GameText.S("core.inn.magic_increases") : "").TrimEnd();
    }

    /// <summary>The Mystic's three filled texts (h23 <c>+0x7b2</c>): the score, the tier, and for tiers 2–4 "THE GODS." or, at 4
    /// with the runes, "THE GODS AND FACE THE TESTS." (else blank).</summary>
    public static IReadOnlyList<string> MysticRows(MysticReading reading) =>
    [
        UiText.F("p1town.mystic_score", reading.Score),
        reading.TierText,
        reading.GodsText.Trim(),
    ];

    /// <summary>Requester 7's two filled texts (h29 <c>+0x76c</c>): one share's gold and experience.</summary>
    public static IReadOnlyList<string> ShareRows(long gold, long experience) =>
        [UiText.F("p1town.each_share_gold", gold), UiText.F("p1town.each_share_xp", experience)];

    /// <summary>A member's row on requester 18 (h9 <c>+0x64</c> <c>"%c %-10.9s%-4.3s%4d%4d%4d"</c>: weapon, armor, shield points);
    /// blank for a member with nine items (h8 <c>+0x97a</c>).</summary>
    public static string HandOutRow(int slot, Character m, string className)
    {
        ArgumentNullException.ThrowIfNull(m);
        return CarriedItems.IsFull(m) ? ""
            : UiText.F("p1town.hand_out_row", slot + 1, Cut(m.Name, 9), Cut(className, 3), m.WeaponDamageB, m.ArmorSoak, m.ShieldSoak);
    }

    /// <summary>An item's row (h8 <c>+0x4a8</c>, <c>"%-9s%13s"</c> around <c>":%3d %c "</c> and the numbers of the members who can
    /// use it; a name longer than nine keeps its letters, as printf does).</summary>
    public static string ItemRow(int id, string name, Party party, GearRules gear)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(gear);
        if (!ItemRules.IsEquipment(id))
            return name;
        var kind = GameText.S(id < 21 ? "core.item.kind_shield" : id < 41 ? "core.item.kind_armor"
            : ItemRules.IsBow(id) ? "core.item.kind_bow" : "core.item.kind_weapon");
        var users = string.Concat(party.Members.Select((m, i) => gear.CanUse(m, id) ? (char)('1' + i) : ' '));
        var tail = $":{gear.Points(id),3} {kind} {users}";
        return $"{name,-9}{tail,13}".TrimEnd();
    }

    /// <summary>
    /// The window <paramref name="key"/> with its <paramref name="rows"/> (and the hand-out's <paramref name="items"/>), or null
    /// when the pack has none. A click on row i sends <paramref name="rowKey"/>(i) (null: the row takes none), on button i
    /// <paramref name="buttonKey"/>(i).
    /// </summary>
    public static RequesterScene? Scene(MapRequestersLayout layout, string key, IReadOnlyList<string> rows, Func<int, Keys>? rowKey,
        Func<int, Keys> buttonKey, IReadOnlyList<string>? items = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(buttonKey);
        if (layout.TownPalette is not { } palette || !layout.Windows.TryGetValue(key, out var w))
            return null;
        var b = w.Box;
        var ops = new List<RequesterOp>();
        P1MapRequesters.Frame(ops, b, w.FillPen, w.Borders);
        foreach (var t in w.Texts)
            P1MapRequesters.Text(ops, b, (t.X, t.Y), t.Pen, UiText.S(t.Text));
        var hits = new List<RequesterHit>();
        for (var i = 0; i < rows.Count && i < w.Rows.Count; i++)
        {
            var (x, y, pen) = w.Rows[i];
            if (rows[i].Length > 0)
                P1MapRequesters.Text(ops, b, (x, y), pen, rows[i]);
            if (rowKey is not null && w.RowSize.W > 0 && rows[i].Length > 0) // a blank row (nine items) takes no click (seen live s231)
                hits.Add(new RequesterHit(new Box(b.X + x - 1, b.Y + y - 1, w.RowSize.W, w.RowSize.H), rowKey(i), i));
        }
        for (var i = 0; i < (items?.Count ?? 0) && i < w.Items.Count; i++)
            P1MapRequesters.Text(ops, b, (w.Items[i].X, w.Items[i].Y), w.Items[i].Pen, items![i]);
        for (var i = 0; i < w.Buttons.Count; i++)
        {
            var g = w.Buttons[i];
            var r = new Box(b.X + g.Rect.X, b.Y + g.Rect.Y, g.Rect.W, g.Rect.H);
            P1MapRequesters.Button(ops, r, g.FacePen, g.BorderPen, UiText.S(g.Label), g.TextX, g.TextY, g.TextPen);
            hits.Add(new RequesterHit(r, buttonKey(i), ButtonIndex + i));
        }
        return new RequesterScene(palette, ops, hits);
    }
}
