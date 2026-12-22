using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client.Tests;

/// <summary>
/// s231: I Amiga's town windows (pack <c>map_requesters.windows</c>, <see cref="P1TownWindows"/>, <see cref="P1TownWindowDialog"/>;
/// Amiga FORMAT.md "Requesters and holds, s231": requesters 6, 5, 15 and 18 dumped from h84), LEAVING's pointer.
/// </summary>
public partial class P1TownWindowTests
{
    private static GraphicsPack Pack() => GraphicsPackCatalog.Load(GameDataRepository.DefaultPathFor(GameId.P1)).Find("amiga")!;

    private static MapRequestersLayout Layout() => Pack().MapRequesters!;

    private static Character Member(string name, CharacterStatus status = CharacterStatus.Ok) => new()
    {
        Name = name, Race = Race.Halfling, Class = CharacterClass.Fighter, Status = status,
    };

    [OriginalDataFact]
    public void Pack_HoldsTheFourWindowsAsDumped()
    {
        var w = Layout().Windows;
        Assert.Equal((new Box(43, 46, 233, 107), 0), (w[P1TownWindows.Shop].Box, w[P1TownWindows.Shop].FillPen));
        Assert.Equal((new Box(70, 62, 180, 76), 0), (w[P1TownWindows.Mystic].Box, w[P1TownWindows.Mystic].FillPen));
        Assert.Equal((new Box(42, 57, 236, 85), 14), (w[P1TownWindows.Inn].Box, w[P1TownWindows.Inn].FillPen));
        Assert.Equal((new Box(28, 35, 254, 130), 6), (w[P1TownWindows.HandOut].Box, w[P1TownWindows.HandOut].FillPen));
        // GRELRIGHT | GRELBOTTOM (-71, -79) in 254 x 130 and (-211, -17) / (-89, -17) in 236 x 85
        Assert.Equal(new Box(182, 50, 64, 9), w[P1TownWindows.HandOut].Buttons[0].Rect);
        Assert.Equal([new Box(24, 67, 64, 9), new Box(146, 67, 64, 9)], w[P1TownWindows.Inn].Buttons.Select(b => b.Rect));
        Assert.Equal(new Box(161, 89, 64, 9), w[P1TownWindows.Shop].Buttons[0].Rect);
        Assert.All(w.Values.SelectMany(l => l.Buttons), b => Assert.Equal((15, 2, 0), (b.FacePen, b.BorderPen, b.TextPen)));
        Assert.Equal(6, w[P1TownWindows.HandOut].Items.Count);
        Assert.Equal((6, 75, 2), w[P1TownWindows.HandOut].Items[0]); // the current item in pen 2
    }

    [OriginalDataFact]
    public void Shop_RowsSendTheirDigit_ExitSendsEscape_AndFitTheBox()
    {
        Character[] party = [Member("ARENTINO"), Member("SWAT", CharacterStatus.Dead)];
        var row = P1TownWindows.ShopRow(party[0]);
        Assert.StartsWith("  ARENTINO  HALFLING FIGHTER ", row, StringComparison.Ordinal);
        var scene = P1TownWindows.Scene(Layout(), P1TownWindows.Shop, [.. party.Select(P1TownWindows.ShopRow)], i => Keys.D1 + i, _ => Keys.Escape)!;
        Assert.Equal(new Box(49, 74, 224, 7), scene.Buttons[0].Rect); // gadget (6, 28) in (43, 46)
        Assert.Equal([Keys.D1, Keys.D2, Keys.Escape], scene.Buttons.Select(b => b.Click));
        Assert.All(scene.Ops.Where(o => o.Kind == RequesterOpKind.Text), o => Assert.True(o.Rect.X + 6 * o.Text.TrimEnd().Length <= 43 + 233 - 2));
    }

    [OriginalDataFact]
    public void EachShare_IsRequester7_WithTheTownEntrysSplit()
    {
        var w = Layout().Windows[P1TownWindows.EachShare];
        Assert.Equal((new Box(74, 63, 171, 74), 8), (w.Box, w.FillPen));
        Assert.Equal(new Box(99, 56, 64, 9), Assert.Single(w.Buttons).Rect); // GRELRIGHT | GRELBOTTOM (-71, -17)
        var scene = P1TownWindows.Scene(Layout(), P1TownWindows.EachShare, P1TownWindows.ShareRows(65535, 65535), null, _ => Keys.Enter)!;
        var texts = scene.Ops.Where(o => o.Kind == RequesterOpKind.Text).ToList();
        Assert.Equal(["EACH SHARE IS: ", "65535 GOLD", "AND 65535 XP", "O.K."], texts.Select(o => o.Text));
        Assert.All(texts, o => Assert.True(o.Rect.X + 6 * o.Text.TrimEnd().Length <= 74 + 171 - 2));
        Assert.Equal(Keys.Enter, Assert.Single(scene.Buttons).Click);
        var dialog = new P1TownWindowDialog();
        dialog.Open(P1TownWindowKind.Share, []);
        dialog.HandleKeys([Keys.Space], null!);
        Assert.True(dialog.AnswerWaiting);
        Assert.Equal(P1TownWindowDialog.Cancel, dialog.TakeAnswer());
        Assert.False(dialog.AnswerWaiting);
    }

