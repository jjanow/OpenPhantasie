using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Core;

namespace OpenPhantasie.Client;

public partial class Game1
{
    private SessionPrompt? _p1CuePrompt;
    private readonly P1MapHolds _p1Holds = new();
    private P1MonsterShapeCache? _p1Shapes;
    private bool _p1FightLoading;
    private readonly P1MoveQueue _p1QueuedMoves = new();
    private readonly P1KeyRepeat _p1KeyRepeat = new();
    private (int Dx, int Dy)? _p1MoveNow;

    /// <summary>I Amiga's map cues (pack <c>cue_sounds</c>) apply: I, AMIGA SCREENS on and a pack with them.</summary>
    private bool P1MapCues => _session is { Game: GameId.P1 } && CurrentGameSettings.OriginalScreens
        && _assets?.Pack?.CueSounds is not null && _assets.Pack.DosoundEffects is not null;

    /// <summary>
    /// s153 / s154: I Amiga's question sounds (pack <c>cue_sounds</c>), under AMIGA SCREENS: 19 when "A TOWN. ENTER?" /
    /// `core.overworld.a_dungeon_enter` opens, 27 when the BLACK KNIGHTS menu opens; the question shows after the sound's hold
    /// (<see cref="P1MapHolds.HoldPrompt"/>; 0 with the Sound switch off). The step tone plays at the step itself
    /// (<see cref="StepAfterTone"/>). Called once a frame and right after a deferred step.
    /// </summary>
    private void UpdateP1CueSounds()
    {
        var prompt = _session is not null && !_combatUi.IsPresenting ? _prompts.Current : null;
        if (!P1MapCues || prompt is null)
        {
            _p1CuePrompt = prompt;
            return;
        }
        if (SamePrompt(prompt, _p1CuePrompt))
            return;
        _p1CuePrompt = prompt;
        var cues = _assets!.Pack!.CueSounds!;
        int? sound = null;
        if (prompt.Kind == SessionPromptKind.OverworldEntry)
            sound = cues.OverworldEntry;
        else if (prompt.Kind == SessionPromptKind.WildernessEncounter
                 && prompt.Lines.Any(l => l.Contains(WildernessEncounter.BlackKnightsTitle, StringComparison.Ordinal)))
            sound = cues.BlackKnights;
        if (sound is not int n)
            return;
        if (_settings.Sound)
            _effects.Play(_assets.Pack.DosoundEffects, n);
        _p1Holds.HoldPrompt(_updateSeconds, P1SoundSeconds(n), prompt);
    }

    private static bool SamePrompt(SessionPrompt a, SessionPrompt? b) =>
        b is not null && (ReferenceEquals(a, b) || (a.Kind == b.Kind && a.Lines.SequenceEqual(b.Lines)));

    /// <summary>The prompt held back by a question sound's hold now (<see cref="CurrentPrompt"/> hides it).</summary>
    private bool P1PromptHeld(SessionPrompt? prompt) =>
        prompt is not null && _p1Holds.PromptHeld(prompt, _updateSeconds, (a, b) => SamePrompt((SessionPrompt)a, b as SessionPrompt));

    /// <summary>
    /// s154: I Amiga's step tone before a map move (h65 <c>+0x158</c>, the tone h89 <c>+0xd2</c> = pack sound 31; the
    /// player blocks): the tone plays and <paramref name="move"/> runs after its hold (at once with the Sound switch off).
    /// The tone comes for every move, a refused one too (the Amiga plays it before h59 / h41 test the cell). False when
    /// the cue does not apply (the caller moves at once).
    /// </summary>
    private bool StepAfterTone(Action move)
    {
        if (!P1MapCues || _assets!.Pack!.CueSounds!.Step is not int tone)
            return false;
        if (_settings.Sound)
            _effects.Play(_assets.Pack.DosoundEffects, tone);
        _p1Holds.Defer(_updateSeconds, P1SoundSeconds(tone), () =>
        {
            move();
            UpdateP1CueSounds(); // 19 / 27 right after the move, so the question never shows before its sound
        });
        return true;
    }

