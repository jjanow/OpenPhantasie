using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client.Tests;

/// <summary>
/// II ST's clicks in the dialogs of several steps (<see cref="IListClicks"/>, atari-st/phantasie2 FORMAT.md 7.4): a list window
/// clicks on any answer, the member picker <c>0x5da</c> only on its cancel. And who the cast lists (<c>0x1697c</c>, <c>0xe434</c>).
/// </summary>
public class P2ListClickTests
{
    private static readonly GameDataRepository Data = GameDataRepository.Load(GameDataRepository.DefaultPathFor(GameId.P2));

    /// <summary>A fighter and a priest in the Guild, a thief left on the roster.</summary>
    private static GameSession Guild()
    {
        var s = GameSessionFactory.Create(Data, new SeededDosRandomSource(4));
        s.OpenGuild();
        var a = s.CreateAndEnroll("Ao", Race.Human, CharacterClass.Fighter);
        var b = s.CreateAndEnroll("Bo", Race.Elf, CharacterClass.Priest);
        s.CreateAndEnroll("Co", Race.Dwarf, CharacterClass.Thief);
        Assert.True(s.TryAddToParty(a, out _));
        Assert.True(s.TryAddToParty(b, out _));
        b.SpellsKnown[SpellId.HealingI] = 1;
        b.MagicCur = b.MagicMax = 20;
        return s;
    }

    private static GameSession Field()
    {
        var s = Guild();
        s.DepartGuildToWilderness();
        return s;
    }

    private static GameSession Town()
    {
        var s = Field();
        s.EnterTown(1);
        return s;
    }

    /// <summary>The clicks of one key.</summary>
    private static int Press<T>(T d, GameSession s, Keys key) where T : IModalDialog, IListClicks
    {
        var before = d.ListClicks;
        d.HandleKeys([key], s);
        return d.ListClicks - before;
    }

    [OriginalDataFact]
    public void Cast_TheSpellListClicks_AMemberPickDoesNot_ItsCancelDoes()
    {
        var s = Town();
        var d = new CastDialog();
        d.Open(s);
        Assert.Equal(0, Press(d, s, Keys.D2)); // the caster
        Assert.Equal(1, Press(d, s, Keys.D1)); // HEALING I
        Assert.Equal(0, Press(d, s, Keys.D1)); // the heal target
        Assert.False(d.IsOpen);

        d.Open(s);
        Assert.Equal(1, Press(d, s, Keys.Escape)); // the caster picker's cancel
        d.Open(s);
        Press(d, s, Keys.D2);
        Assert.Equal(1, Press(d, s, Keys.Escape)); // the spell list's exit
        d.Open(s);
        Press(d, s, Keys.D2);
        Press(d, s, Keys.D1);
        Assert.Equal(1, Press(d, s, Keys.Escape)); // the target picker's cancel
    }

    [OriginalDataFact]
    public void UseItem_TheItemListAndAScrollsPageClick_MemberPicksDoNot()
    {
        var s = Town();
        var priest = s.Party.Members[1];
        priest.InventoryItemIds.Clear();
        priest.InventoryItemIds.AddRange([123, 103, 103]); // SCROLL 3, two HEALING 3
        var d = new UseItemDialog(Data);
        d.Open(s);
        Assert.Equal(0, Press(d, s, Keys.D2)); // the user
        Assert.Equal(1, Press(d, s, Keys.D1)); // the scroll
        Assert.Equal(1, Press(d, s, Keys.Enter)); // its page closes
        Assert.Equal(1, Press(d, s, Keys.D2)); // the potion
        Assert.Equal(0, Press(d, s, Keys.D2)); // on whom
        Assert.False(d.IsOpen);

        d.Open(s);
        Assert.Equal(1, Press(d, s, Keys.Escape));
        d.Open(s);
        Press(d, s, Keys.D2);
        Assert.Equal(1, Press(d, s, Keys.Escape));
        d.Open(s);
        Press(d, s, Keys.D2);
        Press(d, s, Keys.D2);
        Assert.Equal(1, Press(d, s, Keys.Escape)); // the target picker's cancel
    }

