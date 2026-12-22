using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Client.Audio;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client.Tests;

/// <summary>
/// s158, II ST (FORMAT.md 7.4): the alert boxes drawn after the beep (AES <c>form_alert</c>): the disks' own strings in the
/// pack (<see cref="FieldAlertLine.Box"/>, <see cref="FieldAlerts.CueBoxes"/>), their layout as measured on EmuTOS's
/// <c>form_alert</c> (<see cref="StAlertLook"/>), the holes filled from the remaster's line and the modal box.
/// </summary>
public class P2AlertBoxTests
{
    private static GraphicsPack Pack() =>
        GraphicsPackCatalog.Load(GameDataRepository.DefaultPathFor(GameId.P2)).Find("atari-st")!;

    private static FieldAlerts Alerts() => Pack().FieldSounds!.Alerts!;

    [Fact]
    public void Parse_SplitsLinesAndButtons_KeepsThePadding()
    {
        var a = StAlert.Parse("[0][              |You are improved    |              ][ O.K. ]");
        Assert.Equal(0, a.Icon);
        Assert.Equal(["              ", "You are improved    ", "              "], a.Lines);
        Assert.Equal([" O.K. "], a.Buttons);
        Assert.Equal((20, 6), (a.TextColumns, a.ButtonColumns));
        Assert.Throws<FormatException>(() => StAlert.Parse("no alert"));
    }

    [Fact]
    public void Fill_PrintfHoles_InTurn_WidthPadsLeft()
    {
        var died = StAlert.Parse("[0][%8s has died      ][SORRY]").Fill(["KLEPTO"]);
        Assert.Equal(["  KLEPTO has died      "], died.Lines);
        var xp = StAlert.Parse("[0][              |You need %ld more    |experience points   ][GO AND LEARN]").Fill(["250"]);
        Assert.Equal("You need 250 more    ", xp.Lines[1]);
    }

    [OriginalDataTheory]
    // EmuTOS 1.4 in Hatari (parity/shots, 4 host px per ST px): the root box (inside the 3-px outline) and the button's
    // text area (inside its 3-px border).
    [InlineData("[0][              |You are improved    |              ][ O.K. ]", 72, 77, 176, 56, 128, 117, 56)] // wand-improved
    [InlineData("[0][                | UNUSABLE    |              ][SORRY]", 88, 77, 144, 56, 136, 117, 48)] // wand-unusable
    public void Layout_MatchesTheEmuTosShots(string text, int x, int y, int w, int h, int bx, int by, int bw)
    {
        var layout = Pack().FieldSounds!.Alerts!.Look!.Layout(StAlert.Parse(text));
        Assert.Equal((x, y, w, h), layout.Box);
        Assert.Equal((x - 3, y - 3, w + 6, h + 6), layout.Outline);
        Assert.Equal((bx, by, bw, 8), (layout.Buttons[0].X, layout.Buttons[0].Y, layout.Buttons[0].W, layout.Buttons[0].H));
        Assert.Equal((x + 8, y + 16), (layout.Lines[1].X, layout.Lines[1].Y)); // line 2 from cell (1, 2)
    }

    [OriginalDataFact]
    public void Layout_TwoButtons_AsTheTrainingCostShot()
    {
        // p2-train-thief-level0-cost0.png: box 56,81 208×48; buttons' text areas at x 96 and 168 (7 cells, 2 apart).
        var layout = Alerts().Look!.Layout(StAlert.Parse("[0][          |It will cost %d gold     ][AGREE | NOT ]").Fill(["0"]));
        Assert.Equal((56, 81, 208, 48), layout.Box);
        Assert.Equal([96, 168], layout.Buttons.Select(b => b.X));
        Assert.All(layout.Buttons, b => Assert.Equal((113, 56), (b.Y, b.W)));
    }

    [OriginalDataFact]
    public void Pack_EveryAlertHasTheDisksBox_AndDoneIsTheCastsCue()
    {
        var alerts = Alerts();
        Assert.All(alerts.Lines, l => Assert.NotNull(l.Box));
        Assert.Equal([" YES  ", " NO "], alerts.Lines.Single(l => l.Key == "core.guild.move_not_in_town").Box!.Buttons);
        Assert.Equal(" D O N E !      ", alerts.CueBoxes["town.cast_done"].Lines[1]);
        Assert.Equal([" O.K. "], alerts.CueBoxes["town.cast_done"].Buttons);
        Assert.Equal("Not enough Magic     ", alerts.Lines.Single(l => l.Key == "core.magic.not_enough_mp").Box!.Lines[0]);
        Assert.Equal(alerts.CueBoxes["town.cast_done"].ToString(),
            alerts.Lines.Single(l => l.Key == "core.magic.x_drinks_healing_x_x").Box!.ToString());
    }