    /// <summary>
    /// s156: I Amiga's tone before an Options pick on the map (h65 <c>+0x158</c> plays it for every code 0–8 its input
    /// routine returns: the moves 5–8 and the Options menu's picks 0–4 = Inspect, Health, Cast Spell, Use potions, Look; the
    /// player blocks, then h47 <c>+0x7a</c> hands 0–4 to h50 / h41 <c>+0x1eac</c>): on the overworld or in the dungeon the
    /// tone plays and <paramref name="open"/> (the remaster's dialog for that pick, by its key or the map bar's item) runs
    /// after its hold; a refusal it returns goes on the message line, an opened dialog's help on the help line. False when
    /// the cue does not apply (the caller opens at once).
    /// </summary>
    private bool MapOptionAfterTone(GameSession s, Func<string?> open)
    {
        if (s.Mode is not (GameMode.Overworld or GameMode.Dungeon))
            return false;
        return StepAfterTone(() =>
        {
            if (!ReferenceEquals(_session, s) || s.Mode is not (GameMode.Overworld or GameMode.Dungeon))
                return;
            if (open() is { } refused)
                SetFeedback(refused, HelpForMode(s.Mode));
            if (OpenModal is { } opened)
                SetFeedback(_message, opened.Help);
        });
    }

    /// <summary>
    /// The fight's screen after a map FIGHT: under AMIGA SCREENS with I's pack, the monster pictures' disk read first
    /// (s154, <see cref="CombatFieldLayout.ShapeLoadSeconds"/>, only when a group is not in the three-slot cache), the map
    /// still up meanwhile (<see cref="ViewMode"/>).
    /// </summary>
    private void StartFightScreen(GameSession s)
    {
        var seconds = P1ShapeLoadSeconds(s);
        if (seconds <= 0)
        {
            _combatUi.Start(s);
            return;
        }
        _p1FightLoading = true;
        _p1Holds.Defer(_updateSeconds, seconds, () =>
        {
            _p1FightLoading = false;
            if (ReferenceEquals(_session, s) && s.Mode == GameMode.Combat && !_combatUi.IsPresenting)
                _combatUi.Start(s);
        });
    }

    private double P1ShapeLoadSeconds(GameSession s)
    {
        if (s.Game != GameId.P1 || !CurrentGameSettings.OriginalScreens || s.Combat is not { } combat
            || _assets?.Pack?.CombatField is not { ShapeLoadSeconds: > 0, ShapeCacheSlots: > 0 } layout)
            return 0;
        _p1Shapes ??= new P1MonsterShapeCache(layout.ShapeCacheSlots); // the program run's cache (h54 +2)
        var groups = combat.Ranks.Where(r => r.Members.Count > 0).Select(r => r.Members[0].Id).ToList();
        return _p1Shapes.Load(groups) > 0 ? layout.ShapeLoadSeconds : 0;
    }

    /// <summary>
    /// Once a frame: a deferred step or fight whose hold is over runs. True while a hold runs: the map takes no input (the
    /// moves pressed meanwhile are kept in order and made one at a time after it, each with its own tone, as the Amiga's
    /// port keeps every event and h65 takes one a call: <see cref="P1MoveQueue"/>).
    /// </summary>
    private bool UpdateP1Holds(GameSession s, KeyboardState keys, GamePadState pad)
    {
        _p1Holds.Update(_updateSeconds);
        if (!_p1Holds.Busy(_updateSeconds))
            _p1ToneView = P1ToneView.AsIs;
        _p1MoveNow = null;
        var pressed = s.Mode is GameMode.Overworld or GameMode.Dungeon
            ? _input.PressedFieldMove(keys, pad, CurrentGameSettings.DiagonalMoves) : null;
        var repeat = UpdateP1KeyRepeat(keys, pressed);
        if (_p1Holds.Busy(_updateSeconds))
        {
            if (pressed is { } move)
                _p1QueuedMoves.Press(move);
            else if (repeat is { } again)
                _p1QueuedMoves.Press(again);
            return true;
        }
        if (repeat is { } due)
            _p1QueuedMoves.Press(due);
        // Made this frame by the map's input; a question, box or dialog that opened takes the queue's place (dropped).
        _p1MoveNow = _p1QueuedMoves.Next(mapWaits: s.Mode is GameMode.Overworld or GameMode.Dungeon
            && CurrentPrompt is null && OpenModal is null && !DosPagesUp && !MapBoxesUp && MapWaitLines() is null);
        return false;
    }

    /// <summary>s231: the held move key's repeat due this frame (<see cref="P1KeyRepeat"/>), only while the map cues apply.</summary>
    private (int Dx, int Dy)? UpdateP1KeyRepeat(KeyboardState keys, (int Dx, int Dy)? pressed)
    {
        if (!P1MapCues)
        {
            _p1KeyRepeat.Clear();
            return null;
        }
        var cues = _assets!.Pack!.CueSounds!;
        int? key = _input.RealKeysPressed(keys).Select(k => (int?)k).LastOrDefault();
        var due = _p1KeyRepeat.Update(_updateSeconds, key, pressed, k => keys.IsKeyDown((Keys)k),
            cues.KeyRepeatDelaySeconds, cues.KeyRepeatSeconds);
        return _session?.Mode is GameMode.Overworld or GameMode.Dungeon && !_options.IsOpen && !_combatUi.IsPresenting && !_showInventory && !_showBestiary ? due : null;
    }

