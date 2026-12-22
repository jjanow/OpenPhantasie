using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>
/// s163: the item windows in the picture's place (FORMAT.md 6.9 "Item lists"): the Armory (<c>_armory</c> /
/// <c>_itemlist</c>), Share out (<c>_distribute</c> / <c>_dvitmlst</c>), Trade, U Use and Identify (<c>_trade</c>,
/// <c>_setuse</c>, <c>_setident</c> / <c>_tritmlst</c>), each the titled 312 × 352 window <c>_wopen(-1, 160, 32, 312, 352,
/// 1, title)</c> with the original's rows: the letter in colour 2, the icon, the name, the points / price / users columns
/// at their x, the headers, the colour-0 line and the sunken frames. The text column keeps its lines and keys (as the
/// training hall's); a click on a row presses its key. s165: Share out's equipment table under its divider
/// (<c>_init_eq</c> / <c>_disp_eq</c>), its rows the member buttons.
/// </summary>
public sealed partial class P4DungeonScreen
{
    /// <summary>One row of an item window: its item, letter (null: none), name and the columns' text (null: blank).</summary>
    public sealed record ItemWindowRow(int Item, char? Letter, string Name, string? Points, string? Price,
        IReadOnlyList<int> Users, bool Lit = false);

    /// <summary>The item window up now: its titled key (the title), the layout's key, the rows and the member's name.</summary>
    private (string Key, string Layout, List<ItemWindowRow> Rows, string? Member, string? Message)? CurrentItemWindow()
    {
        if (!Game.LoopBuilt || Game.Battle is not null || Game.Services is not { } s || Extras?.ItemWindows is null)
            return null;
        string? key = null;
        IReadOnlyList<P4Choice> choices = [];
        int? marked = null;
        if (MenuOpen && M!.Prompt == P4MenuPrompt.Pick && M.IconMenu is "_setuse" or "_setident" or "_trade")
            (key, choices, marked) = (M.IconMenu, M.Choices, M.Marked);
        else if (MenuOpen && M!.Prompt == P4MenuPrompt.Wait && M.Appraised is { } appraised)
        {
            // _ident_mi's text goes over the item window (window 33); the list stays.
            (key, marked) = ("_setident", M.Marked);
            choices = [.. appraised.Items.Select(i => new P4Choice("", i != 0, i))];
        }
        else if (!MenuOpen && Game.Place == P4Place.Town && W.Prompt == P4TownPrompt.Pick
                 && W.IconMenu is "_armory" or "_trade" or "_distribute")
            (key, choices, marked) = (W.IconMenu, W.Choices, W.Marked);
        else if (!MenuOpen && Game.Place == P4Place.Town && W.Prompt == P4TownPrompt.Wait && W.ShareOutDone)
            key = "_distribute"; // _distribute's _spc_wait comes before its _wclose
        if (key is null || Extras.Titled?.ContainsKey(key) != true)
            return null;
        var members = Game.Party.Members;
        IReadOnlyList<int> Users(int item) => s.Items[item] is { } info
            ? [.. members.Select((m, i) => (m, i)).Where(p => P4Equipment.CanUse(info, p.m)).Select(p => p.i)] : [];
        int Points(int item) => P4Town.ItemPoints(Game.Options, Game.Tables.Towns, item, s.Items[item]?.Points ?? 0);
        var rows = new List<ItemWindowRow>();
        string? message = null;
        switch (key)
        {
            case "_armory":
            {
                var who = marked ?? 0;
                var notUsable = Extras.ItemWindows.Windows.GetValueOrDefault("_armory")?.NotUsable is { } nu
                    ? PanelText(nu.Label, nu.Text) : "N-U";
                foreach (var (c, i) in choices.TakeWhile(c => c.Item != 0).Select((c, i) => (c, i)))
                {
                    var usable = who < members.Count && s.Items[c.Item] is { } info && P4Equipment.CanUse(info, members[who]);
                    rows.Add(new(c.Item, (char)('A' + i), s.Items.Name(c.Item),
                        c.Item is >= 1 and <= 84 ? usable ? PaddedAmount(Points(c.Item), 4) : notUsable : null,
                        PaddedAmount(W.ShopPrice(c.Item), 5), []));
                }
                message = W.Box.LastOrDefault(l => l.Length > 0);
                break;
            }
            case "_distribute":
                foreach (var (item, i) in new[] { W.HeldItem }.Concat(W.Queue).Where(x => x != 0).Take(DistributeRows).Select((x, i) => (x, i)))
                    rows.Add(new(item, null, s.Items.Name(item), item is >= 1 and <= 84 ? PaddedAmount(Points(item), 3) : null,
                        null, Users(item), Lit: i == 0));
                break;
            default: // _trade / _setuse / _setident: the member's nine carried slots
                foreach (var (c, i) in choices.Take(P4Member.CarriedSlots).Select((c, i) => (c, i)))
                    rows.Add(c.Item == 0 ? new(0, null, "", null, null, [])
                        : new(c.Item, (char)('A' + i), s.Items.Name(c.Item),
                            c.Item is >= 1 and <= 84 ? PaddedAmount(Points(c.Item), 3) : null, null, Users(c.Item)));
                break;
        }
        var member = marked is int mk && mk < members.Count ? members[mk].Name : null;
        return (key, key is "_setuse" or "_setident" ? "_trade" : key, rows, member, message);
    }