    [OriginalDataFact]
    public void Colours_VdiZeroAndOne_OfTheModesPalette()
    {
        var pack = Pack();
        var look = pack.FieldSounds!.Alerts!.Look!;
        Assert.Equal((Color.Black, Color.White), Game1.StAlertColours(look, GameMode.Town, pack.Palettes)); // as the shots
        Assert.Equal((Color.Black, new Color(255, 0, 0)), Game1.StAlertColours(look, GameMode.Overworld, pack.Palettes));
        Assert.Equal((Color.Black, Color.White), Game1.StAlertColours(look, GameMode.Combat, pack.Palettes)); // none listed
    }

    [OriginalDataFact]
    public void Beeps_GiveTheBox_WithTheLinesValues()
    {
        var beeps = new P2AlertBeeps(Alerts());
        var died = beeps.BoxFor(GameText.F("core.aging.x_has_died", "KLEPTO"), GameMode.Town);
        Assert.Equal("  KLEPTO has died      ", died!.Lines[0]);
        Assert.Equal(2, beeps.BoxFor(GameText.S("core.guild.move_not_in_town"), GameMode.Guild)!.Buttons.Count); // YES / NO
        Assert.True(beeps.Beeps(GameText.S("core.guild.move_not_in_town"), GameMode.Town));
        Assert.Null(beeps.BoxFor(GameText.S("core.p2.unusable"), GameMode.Town, fromDialog: false)); // dialog only
        Assert.Null(beeps.BoxFor(GameText.S("core.magic.not_enough_mp"), GameMode.Town)); // a field alert
        Assert.NotNull(beeps.BoxFor(GameText.S("core.magic.not_enough_mp"), GameMode.Dungeon));
    }

    [OriginalDataFact]
    public void Beeps_ARefusalNotedAndReturned_ShowsOneBox()
    {
        var beeps = new P2AlertBeeps(Alerts());
        var line = GameText.S("core.armory.not_enough_gold");
        var boxes = beeps.BoxesFor([line], [line], GameMode.Town);
        Assert.Single(boxes);
        Assert.Equal("You can not afford it    ", boxes[0].Lines[1]);
    }

    [OriginalDataFact]
    public void Look_TheSecondButtonsBorderIsTwoPixels_AndTheBellIsAPackSound()
    {
        var look = Alerts().Look!;
        Assert.Equal((3, 2), (look.BorderOf(0), look.BorderOf(1))); // gemobjop.c ob_sst: DEFAULT + EXIT, EXIT
        var effects = Pack().StDosoundEffects!;
        Assert.Equal(36, look.Bell);
        Assert.True(effects.Has(36));
        // bellsnd: 14 register writes, then the end: the tone rings out on the envelope.
        Assert.NotNull(effects.Score([], 36));
        Assert.Equal((0, 0x34), (effects.Scripts[36][0], effects.Scripts[36][1]));
        Assert.Equal(30, effects.Scripts[36].Length);
    }

    [OriginalDataFact]
    public void Bell_RingsOutOnTheEnvelope_AsTheSleepSoundsDo()
    {
        const double hz = 2_000_000;
        var effects = Pack().StDosoundEffects!;
        var image = effects.TryLoadImage()!;
        Assert.Equal(256 * 4096 / hz, effects.Score(image, 36)!.RingSeconds(hz), 6); // period 0x1000, shape 9
        var bell = SoundEffectPlayer.Render(effects, image, 36, 8000)!;
        Assert.Equal(0, bell.ScriptLength); // Dosound(-1): over at once
        Assert.Contains(bell.RenderAll(), s => Math.Abs(s) > 0.05f);
        // The program's own: only "IS SLEPT" (11 and 14, 0x21c0c / 0x21c2a) ends with its channels on a falling envelope.
        Assert.Equal([11, 14], effects.Sounds.Keys.Concat(effects.Repeats.Keys)
            .Where(n => effects.Score(image, n)!.RingSeconds(hz) > 0).Order());
    }