    /// <summary>
    /// s158: an I Amiga cue that blocks (h89's player, FORMAT.md "Sound effects"): the sound plays with the Sound switch on
    /// and the input waits for its hold (<see cref="P1SoundSeconds"/>; nothing with the switch off, user s129).
    /// </summary>
    /// <param name="view">s231: what shows while it sounds (FORMAT.md "Requesters and holds, s231", the table of sites).</param>
    private void PlayP1Cue(int sound, P1ToneView view = P1ToneView.AsIs)
    {
        if (!_settings.Sound || _assets?.Pack?.DosoundEffects is not { } effects)
            return;
        _effects.Play(effects, sound);
        _p1Holds.Defer(_updateSeconds, P1SoundSeconds(sound), static () => { });
        if (view != P1ToneView.AsIs && _p1Holds.Busy(_updateSeconds))
            _p1ToneView = view;
    }

    /// <summary>s162: <see cref="PlayP1Cue"/> once the holds running now are over (the Amiga's blocking sounds in turn).</summary>
    private void PlayP1CueInTurn(int sound, P1ToneView view = P1ToneView.AsIs)
    {
        if (_settings.Sound && view != P1ToneView.AsIs && _p1Holds.Busy(_updateSeconds) && _p1ToneView == P1ToneView.AsIs)
            _p1ToneView = view; // the answer's effect waits for the sound before it too
        _p1Holds.Defer(_updateSeconds, 0, () => PlayP1Cue(sound, view));
    }

    /// <summary>s231: what the screen shows while a blocking town / sheet sound plays.</summary>
    private enum P1ToneView
    {
        /// <summary>As the state is (no window changed, or the caller defers its step itself).</summary>
        AsIs,

        /// <summary>The window is closed (EndRequest ran), the picture under it shows; what opens next waits.</summary>
        Gone,

        /// <summary>The list stays up as it was when its gadget was picked.</summary>
        Stays,
    }

    private P1ToneView _p1ToneView;
    private Action? _p1LastModalDraw; // the dialog as last drawn, for P1ToneView.Stays

    /// <summary>s231: a town / sheet sound holds back the answer's effect: the dialogs, the held requesters and the message line
    /// are drawn by <see cref="P1ToneView"/> until the last sound in turn is over.</summary>
    private bool P1ToneHeld => _p1ToneView != P1ToneView.AsIs;

    /// <summary>s231: the tones of the answers given this frame, before the frame is drawn (the counters make a second call do nothing).</summary>
    private void UpdateP1TonesAfterInput()
    {
        if (_session is null || !P1MapCues)
            return;
        UpdateP1SheetTone();
        UpdateP1ScrollBeep();
        UpdateP1ListTones();
        UpdateP1TownWindow();
        UpdateGameSounds();
    }

    /// <summary>s231: <paramref name="then"/> after the list tone, the screen as it stands meanwhile (the Armory's list, h26 <c>+0x8f6</c>).</summary>
    private void AfterP1ListTone(Action then)
    {
        P1ArmoryTone();
        if (_p1Holds.Busy(_updateSeconds))
            _p1Holds.Defer(_updateSeconds, 0, then);
        else
            then();
    }

    private string? _p1SheetToneState;
    private (int PrintoutBeeps, int Tones, int PotionsDrunk) _p1UseItemCounts;
    private UseItemDialog? _p1ScrollDialog;