    [OriginalDataFact]
    public void UseItem_TheScrollQuestionsButtonsDoNotClick()
    {
        var s = Town();
        var priest = s.Party.Members[1];
        priest.InventoryItemIds.Clear();
        priest.InventoryItemIds.Add(123);
        var d = new UseItemDialog(Data) { AlertAsks = true, Printer = _ => "" };
        d.Open(s);
        Press(d, s, Keys.D2);
        Assert.Equal(1, Press(d, s, Keys.D1));
        d.AnswerAlert(true);
        Assert.Equal(0, Press(d, s, Keys.None));
        d.AnswerAlert(true); // O.K.: printed, no page shown
        Assert.Equal(0, Press(d, s, Keys.None));
    }

    [OriginalDataFact]
    public void Add_EveryAnswerOfTheListClicks()
    {
        var s = Guild();
        var d = new GuildAddDialog(new PromptMenu(), Data);
        d.Open(s);
        Assert.Equal(0, Press(d, s, Keys.Down));
        Assert.Equal(0, Press(d, s, Keys.Up));
        Assert.Equal(1, Press(d, s, Keys.Enter)); // the pick, whether the list stays or not
        Assert.Equal(3, s.Party.Members.Count);
        Assert.True(s.TryDropFromParty(s.Party.Members[2], out _));
        d.Open(s);
        Assert.Equal(1, Press(d, s, Keys.Escape));
    }

    [OriginalDataFact]
    public void Drop_AndTheTraineePicker_ClickOnTheirCancelOnly()
    {
        var s = Town();
        s.OpenGuild();
        var who = new GuildPartyPickDialog();
        who.OpenTraining(s);
        Assert.Equal(0, Press(who, s, Keys.D1));
        who.OpenTraining(s);
        Assert.Equal(1, Press(who, s, Keys.Escape));

        var drop = new GuildDropDialog();
        drop.Open(s);
        Assert.Equal(0, Press(drop, s, Keys.D1));
        Assert.Equal(1, Press(drop, s, Keys.Escape));
        drop.Open(s);
        Assert.Equal(0, Press(drop, s, Keys.D1)); // the last member: the dialog closes on a pick
        Assert.False(drop.IsOpen);
    }

    [OriginalDataFact]
    public void New_TheListsAndPurgeKeepClick_TheNameDoesNot()
    {
        var s = Guild();
        var d = new GuildNewDialog();
        d.Open(s);
        if (d.Lines(s, Data)[0] != UiText.S("member.select_race"))
            Assert.Equal(0, Press(d, s, Keys.D1)); // the remaster's own first question
        Assert.Equal(1, Press(d, s, Keys.D1)); // the race
        Assert.Equal(1, Press(d, s, Keys.Escape)); // the classes' exit
        Assert.Equal(1, Press(d, s, Keys.D1));
        Assert.Equal(1, Press(d, s, Keys.D1)); // the class
        Assert.Equal(1, Press(d, s, Keys.N)); // PURGE
        Press(d, s, Keys.D1);
        Press(d, s, Keys.D1);
        Assert.Equal(1, Press(d, s, Keys.Y)); // KEEP
        Assert.Equal(0, Press(d, s, Keys.Z));
        Assert.Equal(0, Press(d, s, Keys.Enter)); // the name
        Assert.Contains(s.Roster.Occupied, c => c.Name.Equals("Z", StringComparison.OrdinalIgnoreCase));
    }

    [OriginalDataFact]
    public void RenameAndPurge_EveryAnswerOfTheListClicks_TheNewNameDoesNot()
    {
        var s = Guild();
        var d = new GuildPickDialog();
        d.OpenRename(s);
        d.HandleKeys([Keys.Down, Keys.Down], s); // the thief, not in the party
        Assert.Equal(1, Press(d, s, Keys.Enter));
        Assert.Equal(0, Press(d, s, Keys.Z));
        Assert.Equal(0, Press(d, s, Keys.Enter));
        Assert.Equal(1, Press(d, s, Keys.Escape));
        d.OpenPurge(s);
        d.HandleKeys([Keys.Down, Keys.Down], s);
        Assert.Equal(1, Press(d, s, Keys.Enter));
        Assert.Equal(1, Press(d, s, Keys.Escape));
    }