    [OriginalDataFact]
    public void Inn_RowsAreTheAmigas()
    {
        Assert.Equal("ARENTINO  IS RESTING", P1TownWindows.InnRow(Member("ARENTINO"), raised: false));
        Assert.Equal("ARENTINO  IS RESTING MAGIC INCREASES", P1TownWindows.InnRow(Member("ARENTINO"), raised: true));
        Assert.Equal("SWAT      IS RESTING IN PEACE", P1TownWindows.InnRow(Member("SWAT", CharacterStatus.Dead), raised: false));
    }

    [OriginalDataFact]
    public void Mystic_ShowsWhatCoreSays_AndReadingItStoresNoScore()
    {
        var party = new Party();
        party.Members.Add(Member("A"));
        party.Members[0].Level = 80; // (80 + 1) / 3 = 27: tier 2, "THE GODS."
        var reading = TownMenus.ReadMystic(party);
        Assert.Equal(0, party.Members[0].Score);
        Assert.Equal(27, reading.Score);
        var rows = P1TownWindows.MysticRows(reading);
        Assert.Equal("  27.", rows[0]);
        Assert.NotEqual("", rows[2]);
        var said = TownMenus.ConsultMystic(party).Message;
        Assert.Contains(rows[1], said, StringComparison.Ordinal);
        Assert.EndsWith(rows[2], said, StringComparison.Ordinal);
        Assert.Equal(27, party.Members[0].Score);
        party.Members[0].Level = 5;
        Assert.Equal("", P1TownWindows.MysticRows(TownMenus.ReadMystic(party))[2]); // tier 0: the tier alone
    }

    [OriginalDataFact]
    public void HandOut_ItemRow_AndABlankRowForAFullMember()
    {
        var party = new Party();
        for (var i = 0; i < 6; i++)
            party.Members.Add(Member("M" + i));
        var row = P1TownWindows.ItemRow(41, "KNIFE", party, GearRules.PhantasieI);
        Assert.StartsWith("KNIFE    :", row, StringComparison.Ordinal); // "%-9s%13s": 13 = ":%3d %c " and six numbers
        Assert.True(row.Length <= 22);
        Assert.Equal("SCROLL 1", P1TownWindows.ItemRow(121, "SCROLL 1", party, GearRules.PhantasieI));
        Assert.StartsWith("1 M0        FIG ", P1TownWindows.HandOutRow(0, party.Members[0], "FIGHTER"), StringComparison.Ordinal);
        for (var i = 0; i < 9; i++)
            CarriedItems.Put(party.Members[0], 41);
        Assert.Equal("", P1TownWindows.HandOutRow(0, party.Members[0], "FIGHTER"));
        var scene = P1TownWindows.Scene(Layout(), P1TownWindows.HandOut,
            [.. party.Members.Select((m, i) => P1TownWindows.HandOutRow(i, m, "FIGHTER"))], i => Keys.D1 + i, i => Keys.D7 + i)!;
        Assert.DoesNotContain(scene.Buttons, b => b.Click == Keys.D1); // the blank row takes no click (FS-UAE s231)
        Assert.Contains(scene.Buttons, b => b.Click == Keys.D2);
    }

    [Fact]
    public void Dialog_AnswersOnce()
    {
        var d = new P1TownWindowDialog();
        d.Open(P1TownWindowKind.Shop, ["A", "B", "C"], 1);
        Assert.False(d.CursorShown);
        d.HandleKeys([Keys.D7], null!); // no such member
        Assert.True(d.IsOpen);
        d.HandleKeys([Keys.Down], null!);
        Assert.True(d.CursorShown);
        d.HandleKeys([Keys.Enter], null!);
        Assert.False(d.IsOpen);
        Assert.Equal(2, d.TakeAnswer());
        Assert.Null(d.TakeAnswer());

        d.Open(P1TownWindowKind.Inn, ["A"], 1);
        d.HandleKeys([Keys.Enter], null!); // the cursor starts on EXIT INN
        Assert.Equal(P1TownWindowDialog.Cancel, d.TakeAnswer());
        d.Open(P1TownWindowKind.Inn, ["A"], 1);
        d.HandleKeys([Keys.D], null!);
        Assert.Equal(P1TownWindowDialog.Distribute, d.TakeAnswer());
        d.Open(P1TownWindowKind.Mystic, ["1", "2", ""]);
        d.HandleKeys([Keys.Enter], null!);
        Assert.Equal(P1TownWindowDialog.Cancel, d.TakeAnswer());
    }

    [OriginalDataFact]
    public void Leaving_ThePointerIsOffForTheLastOf055Seconds()
    {
        var t = Pack().TownScreen!;
        Assert.Equal(0.55, t.LeavingPointerOffSeconds);
        var end = t.LeavingSeconds + t.LeavingBlackSeconds;
        Assert.False(t.LeavingPointerOff(0));
        Assert.False(t.LeavingPointerOff(end - 0.56));
        Assert.True(t.LeavingPointerOff(end - 0.54));
        Assert.False(t.LeavingPointerOff(end + 0.01));
        Assert.Equal(2 / 60.0, Pack().MapRequesters!.BlockedVisitSeconds, 3);
    }
}