    /// <summary>
    /// s162 / s163: I Amiga's town Use item (h8 <c>+0x1342</c>) once a frame: the beep before each printout question (pack
    /// <c>cue_sounds.scroll_read</c>, h29 <c>+0x24e</c> → h26 <c>+0x6e</c>; the questions are drawn with
    /// <see cref="UseItemDialog.AmigaTown"/>, else the beep plays as the text shows), the list tone (<c>list_tone</c>: the
    /// chooser's cancel h23 <c>+0x22a</c>, the item list's answer h26 <c>+0x16a</c>, the text's close h29 <c>+0x318</c>) and
    /// "D O N E !" after a potion drunk (h8 <c>+0x14ba</c> / <c>+0x1540</c>; its beep is the drink line's alert).
    /// </summary>
    private void UpdateP1ScrollBeep()
    {
        var dialog = _useItemDialog; // null before a game starts; a new game makes a new one (counting from 0)
        if (dialog is null)
            return;
        dialog.AmigaTown = P1MapCues && P1TownRequesterReady("scroll_printout");
        dialog.Printer ??= lines => UiText.F("game.printed_to_x", PartyPrintout.WriteLines(lines));
        var counts = (dialog.PrintoutBeeps, dialog.Tones, dialog.PotionsDrunk);
        if (!ReferenceEquals(dialog, _p1ScrollDialog))
        {
            _p1ScrollDialog = dialog;
            _p1UseItemCounts = counts;
            return;
        }
        var before = _p1UseItemCounts;
        _p1UseItemCounts = counts;
        if (!P1MapCues)
            return;
        var cuesPack = _assets!.Pack!.CueSounds!;
        if (counts.Tones != before.Tones && dialog.AmigaTown && cuesPack.ListTone is int tone)
            PlayP1Cue(tone, P1ToneView.Gone); // first: the item list's tone comes before the scroll's question beeps
        if (dialog.AskingPrintout && counts.PrintoutBeeps != before.PrintoutBeeps && cuesPack.ScrollReadSeconds > 0)
        {
            _p1Holds.Defer(_updateSeconds, cuesPack.ScrollReadSeconds, static () => { }); // s231: scrolls.dtx read, the bare town
            _p1ToneView = P1ToneView.Gone;
        }
        if (counts.PrintoutBeeps != before.PrintoutBeeps && cuesPack.ScrollRead is int beep)
            PlayP1CueInTurn(beep, P1ToneView.Gone);
        if (counts.PotionsDrunk != before.PotionsDrunk && _session?.Mode == GameMode.Town)
            OpenP1TownHeld("done");
    }

    /// <summary>
    /// s158: I Amiga's tone after the character sheet's answers (pack <c>cue_sounds.sheet_tone</c>, h89 <c>+0xd2</c>): h29
    /// <c>+0xcf4</c> after any button of requester 14, <c>+0xe86</c> / <c>+0xf52</c> / <c>+0x934</c> after each view's EXIT,
    /// h23 <c>+0x734</c> after each gadget of the SPELLS view's requester 12, h23 <c>+0xc56</c> after Guild › New's PURGE /
    /// KEEP. Played when the step changes from one of these to anything else; the next step shows after it (s231):
    /// the SPELLS list stays up meanwhile, any other view is gone. Once a frame.
    /// </summary>
    private void UpdateP1SheetTone()
    {
        var state = _session is { } s ? P1SheetToneState(s) : null;
        var before = _p1SheetToneState;
        _p1SheetToneState = state;
        if (before is null || state == before || !P1MapCues || _assets!.Pack!.CueSounds!.SheetTone is not int tone)
            return;
        PlayP1Cue(tone, before.StartsWith("spells:", StringComparison.Ordinal) ? P1ToneView.Stays : P1ToneView.Gone);
    }

    /// <summary>The sheet step drawn as an Amiga requester now (null: none), for <see cref="UpdateP1SheetTone"/>.</summary>
    private string? P1SheetToneState(GameSession s)
    {
        if (P1Requesters is not { Sheet: not null })
            return null;
        if (_inspectDialog.SheetMember is not null)
            return "sheet";
        if (_inspectDialog.PageShown is var (page, _))
            return page == 0 ? "spells:" + _inspectDialog.AmigaSpellFirst : "page:" + page;
        if (P1RolledSheetFor(s) is not null && _guildNewDialog.RolledMember is { } rolled)
            return "rolled:" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(rolled);
        return null;
    }

    private (int Town, int Guild, int Lists)? _p1ListToneCounts;
    private bool _p1ShowPartyUp;
    private readonly P1ListScroll _p1ListScroll = new();