    [OriginalDataFact]
    public void Inspect_TheList_TheSheetsButtonsAndItsPagesClick()
    {
        var s = Guild();
        var d = new InspectDialog(new PromptMenu(), Data);
        d.Open(s);
        Assert.Equal(1, Press(d, s, Keys.D1));
        Assert.Equal(0, Press(d, s, Keys.Right)); // the cursor
        Assert.Equal(1, Press(d, s, Keys.Enter)); // a page
        Assert.NotNull(d.PageShown);
        Assert.Equal(1, Press(d, s, Keys.Enter)); // its close
        Assert.Equal(1, Press(d, s, Keys.Escape)); // the sheet's EXIT
        Assert.Equal(1, Press(d, s, Keys.Escape)); // the list's
        Assert.False(d.IsOpen);
    }

    [OriginalDataFact]
    public void Cast_InTheField_ListsOnlyMembersWhoAreOk()
    {
        var s = Field();
        var dead = s.Party.Members[0];
        dead.Status = CharacterStatus.Dead;
        var d = new CastDialog();
        d.Open(s);
        Assert.Equal(2, d.Lines(s, Data).Count);
        Assert.Contains("1 Bo", d.Lines(s, Data)[1]);
        Assert.Equal("Bo", d.PadPickName(s, Data, 1));
        d.HandleKeys([Keys.D1], s); // the priest is row 1 now
        Assert.Contains("Bo", d.Lines(s, Data)[0]);
        d.HandleKeys([Keys.D1], s); // HEALING I: "on whom" lists everyone (kind 4)
        Assert.Equal(3, d.Lines(s, Data).Count);
    }

    [OriginalDataFact]
    public void Cast_InATown_ListsTheDead_AndADeadPickEndsTheCast()
    {
        var s = Town();
        var dead = s.Party.Members[1];
        dead.Status = CharacterStatus.Dead;
        var d = new CastDialog();
        d.Open(s);
        Assert.Equal(3, d.Lines(s, Data).Count);
        Assert.Equal("", d.HandleKeys([Keys.D2], s));
        Assert.False(d.IsOpen);
        Assert.Equal(20, dead.MagicCur);
    }

    /// <summary>The order help counts the orders the fight offers, in the keyboard's words and with its own pad twin.</summary>
    [OriginalDataFact]
    public void OrdersHelp_NamesAsManyOrdersAsAreOffered()
    {
        var one = ClientSessions.Fight();
        Assert.StartsWith("1-6 orders", CombatPresenter.OrdersHelp(one, first: true));
        var two = Field();
        two.BeginWildernessCombat(Data.Monsters.First(m => m.HpBase <= 8).Id, SurpriseFlags.Normal);
        var count = CombatPresenter.MenuChoices(two).Count;
        Assert.True(count > 6);
        Assert.StartsWith($"1-{count} orders", CombatPresenter.OrdersHelp(two, first: false));
        Assert.Contains("Bksp redo", CombatPresenter.OrdersHelp(two, first: false));
    }

    [Theory]
    [InlineData(6, 1, 7, 6, false)] // the question on top, one row for the current member
    [InlineData(5, 2, 7, 5, false)]
    [InlineData(6, 2, 7, 2, true)] // no room for both: the current member on top, the question scrolls with the list
    [InlineData(8, 1, 7, 1, true)]
    [InlineData(8, 0, 7, 0, true)] // a spell list has no current row
    public void OrdersPane_AlwaysLeavesTheCurrentMemberInView(int question, int current, int room, int pinned, bool pinsCurrent)
    {
        Assert.Equal((pinned, pinsCurrent), CombatPresenter.OrdersPane(question, current, room));
        Assert.True(pinsCurrent ? pinned == current : room - pinned >= current);
        Assert.True(room - pinned >= 1); // the list can scroll
    }

    /// <summary>I and III keep listing every member: the rule is II's (rules.json).</summary>
    [OriginalDataFact]
    public void Cast_OtherGames_ListEveryMember()
    {
        Assert.False(GameTables.Load(GameId.P1).Rules.FallenCannotCast);
        Assert.False(GameTables.Load(GameId.P3).Rules.FallenCannotCast);
        var s = ClientSessions.Overworld();
        s.Party.Members[0].Status = CharacterStatus.Dead;
        Assert.Equal(2, SpellCaster.OutOfCombatCasters(s.Party, CastLocation.Field).Count);
    }
}