    /// <summary>
    /// The text an item window draws (pack pixels in its window): headers, then per row the letter (colour
    /// <see cref="ItemWindows.LetterColour"/>), the name, the points, the price and the users' digits at their x (y + 8), the
    /// MORE label, the member's name and the message line. Names that would run into the next column are cut short of it
    /// only in width terms by the caller's font: the column order is the original's.
    /// </summary>
    public static List<(int X, int Y, string Text, int Colour)> ItemWindowText(ItemWindows windows, ItemWindowLayout layout,
        IReadOnlyList<ItemWindowRow> rows, string? member, string? message, Func<TrainingHallSegment, string> text,
        Func<string, int>? width = null)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(text);
        var ink = windows.TextColour;
        var list = layout.Headers.Select(h => (h.X ?? 0, h.Y ?? 0, text(h), h.Colour ?? ink)).ToList();
        var r = layout.Rows;
        for (var i = 0; i < rows.Count && i < r.Count; i++)
        {
            var row = rows[i];
            if (row.Item == 0)
                continue;
            var y = r.Top + r.Step * i + 8;
            var rowInk = row.Lit ? ink ^ layout.LitXor : ink;
            if (row.Letter is char c && r.LetterX is int lx)
                list.Add((lx, y, c.ToString(), row.Lit ? windows.LetterColour ^ layout.LitXor : windows.LetterColour));
            // A name that would run into the points column (long English names) takes the row's two 16-dot lines.
            var room = r.PointsX - r.NameX - 4;
            var cut = width is null || width(row.Name) <= room ? -1
                : Enumerable.Range(1, Math.Max(0, row.Name.Length - 2)).Where(j => row.Name[j] == ' ')
                    .OrderBy(j => Math.Max(width(row.Name[..j]), width(row.Name[(j + 1)..]))).DefaultIfEmpty(-1).First();
            if (cut > 0)
            {
                list.Add((r.NameX, y - 8, row.Name[..cut], rowInk));
                list.Add((r.NameX, y + 8, row.Name[(cut + 1)..], rowInk));
            }
            else
                list.Add((r.NameX, y, row.Name, rowInk));
            if (row.Points is { } p)
                list.Add((r.PointsX, y, p, rowInk));
            if (row.Price is { } price && r.PriceX is int px)
                list.Add((px, y, price, rowInk));
            if (r.UsersX is int ux)
                foreach (var m in row.Users)
                    list.Add((ux + r.UsersStep * m, y, (m + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), rowInk));
        }
        if (layout.More is { } more)
            list.Add((more.X ?? 0, more.Y ?? 0, text(more), ink));
        if (member is not null && layout.Member is { } at)
            list.Add((at.X, at.Y, member, ink));
        if (message is not null && layout.Message is { } mat)
            list.Add((mat.X, mat.Y, message, ink));
        return list;
    }

    private bool DrawItemWindow(SpriteBatch batch, Texture2D pixel)
    {
        if (CurrentItemWindow() is not { } now || Assets?.PackPixelsPerLayoutPixel is not > 0)
            return false;
        var windows = Extras!.ItemWindows!;
        if (windows.Windows.GetValueOrDefault(now.Layout) is not { } layout || Extras.Titled![now.Key] is not { } titled)
            return false;
        return DrawTitledBeside(batch, pixel, titled.Window.Width, titled.Window.Height, PanelText(titled.Title, titled.TitleText),
            (origin, k) => DrawItemWindowAt(batch, pixel, windows, layout, titled, now.Rows, now.Member, now.Message, origin, k));
    }

    private void DrawItemWindowAt(SpriteBatch batch, Texture2D pixel, ItemWindows windows, ItemWindowLayout layout,
        TitledWindow titled, List<ItemWindowRow> rows, string? member, string? message, Vector2 origin, float k)
    {
        void Box(float x, float y, float w, float h, Color c) =>
            batch.Draw(pixel, origin + new Vector2(x * k, y * k), null, c, 0f, Vector2.Zero, new Vector2(w * k, h * k),
                SpriteEffects.None, 0f);
        Box(0, 0, titled.Window.Width, titled.Window.Height, Pal(windows.BackColour, Color.LightGray));
        foreach (var f in layout.Frames)
            DrawSunken(batch, pixel, origin, f, k);
        Box(layout.Line.X, layout.Line.Y, layout.Line.Width, layout.Line.Height, Pal(layout.LineColour, Color.Black));
        var r = layout.Rows;
        (int Top, int Bottom, int Xor)? lit = null;
        for (var i = 0; i < rows.Count && i < r.Count; i++)
        {
            var row = rows[i];
            var y = r.Top + r.Step * i;
            if (row.Lit) // _wxbox(win, 15, 16, y, 280, 32): the row's grey turns colour 14 ^ 15
                Box(16, y, titled.Window.Width - 32, r.Step, Pal(windows.BackColour ^ layout.LitXor, Color.DarkGray));
            var rect = new Rectangle((int)(origin.X + 16 * k), (int)(origin.Y + y * k), (int)((titled.Window.Width - 32) * k),
                (int)Math.Ceiling(r.Step * k));
            if (row.Item != 0 && ItemIconName(row.Item) is { } name && Assets!.Get(name) is { } icon)
                batch.Draw(row.Lit ? LitIcon(icon, layout.LitXor) : icon, origin + new Vector2(r.IconX * k, y * k), null,
                    Color.White, 0f, Vector2.Zero, k,
                    SpriteEffects.None, 0f);
            if (row.Letter is not null) // _setbtn over the row: a click presses the remaster's key for that choice
            {
                if (BoxXorAt(rect.X, rect.Y, rect.Width, rect.Height) is not 0 and var over)
                {
                    lit = (y, y + r.Step, over); // a plain button (type 64): every pixel of the row ^ 5 under the pointer
                    Box(16, y, titled.Window.Width - 32, r.Step, Pal(windows.BackColour ^ over, Color.DarkGray));
                    if (row.Item != 0 && ItemIconName(row.Item) is { } litName && Assets!.Get(litName) is { } litIcon)
                        batch.Draw(LitIcon(litIcon, over), origin + new Vector2(r.IconX * k, y * k), null, Color.White, 0f,
                            Vector2.Zero, k, SpriteEffects.None, 0f);
                }
                var (press, line) = ListPress(i);
                UiOverlays.Hits?.Add(new HitRegion(rect, new P4PanelIconTag("_itemrow", i, line)) { Click = [press] });
            }
        }
        foreach (var (x, y, t, colour) in ItemWindowText(windows, layout, rows, member, message, s => PanelText(s.Label, s.Text),
                     t => PackWidth(t, k)))
            PackText(batch, pixel, origin + new Vector2(x * k, y * k), t,
                Pal(lit is { } l && y >= l.Top && y < l.Bottom ? colour ^ l.Xor : colour, Color.Black), k);
        if (layout.Equipment is { } eq && !MenuOpen)
            DrawEquipmentTable(batch, pixel, windows, eq, origin, k);
        if (MenuOpen && M!.Appraised is not null)
            DrawAppraisal(batch, pixel, origin, k, titled.Window.Width);
    }

    /// <summary>
    /// Identify's answer (<c>_ident_mi</c> <c>0x2DBEC</c>): window 33 = <c>_wopen(33, 160, 128, 312, 32, …)</c>, black, two
    /// 16-dot rows of white text over the item window (96 rows below its top); one line stands in the lower row (XEiJ
    /// s231). A longer translation gets more rows downward.
    /// </summary>
    private void DrawAppraisal(SpriteBatch batch, Texture2D pixel, Vector2 origin, float k, int width)
    {
        const int top = 96, row = 16;
        var lines = M!.Box.Where(l => l.Length > 0).SelectMany(l => WrapPack(l, width, t => PackWidth(t, k))).ToList();
        var rows = Math.Max(2, lines.Count);
        batch.Draw(pixel, origin + new Vector2(0, top * k), null, Pal(0, Color.Black), 0f, Vector2.Zero,
            new Vector2(width * k, rows * row * k), SpriteEffects.None, 0f);
        for (var i = 0; i < lines.Count; i++)
            PackText(batch, pixel, origin + new Vector2(0, (top + (rows - lines.Count + i) * row) * k), lines[i], Pal(15, Color.White), k);
    }

    /// <summary>Words of <paramref name="text"/> in lines no wider than <paramref name="width"/>.</summary>
    private static IEnumerable<string> WrapPack(string text, int width, Func<string, int> measure)
    {
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && measure(next) > width)
            {
                yield return line;
                next = word;
            }
            line = next;
        }
        if (line.Length > 0)
            yield return line;
    }

    // --- Share out's equipment table (_init_eq / _disp_eq) -----------------------------------------------------------------

    /// <summary>One member's row of the equipment table: name, class name, and each slot's value (the pack's slot names).</summary>
    public sealed record EquipmentRow(string Name, string Class, IReadOnlyDictionary<string, int> Values);

    /// <summary>The pack's slot name of an item kind (the table's columns), or null for an item with no slot.</summary>
    public static string? SlotName(P4ItemKind kind) => kind switch
    {
        P4ItemKind.Weapon => "weapon",
        P4ItemKind.Armour => "armour",
        P4ItemKind.Shield => "shield",
        P4ItemKind.Bow => "bow",
        P4ItemKind.Thrown => "thrown",
        _ => null,
    };

    /// <summary>
    /// <c>_init_eq</c>'s class name: its characters while the width printed so far is below <paramref name="limit"/>
    /// (<c>_flen</c>, 0xA048): the original's own cut (its class names are English: "Thie", "Figh", "Shad" …).
    /// </summary>
    public static string ClassCut(string name, int limit, Func<string, int> width)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(width);
        var n = 0;
        var used = 0;
        while (n < name.Length && used < limit)
        {
            used += width(name[n].ToString());
            n++;
        }
        return name[..n];
    }

    /// <summary>
    /// The value columns' x (pack pixels): the original's (184 + 24 · i) while every header fits its 24-pixel step; when a
    /// translated header is wider (English "Wpn", "Arm" … run into each other at 24), the step grows to the widest header +
    /// 2 and the columns move left just enough to end inside the window (<paramref name="right"/>); the class column makes
    /// room (<see cref="EquipmentClassX"/>).
    /// </summary>
    public static List<(string Slot, int X)> EquipmentColumns(EquipmentTable eq, int widestHeader, int right)
    {
        ArgumentNullException.ThrowIfNull(eq);
        var xs = eq.Values;
        if (xs.Count < 2)
            return [.. xs];
        var step = xs[1].X - xs[0].X;
        if (widestHeader + 2 <= step)
            return [.. xs];
        step = widestHeader + 2;
        var start = Math.Min(xs[0].X, right - step * xs.Count);
        return [.. xs.Select((v, i) => (v.Slot, start + step * i))];
    }

    /// <summary>
    /// The class column's x: the original's, or left of it by just what the first value column at
    /// <paramref name="firstValueX"/> needs to stay 4 pixels clear of the class names and their header
    /// (<paramref name="width"/>, the widest of them).
    /// </summary>
    public static int EquipmentClassX(EquipmentTable eq, int firstValueX, int width)
    {
        ArgumentNullException.ThrowIfNull(eq);
        return Math.Min(eq.ClassX, firstValueX - 4 - Math.Max(eq.ClassWidth, width));
    }

    /// <summary>
    /// s165: the equipment table's text (pack pixels in Share out's window, FORMAT.md 6.9 "Item lists"): the headers (the
    /// one over <paramref name="litSlot"/>'s column in ink ^ xor: its box is lit), then member m's row: m + 1 in colour 2,
    /// the name, the class cut by <see cref="ClassCut"/>, each slot's value padded to two digits.
    /// </summary>
    public static List<(int X, int Y, string Text, int Colour)> EquipmentText(EquipmentTable eq, int ink,
        IReadOnlyList<EquipmentRow> rows, string? litSlot, Func<TrainingHallSegment, string> text, Func<string, int> width,
        int right = 304)
    {
        ArgumentNullException.ThrowIfNull(eq);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(width);
        var columns = EquipmentColumns(eq, ValueHeaderWidth(eq, text, width), right);
        // A value header's x is its column's (the pack's header x = the column's original x).
        var classHeader = eq.Headers.FirstOrDefault(h => h.X == eq.ClassX);
        // The names' own widths count too: ClassCut stops at the letter that passes the limit.
        var classWidth = rows.Select(r => width(ClassCut(r.Class, eq.ClassWidth, width)))
            .Append(classHeader is null ? 0 : width(text(classHeader))).Max();
        var classX = EquipmentClassX(eq, columns.Count > 0 ? columns[0].X : int.MaxValue, classWidth);
        int HeaderX(TrainingHallSegment h) =>
            h.X == eq.ClassX ? classX
            : eq.Values.Select((v, i) => (v, i)).Where(p => p.v.X == h.X).Select(p => (int?)columns[p.i].X).FirstOrDefault()
            ?? h.X ?? 0;
        int? litX = litSlot is null ? null : columns.Where(v => v.Slot == litSlot).Select(v => (int?)v.X).FirstOrDefault();
        var list = eq.Headers.Select(h => (HeaderX(h), h.Y ?? eq.HeaderY, text(h),
            litX is not null && HeaderX(h) == litX ? ink ^ eq.KindBoxXor : h.Colour ?? ink)).ToList();
        for (var m = 0; m < rows.Count; m++)
        {
            var y = eq.RowY + eq.RowStep * m;
            var r = rows[m];
            list.Add((eq.NumberX, y, (m + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), eq.NumberColour));
            list.Add((eq.NameX, y, r.Name, ink));
            list.Add((classX, y, ClassCut(r.Class, eq.ClassWidth, width), ink));
            foreach (var (slot, x) in columns)
                list.Add((x, y, PaddedAmount(r.Values.GetValueOrDefault(slot), eq.ValueDigits), ink));
        }
        return list;
    }

    /// <summary>The widest of the value columns' headers (pack pixels) as shown.</summary>
    public static int ValueHeaderWidth(EquipmentTable eq, Func<TrainingHallSegment, string> text, Func<string, int> width)
    {
        ArgumentNullException.ThrowIfNull(eq);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(width);
        var xs = eq.Values.Select(v => v.X).ToHashSet();
        return eq.Headers.Where(h => h.X is int x && xs.Contains(x)).Select(h => width(text(h))).DefaultIfEmpty(0).Max();
    }

    /// <summary>The party's equipment rows: the values the last <c>_equip</c> left in the record (<see cref="P4Member.Worn"/>).</summary>
    private List<EquipmentRow> EquipmentRows()
    {
        var s = Game.Services!;
        var rows = new List<EquipmentRow>();
        foreach (var m in Game.Party.Members)
        {
            rows.Add(new(m.Name, P4Names.At(s.Names.Classes, m.Class), new Dictionary<string, int>
            {
                ["weapon"] = m.Worn.WeaponValue, ["armour"] = m.Worn.ArmourValue, ["shield"] = m.Worn.ShieldValue,
                ["bow"] = m.Worn.BowValue, ["thrown"] = m.Worn.ThrownValue,
            }));
        }
        return rows;
    }

    /// <summary>
    /// s165: the equipment table under Share out's divider: the header (the placed item's slot boxed: <c>_wxbox</c> XOR 15
    /// over a 16 × 15 cell, as wide as the English header when that is wider), the colour-0 line, the rows; each row is a
    /// member button (<c>_setbtn(-1, win, 16, 240 + 16 m, 280, 16, '1' + m)</c>): a click gives the item to him.
    /// </summary>
    private void DrawEquipmentTable(SpriteBatch batch, Texture2D pixel, ItemWindows windows, EquipmentTable eq, Vector2 origin,
        float k)
    {
        void Box(float x, float y, float w, float h, Color c) =>
            batch.Draw(pixel, origin + new Vector2(x * k, y * k), null, c, 0f, Vector2.Zero, new Vector2(w * k, h * k),
                SpriteEffects.None, 0f);
        var ink = windows.TextColour;
        var litSlot = Game.Services!.Items[W.HeldItem] is { } held ? SlotName(held.Slot) : null;
        var columns = EquipmentColumns(eq, ValueHeaderWidth(eq, s => PanelText(s.Label, s.Text), t => PackWidth(t, k)), 304);
        var litIndex = litSlot is null ? -1 : columns.FindIndex(v => v.Slot == litSlot);
        if (litIndex >= 0 && eq.Headers.FirstOrDefault(h => h.X == eq.Values[litIndex].X) is { } head)
            Box(columns[litIndex].X, eq.KindBoxY, Math.Max(eq.KindBoxWidth, PackWidth(PanelText(head.Label, head.Text), k)),
                eq.KindBoxHeight, Pal(windows.BackColour ^ eq.KindBoxXor, Color.DarkGray));
        Box(eq.Line.X, eq.Line.Y, eq.Line.Width, eq.Line.Height, Pal(eq.LineColour, Color.Black));
        var rows = EquipmentRows();
        // A member's row is a plain button (type 64): under the pointer every pixel's colour ^ 5 (XEiJ s231: a brown row).
        (int Y, int Xor)? lit = null;
        if (W.Prompt == P4TownPrompt.Pick)
            for (var m = 0; m < rows.Count && m < W.Choices.Count; m++)
            {
                var y = eq.RowY + eq.RowStep * m;
                if (!W.Choices[m].Enabled || BoxXorAt(origin.X + eq.Button.X * k, origin.Y + y * k, eq.Button.Width * k,
                        eq.Button.Height * k) is not (not 0 and var xor))
                    continue;
                lit = (y, xor);
                Box(eq.Button.X, y, eq.Button.Width, eq.Button.Height, Pal(windows.BackColour ^ xor, Color.DarkGray));
            }
        foreach (var (x, y, t, colour) in EquipmentText(eq, ink, rows, litSlot, s => PanelText(s.Label, s.Text),
                     t => PackWidth(t, k)))
            PackText(batch, pixel, origin + new Vector2(x * k, y * k), t,
                Pal(lit is { } l && l.Y == y ? colour ^ l.Xor : colour, Color.Black), k);
        if (W.Prompt != P4TownPrompt.Pick)
            return;
        for (var m = 0; m < rows.Count && m < W.Choices.Count; m++)
        {
            if (!W.Choices[m].Enabled)
                continue; // _distribute turns a full member's buttons off (0xA46A)
            var (press, line) = ListPress(m);
            var y = eq.RowY + eq.RowStep * m;
            UiOverlays.Hits?.Add(new HitRegion(new Rectangle((int)(origin.X + eq.Button.X * k), (int)(origin.Y + y * k),
                (int)Math.Ceiling(eq.Button.Width * k), (int)Math.Ceiling(eq.Button.Height * k)),
                new P4PanelIconTag("_disp_eq", m, line)) { Click = [press] });
        }
    }
}
