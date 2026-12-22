using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client.Tests;

/// <summary>s56: Printout lines, OV1 <c>0x46dd</c>.</summary>
public class PartyPrintoutTests
{
    [OriginalDataFact]
    public void Lines_FollowTheDosFormat()
    {
        var data = GameDataRepository.LoadPhantasie1();
        var party = new Party();
        var hero = new Character
        {
            Name = "Aldo", Level = 3, Race = Race.Elf, Class = CharacterClass.Priest, Status = CharacterStatus.Ok,
            SpellsKnown = new int[CharacterCreation.SpellCount],
        };
        hero.SpellsKnown[0] = 1;
        hero.InventoryItemIds.AddRange([49, 105]); // MACE (not listed), HEALING 5
        party.Members.Add(hero);

        var lines = PartyPrintout.Lines(party, data);

        Assert.Equal("", lines[0]);
        Assert.Equal("", lines[1]);
        Assert.Equal("      Aldo LEVEL: 3        ELF     PRIEST  OKAY", lines[2]);
        Assert.Equal("SPELLS:", lines[3]);
        Assert.Equal(data.Spells.First(sp => sp.Id == 0).Name, lines[4]);
        Assert.Equal(["POTIONS:", "HEALING 5"], lines.Skip(5));
    }

    /// <summary>s231: II's layout (ST <c>0x3a50</c>, towns.md section 11).</summary>
    [OriginalDataFact]
    public void Lines_PhantasieII_FollowTheStLayout()
    {
        var data = GameDataRepository.Load(GameDataRepository.DefaultPathFor(GameId.P2));
        var s = GameSessionFactory.Create(data, new SeededDosRandomSource(7));
        s.StartNewGame();
        s.OpenGuild();
        var c = s.CreateAndEnroll("GLADE", Race.Elf, CharacterClass.Ranger);
        Assert.True(s.TryAddToParty(c, out _));
        Assert.True(s.TryAddElemental(0, out _)); // loaded, never printed
        (c.Level, c.AgeClock, c.HpCur, c.HpMax, c.MagicCur, c.MagicMax) = (12, 20 * 26 + 25, 40, 55, 7, 9);
        (c.Stats, c.GoldInBank, c.Experience, c.TossRock) = (new CharacterStats(18, 9, 10, 11, 12, 13), 1234, 65536, 60);
        c.P2.QuestScore = 100;
        Array.Clear(c.SpellsKnown);
        foreach (var i in Enumerable.Range(0, 5))
            c.SpellsKnown[i] = 1;
        c.InventoryItemIds.Clear();
        c.InventoryItemIds.AddRange([101, 150]);
        c.WornWeapon = 41;

        var (table, source) = (UiText.Table, GameText.Source);
        IReadOnlyList<string> lines;
        try
        {
            UiText.Table = UiText.For(GameId.P2); // the table the Client loads for II
            lines = PartyPrintout.Lines(s.Party, data);
        }
        finally
        {
            UiText.Table = table;
            GameText.Source = source;
        }
        string Name(int id) => data.Items.First(it => it.Id == id).Name;
        Assert.Equal(["GLADE LEVEL:12 ELF RANGER OKAY  ORIGIN: Ferronrah"], lines.Where(l => l.Contains("LEVEL:")));
        Assert.Equal(" ", lines[0]);
        Assert.Equal("  STRENGTH      18    AGE            20", lines[4]);
        Assert.Equal("  INTELLIGENCE   9    H.P.       40/ 55", lines[5]);
        Assert.Contains("  CONSTITUTION  11    GOLD         1234", lines);
        Assert.Contains("  CHARISMA      12    EXP.        65536", lines);
        Assert.Contains("  LUCK          13    SCORE         100", lines);
        Assert.Contains("  TOSS     60", lines);
        var at = lines.ToList().IndexOf("SPELLS:");
        Assert.Equal(4 * 17, lines[at + 1].Length);
        Assert.Equal(17 + 1, lines[at + 2].Length); // the fifth, then the space line on the same row
        Assert.Equal(["ITEMS:", "  " + Name(101), "  " + Name(150), " ", "EQUIPMENT:"], lines.Skip(at + 3).Take(5));
        Assert.Equal($"  WEAPON : {Name(41),-13}PTS: ", lines[at + 8][..29]);
        Assert.Equal(at + 11, lines.Count);
    }
}