    [Fact]
    public void Box_AQuestion_GivesItsButton_AClickOutsideRingsTheBell()
    {
        var box = new P2AlertBox();
        var answers = new List<int>();
        var ask = StAlert.Parse("[0][A][ YES  | NO ]");
        Assert.False(box.Click(-1)); // none up
        box.Offer(ask, answers.Add);
        Assert.True(box.Click(-1)); // outside: the bell, the box stays
        Assert.False(box.Click(0)); // on the box beside the buttons: nothing
        Assert.Same(ask, box.Current);
        Assert.False(box.Click(2)); // NO
        Assert.False(box.Shown);
        box.Offer(ask, answers.Add);
        box.HandleKeys([Keys.Y, Keys.Space]);
        Assert.True(box.Shown);
        box.HandleKeys([Keys.Enter]); // the default button
        box.Offer(ask, answers.Add);
        box.HandleKeys([Keys.Escape]); // without a mouse: the other one
        Assert.Equal([2, 1, 2], answers);
    }

    [Fact]
    public void Box_OwnsTheKeys_UntilAnswered_ThenTheNext()
    {
        var box = new P2AlertBox();
        Assert.False(box.HandleKeys([Keys.Enter])); // none up: the keys go on
        var a = StAlert.Parse("[0][A][OK]");
        var b = StAlert.Parse("[0][B][OK]");
        box.Offer(a);
        box.Offer(b);
        Assert.Same(a, box.Current);
        Assert.True(box.HandleKeys([Keys.Left])); // used up, the box stays
        Assert.Same(a, box.Current);
        Assert.True(box.HandleKeys([Keys.Enter]));
        Assert.Same(b, box.Current);
        Assert.True(box.HandleKeys([Keys.Escape, Keys.Space])); // s160: the AES form loop takes Return only
        Assert.Same(b, box.Current);
        Assert.True(box.HandleKeys([Keys.Enter]));
        Assert.False(box.Shown);
        box.Offer(a);
        box.Close();
        Assert.Null(box.Current);
    }

    [OriginalDataFact]
    public void Questions_AreTheDisksTwoAlerts_YesAndOkFirst()
    {
        var q = Alerts().Questions;
        Assert.Equal([" Yes ", " No "], q["printout"].Buttons); // PHANT.RSC 13
        Assert.Equal(["O.K.", "ABORT"], q["printer"].Buttons);   // PHANT.RSC 14
    }

    /// <summary>s231, ST <c>read_scroll 0x292a</c>: 13, on Yes 14; O.K. prints and shows nothing, No / ABORT shows the text.</summary>
    [OriginalDataFact]
    public void UseItem_St_AsksPrintoutInAlerts_BeforeTheScroll()
    {
        var data = GameDataRepository.Load(GameDataRepository.DefaultPathFor(GameId.P2));
        var s = GameSessionFactory.Create(data, new SeededDosRandomSource(7));
        s.StartNewGame();
        s.OpenGuild();
        var c = s.CreateAndEnroll("GLADE", Race.Elf, CharacterClass.Ranger);
        Assert.True(s.TryAddToParty(c, out _));
        s.LeaveGuild();
        c.InventoryItemIds.Clear();
        c.InventoryItemIds.Add(121); // SCROLL A: three pages
        IReadOnlyList<string>? printed = null;
        var d = new UseItemDialog(data) { AlertAsks = true, Printer = l => { printed = l; return "printed"; } };
        void Read()
        {
            d.Open(s);
            d.HandleKeys([Keys.D1], s);
            d.HandleKeys([Keys.D1], s);
        }
        Read();
        Assert.True(d.AskingPrintout);
        Assert.Equal(1, d.AlertQuestions);
        Assert.Equal("GLADE:", d.Lines(s, data)[0]); // the item list under the box
        Assert.Null(d.HandleKeys([Keys.N], s)); // only the box answers
        Assert.True(d.AskingPrintout);
        d.AnswerAlert(false); // No
        d.HandleKeys([], s);
        Assert.Null(printed);
        Assert.StartsWith("SCROLL", d.Lines(s, data)[0]);
        Assert.NotNull(d.ScrollItem);

        Read();
        d.AnswerAlert(true); // Yes
        d.HandleKeys([], s);
        Assert.True(d.AskingPrinter);
        Assert.Equal(3, d.AlertQuestions);
        d.AnswerAlert(true); // O.K.
        Assert.Equal("printed", d.HandleKeys([], s));
        Assert.Null(d.ScrollItem);
        Assert.Equal(data.ScrollItemRecords[121].Sum(r => data.Scrolls.First(sc => sc.Id == r).Lines.Count), printed!.Count);
        Assert.True(d.IsOpen);

        Read();
        d.AnswerAlert(true);
        d.HandleKeys([], s);
        d.AnswerAlert(false); // ABORT: the text
        d.HandleKeys([], s);
        Assert.NotNull(d.ScrollItem);
    }
}
