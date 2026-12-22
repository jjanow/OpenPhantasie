using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>
/// Printout — town Option entry 6 and Inn menu <c>0x0d</c> entry 2, both OV1 <c>0x46dd</c> [C] (s56 static). DOS checks the
/// printer (<c>0xe41f</c>; nothing happens when it is not ready) and prints, for every party member: two blank lines,
/// <c>"%10s LEVEL:%2d%11s%11s%6s"</c> (name, level <c>@88</c>, race <c>@256</c>, class <c>@220</c>, status <c>@24</c>),
/// <c>"SPELLS:"</c> and one line per known spell (<c>@96 + 2i == 1</c>), then <c>"POTIONS:"</c> and one line per carried
/// item with id 101..120 (<c>@222..@238</c>). The manual says nothing about it; the remaster has no printer, so the
/// lines go to a text file instead (manual-silent detail, handled automatically). II prints its own layout (<see cref="StLines"/>).
/// </summary>
public static class PartyPrintout
{
    public static IReadOnlyList<string> Lines(Party party, GameDataRepository data)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(data);
        if (party.Rules.Game == GameId.P2)
            return StLines(party, data);
        var lines = new List<string>();
        foreach (var m in party.Members)
        {
            lines.Add("");
            lines.Add("");
            lines.Add(string.Format(UiText.S("printout.x_level_x_x_x_x"),
                m.Name, m.Level,
                InspectDialog.Named(InspectDialog.RaceNames, (int)m.Race),
                InspectDialog.Named(InspectDialog.ClassNames, (int)m.Class),
                InspectDialog.Named(InspectDialog.StatusNames, (int)m.Status)));
            lines.Add(UiText.S("printout.spells"));
            for (var i = 0; i < m.SpellsKnown.Length; i++)
                if (m.SpellsKnown[i] == 1)
                    lines.Add(data.Spells.FirstOrDefault(s => s.Id == i)?.Name ?? $"#{i}");
            lines.Add(UiText.S("printout.potions"));
            foreach (var id in m.InventoryItemIds.Where(id => id is > 100 and < 121))
                lines.Add(data.FindItem(id)?.Name ?? $"#{id}");
        }
        return lines;
    }

    /// <summary>
    /// Phantasie II's town Printout (ST <c>0x3a50</c>, towns.md section 11): the character's whole record, two lines of one space
    /// before each, the known spells four to a line (<c>%17s</c>). The elemental is never printed.
    /// </summary>
    private static List<string> StLines(Party party, GameDataRepository data)
    {
        const string blank = " ";
        string Item(int id) => data.FindItem(id)?.Name ?? (id == 0 ? "" : $"#{id}");
        string Worn(int id)
        {
            var name = Item(id);
            return name.Length > 12 ? name[..12] : name;
        }
        var lines = new List<string>();
        foreach (var m in party.Adventurers)
        {
            var (s, k) = (m.Stats, m.Skills);
            lines.AddRange([blank, blank]);
            lines.Add(UiText.F("p2.printout.header", m.Name, m.Level,
                InspectDialog.Named(InspectDialog.RaceNames, (int)m.Race),
                InspectDialog.Named(InspectDialog.ClassNames, (int)m.Class),
                InspectDialog.Named(InspectDialog.StatusNames, (int)m.Status),
                Phantasie2Campaign.OriginName(m.Phantasie2?.Origin ?? default)));
            lines.Add(blank);
            lines.Add(UiText.F("p2.printout.strength", s.Str, m.AgeClock / 26));
            lines.Add(UiText.F("p2.printout.intelligence", s.Int, m.HpCur, m.HpMax));
            lines.Add(UiText.F("p2.printout.dexterity", s.Dex, m.MagicCur, m.MagicMax));
            lines.Add(UiText.F("p2.printout.constitution", s.Con, m.GoldInBank));
            lines.Add(UiText.F("p2.printout.charisma", s.Cha, m.Experience));
            lines.Add(UiText.F("p2.printout.luck", s.Luck, m.Phantasie2?.QuestScore ?? 0));
            lines.Add(blank);
            lines.Add(UiText.S("p2.printout.skills"));
            lines.Add(UiText.F("p2.printout.attack", k.Attack, k.SpotTrap));
            lines.Add(UiText.F("p2.printout.parry", k.Parry, k.DisarmTrap));
            lines.Add(UiText.F("p2.printout.swim", k.Swim, k.FindItem));
            lines.Add(UiText.F("p2.printout.listen", k.Listen, k.PickLock));
            lines.Add(UiText.F("p2.printout.toss", m.TossRock));
            if (m.FireBow > 0) // T5 p3.bows
                lines.Add(UiText.F("p2.printout.fire_bow", m.FireBow));
            lines.Add(blank);
            lines.Add(UiText.S("printout.spells"));
            var row = "";
            var spells = 0;
            for (var i = 0; i < m.SpellsKnown.Length; i++)
            {
                if (m.SpellsKnown[i] != 1)
                    continue;
                row += $"{data.Spells.FirstOrDefault(sp => sp.Id == i)?.Name ?? $"#{i}",17}";
                if (++spells % 4 != 0)
                    continue;
                lines.Add(row);
                row = "";
            }
            lines.Add(row + blank); // the space line ends an unfinished row (0x3e12)
            lines.Add(UiText.S("p2.printout.items"));
            lines.AddRange(m.InventoryItemIds.Where(id => id > 0).Select(id => "  " + Item(id)));
            lines.Add(blank);
            lines.Add(UiText.S("p2.printout.equipment"));
            lines.Add(UiText.F("p2.printout.weapon", Worn(m.WornWeapon), InspectDialog.Points(m.WornWeapon, data)));
            lines.Add(UiText.F("p2.printout.armor", Worn(m.WornArmor), InspectDialog.Points(m.WornArmor, data)));
            lines.Add(UiText.F("p2.printout.shield", Worn(m.WornShield), InspectDialog.Points(m.WornShield, data)));
            if (m.WornBow > 0)
                lines.Add(UiText.F("p2.printout.bow", Worn(m.WornBow), InspectDialog.Points(m.WornBow, data)));
        }
        return lines;
    }

    /// <summary>Writes the printout beside the save file; returns the path.</summary>
    public static string WriteFile(Party party, GameDataRepository data) => WriteLines(Lines(party, data));

    /// <summary>
    /// Writes <paramref name="lines"/> as a printout beside the save file (s163: also a scroll read in I Amiga's town,
    /// h29 <c>+0x24e</c>'s YES); returns the path.
    /// </summary>
    public static string WriteLines(IEnumerable<string> lines)
    {
        var dir = ClientSettings.DataDirectory;
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"printout-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        File.WriteAllLines(path, lines);
        return path;
    }
}