    /// <summary>
    /// s165: I Amiga's list tone (pack <c>cue_sounds.list_tone</c>, h89 <c>+0xd2</c>; FORMAT.md "Sound effects") at the
    /// town's and the Guild's list moments the remaster has, once a frame. Town: a member chooser's cancel (h23
    /// <c>+0x22a</c>: Cast spell's WHO WILL CAST A SPELL? and HEALING's target, the Bank's `towndlg.who_will_withdraw`), the Bank
    /// deposit's shares (FS-UAE s232; the Amiga's second tone closes its EACH SHARE IS box, which the remaster's deposit lacks) and Show
    /// party's close (h26 <c>+0x33e</c>, <see cref="NoteP1ShowParty"/>). Guild: the choosers' cancel (DROP, LEARN,
    /// TRAINED), New's race and class picks (h23 <c>+0xa34</c>) and the roster list's answers (h26 <c>+0x614</c>: Add,
    /// Purge, Rename, Inspect's who list). The Armory's (h26 <c>+0x8f6</c>) plays from its input (<see cref="P1ArmoryTone"/>).
    /// </summary>
    private void UpdateP1ListTones()
    {
        if (_session is null)
        {
            // s171: no I–III session (the main menu, IV): the dialogs counted here are made with the session.
            _p1ListToneCounts = null;
            return;
        }
        var counts = (Town: _castDialog.ChooserCancels + _withdrawDialog.ChooserCancels + _prompts.DepositsShared,
            Guild: _guildDropDialog.ChooserCancels + _guildWhoDialog.ChooserCancels,
            Lists: _distributeDialog.Answers + _guildNewDialog.ListTones + _guildAddDialog.ListTones + _guildPickDialog.ListTones + _inspectDialog.WhoTones);
        var before = _p1ListToneCounts;
        _p1ListToneCounts = counts;
        var mode = _session?.Mode;
        // s231: the lists' scroll gadgets (the transport and roster lists, the Armory's stock).
        IPagedDialog? list = _transportDialog.IsOpen ? _transportDialog : _guildAddDialog.IsOpen ? _guildAddDialog
            : _guildPickDialog.IsOpen ? _guildPickDialog : _guildListDialog.IsOpen ? _guildListDialog : null;
        var stock = list is null && mode == GameMode.Town && _townMenu.Place == TownPlace.Armory && OpenModal is null;
        var scrolled = _p1ListScroll.Scrolled(stock ? UiOverlays.ArmoryScroll : list?.Page is null ? null : list,
            stock ? UiOverlays.ArmoryScroll.Offset : list?.Page?.Offset ?? 0);
        var showPartyClosed = _p1ShowPartyUp && !_inspectDialog.IsOpen;
        if (showPartyClosed || mode != GameMode.Town)
            _p1ShowPartyUp = false;
        if (before is not { } b || !P1MapCues || _assets!.Pack!.CueSounds!.ListTone is not int tone)
            return;
        if ((mode == GameMode.Town && (counts.Town > b.Town || showPartyClosed))
            || (mode == GameMode.Guild && counts.Guild > b.Guild))
            PlayP1Cue(tone, P1ToneView.Gone); // the chooser's requester has ended
        else if (mode is GameMode.Town or GameMode.Guild && counts.Lists > b.Lists)
            PlayP1Cue(tone, P1ToneView.Stays); // h23 +0xa34 / +0xbf8, h26 +0x614: the list window is still up
        else if (scrolled)
            PlayP1Cue(tone);
    }

    /// <summary>s165: the town's Show party (h26 <c>+0x322</c>: requester 6, then the tone <c>+0x33e</c> when it closes) opened.</summary>
    private void NoteP1ShowParty(GameSession s)
    {
        if (s.Mode == GameMode.Town && _inspectDialog.IsOpen)
            _p1ShowPartyUp = true;
    }

    /// <summary>
    /// s165: I Amiga's Armory stock list (h26 <c>+0x660</c>: "%-9s IS SHOPPING", the stock in "%-29.29s" rows) plays the
    /// list tone after each gadget (<c>+0x8f6</c>), before the buy runs: the remaster's buy (Return on a row) and its
    /// leaving (EXIT). Its scroll gadgets: <see cref="P1ListScroll"/>.
    /// </summary>
    private void P1ArmoryTone()
    {
        if (P1MapCues && _assets!.Pack!.CueSounds!.ListTone is int tone)
            PlayP1Cue(tone);
    }

    /// <summary>Drops the holds (a load, the main menu).</summary>
    private void ResetP1Holds()
    {
        _p1Holds.Reset();
        _p1ToneView = P1ToneView.AsIs;
        _p1LastModalDraw = null;
        _p1TownWindow.Close();
        _p1InnLine = false;
        _p1EachShare = null;
        _fadePending = false; // its deferred start went with the holds
        _p1FightLoading = false;
        _p1QueuedMoves.Clear();
        _p1KeyRepeat.Clear();
        _p1MoveNow = null;
        _p1CuePrompt = null;
        _cycleMapAt = null; // a load redraws the map (h2 +0x328): the water's stored colours
    }
}
