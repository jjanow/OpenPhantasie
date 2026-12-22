using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

public partial class Game1
{
    // s154: I's DOS path (AMIGA SCREENS off, or a pack without the Amiga's map requesters): a step's lines paged as DOS's
    // boxes, each waiting for a key (P1DosMapPages); a fight Core started waits for the last page. The party defeat runs by
    // itself on DOS's 5.00-s line clock (P1DosDefeatClock). Data: GameData/phantasie1/dos-screens.json.
    private P1DosMapPages? _dosPages;
    private int _dosPage;
    private bool _dosPageArmed;
    private long _dosPagesFightMark;
    private IReadOnlySet<string> _dosPaged = new HashSet<string>();
    private (GameId Game, DosScreens? Screens)? _dosScreens;
    private string? _rowLineBeforeStep; // s156: the message line before a map step (DOS's row 24 under its boxes)
    private string _rowLine = ""; // s231: the last row-24 line shown with no question up (DOS restores it when one closes)

    /// <summary>The running game's <c>dos-screens.json</c>, or null.</summary>
    private DosScreens? DosScreensData
    {
        get
        {
            if (_session is not { } s)
                return null;
            if (_dosScreens is not { } cached || cached.Game != s.Game)
            {
                DosScreens? loaded = null;
                try
                {
                    loaded = DosScreens.TryLoad(GameDataRepository.DefaultPathFor(s.Game));
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                }
                _dosScreens = (s.Game, loaded);
            }
            return _dosScreens.Value.Screens;
        }
    }

    /// <summary>s231: DOS's own text font for its screens, or null (an import without it: the remaster's in 8-px cells).</summary>
    private IFontSource? DosFont => DosScreensData is { } d ? FontSources.NamedWithFallback(d.Font, d.FontFile) : null;

    /// <summary>True while a DOS page is up.</summary>
    private bool DosPagesUp => _dosPages is not null;

    /// <summary>The rows of the DOS page up now, or null.</summary>
    private IReadOnlyList<string>? DosPageRows() =>
        _dosPages is { } pages && _dosPage < pages.Pages.Count ? pages.Pages[_dosPage].Rows : null;

    /// <summary>s156: the dungeon cell under the page up now when Core has moved the party since (op 12, a jammed lock).</summary>
    private P1MapMessageRun.PartyCell? DosPagePartyAt() =>
        _dosPages is { } pages && _dosPage < pages.Pages.Count ? pages.Pages[_dosPage].PartyAt : null;

    /// <summary>s156: the page up now at DOS's places, or null (the remaster's panel then).</summary>
    private P1DosPageLayout? DosPageLayout() =>
        _dosPages is { } pages && _dosPage < pages.Pages.Count && DosScreensData?.Pages is { } places
            ? P1DosPageLayout.For(places, pages.Pages[_dosPage]) : null;

    /// <summary>
    /// After a step or an answer on I's DOS path (the Amiga run did not plan): the step's DOS boxes as pages. True when pages
    /// were planned (the caller leaves the fight's start to them).
    /// </summary>
    private bool PlanDosPages(GameSession s, long mark)
    {
        _dosPaged = new HashSet<string>();
        if (s.Game != GameId.P1 || _combatUi.IsPresenting || DosScreensData?.MapBoxes is not { } boxes)
            return false;
        if (CurrentGameSettings.OriginalScreens && _assets?.Pack?.MapMessage is not null)
            return false; // the Amiga's requesters (P1MapMessageRun) own the map's texts on that path

        if (P1DosMapPages.ForStep(boxes, s, mark, _stepMoveMark) is not { } pages)
            return false;
        _dosPages = pages;
        _dosPage = 0;
        _dosPageArmed = false;
        _dosPagesFightMark = mark;
        _dosPaged = pages.PagedLines;
        // The message line keeps the lines on no page (DOS's row 24); the pages show the rest, once. A step whose lines are
        // all paged keeps the row-24 line from before it (s156).
        SetFeedback(pages.MessageLine(_rowLineBeforeStep), UiText.S("game.event_page_any_key"));
        if (_promptNoteLines.Count > 0)
            _promptNote = string.Join(" ", _promptNoteLines.Where(n => !pages.PagedLines.Contains(n.Trim())));
        _defeatCause = new(); // the report was paged: the defeat box does not repeat it
        _walk = null;
        return true;
    }

    /// <summary>
    /// While DOS pages are up they own every key, click and pad button: <paramref name="pressed"/> (one that came after the
    /// page opened) turns the page; after the last, a fight Core already started gets its screen. True while they own the frame.
    /// </summary>
    private bool UpdateDosPages(GameSession s, bool pressed)
    {
        if (_dosPages is not { } pages)
            return false;
        if (!_dosPageArmed)
        {
            _dosPageArmed = true; // the press that turns the page must come after it opened
            return true;
        }
        if (!pressed)
            return true;
        if (++_dosPage < pages.Pages.Count)
            return true;
        _dosPages = null;
        if (_help == UiText.S("game.event_page_any_key"))
            SetFeedback(_message, HelpForMode(s.Mode)); // the pages' help leaves with them
        if (s.Mode == GameMode.Combat && !_combatUi.IsPresenting)
        {
            NoteEncounterMonsters(s);
            _fightMark = _dosPagesFightMark;
            _combatUi.Start(s);
        }
        return true;
    }

    /// <summary>Drops the pages (a load, the main menu).</summary>
    private void CloseDosPages()
    {
        _dosPages = null;
        _dosPaged = new HashSet<string>();
        _p1DosDefeat = null;
        _dosLeaving = null;
    }

    /// <summary>
    /// s154: I DOS's "LEAVING %s" (OV1 <c>0x483e</c>, called by <c>0x1e15</c> when the town loop returns: row 24 cleared,
    /// the town record's name (<c>[0x6368] + 0x117</c>) printed at column 11, then the auto-save when it is on, then the
    /// overworld's region load OV2 <c>0x547b</c>, which clears every row). The line for I's DOS path (not the Amiga's screens,
    /// which draw their own), or null.
    /// </summary>
    private string? P1DosLeavingLine(GameSession s, string town) =>
        s.Game == GameId.P1 && !(CurrentGameSettings.OriginalScreens && _assets?.Pack?.MapMessage is not null)
            ? UiText.F("game.dos_leaving_x", town) : null;

    /// <summary>s231: I's map on the DOS path: a question or menu restores row 24 when it closes (COM <c>0xd30</c> / <c>0xcf0</c>).</summary>
    private bool DosRowRestored(GameSession s) =>
        s is { Game: GameId.P1, Mode: GameMode.Overworld or GameMode.Dungeon } && DosScreensData?.MapBoxes is not null
        && !(CurrentGameSettings.OriginalScreens && _assets?.Pack?.MapMessage is not null);

    /// <summary>s231: the screen DOS's row 24 belongs to: loading another region or level clears it.</summary>
    private static (GameMode, int) DosRowPlace(GameSession s) =>
        (s.Mode, s.Mode == GameMode.Overworld ? s.Overworld.RegionId : s.Dungeon?.LevelId ?? 0);

    /// <summary>
    /// s231: notes DOS's row 24 after a step or an answer: the last line logged since <paramref name="mark"/> that is on no page
    /// and not the open question's, else the line from before it.
    /// </summary>
    private void NoteDosRow(GameSession s, long mark, bool planned)
    {
        var question = CurrentPrompt?.Lines.Select(l => l.Trim()).ToHashSet() ?? [];
        _rowLine = planned && _dosPages is { } pages ? pages.MessageLine(_rowLineBeforeStep)
            : s.LogSince(mark).Select(l => l.Trim()).LastOrDefault(l => l.Length > 0 && !question.Contains(l))
                ?? _rowLineBeforeStep ?? "";
    }

    /// <summary>s231: a DOS leave under way: the line is up over the town, <see cref="Drawn"/> once a frame showed it.</summary>
    private sealed class DosLeaving(GameSession session, string line)
    {
        public GameSession Session { get; } = session;
        public string Line { get; } = line;
        public bool Drawn { get; set; }
    }

    private DosLeaving? _dosLeaving;

    /// <summary>
    /// s231: the DOS order of a leave: the line on row 24 over the town (one drawn frame: DOS has no wait, only its disk),
    /// then the auto-save, then the overworld with an empty message line (a failed save's line stays). True while it owns the frame.
    /// </summary>
    private bool UpdateDosLeaving()
    {
        if (_dosLeaving is not { } leaving)
            return false;
        if (!ReferenceEquals(leaving.Session, _session))
        {
            _dosLeaving = null;
            return false;
        }
        if (!leaving.Drawn)
            return true;
        _dosLeaving = null;
        var failed = AutoSaveOnLeave(leaving.Session);
        leaving.Session.LeaveTown();
        SetFeedback(failed ?? "", HelpForMode(leaving.Session.Mode));
        return true;
    }

    /// <summary>The town as it stands with row 24 cleared and the line at DOS's column.</summary>
    private void DrawDosLeaving(DosLeaving leaving)
    {
        DrawModeView(leaving.Session, _pixel!, _assets!);
        if (TownPictureScreen(leaving.Session)) // DOS's name is on row 24 itself; a pack may put it higher (the Amiga's y 185)
            UiOverlays.DrawTownLine(_spriteBatch!, _pixel!, _assets!.TownScreen, "", Color.Black);
        UiOverlays.DrawP1DosRow(_spriteBatch!, _pixel!, DosLeavingColumn, DosMessageRow, leaving.Line, DosFont);
        UiOverlays.Hits?.Clear();
        leaving.Drawn = true;
    }

    private const int DosMessageRow = 24;
    private const int DosLeavingColumn = 11; // OV1 0x483e

    // --- The party defeat (endgame.md 4 "Timing") ---

    private P1DosDefeatClock? _p1DosDefeat;
    private ScreenPalette? _dosDefeatPalette;
    private IReadOnlyList<string>? _dosDefeatPaletteFor;

    /// <summary>Whether I's defeat runs by DOS's clock: I, not the Amiga's screens, and the data names the timing.</summary>
    private bool P1DosDefeatTimed => _session is { Game: GameId.P1 } && !P1DefeatScreens && !C64DefeatScreens && !Apple2DefeatScenes
        && DosScreensData?.Defeat is not null;

    /// <summary>
    /// s154: once a frame on I's DOS path: the defeat box and the outcome's lines each hold the data's line time (5.00 s),
    /// then the prompt is answered by itself; a key ends the current line (<see cref="HandleP1DosDefeatKeys"/>).
    /// </summary>
    private void UpdateP1DosDefeat(double now)
    {
        var prompt = _session is not null && _splash is null ? CurrentPrompt : null;
        if (prompt is null || !P1DosDefeatTimed || DosPagesUp
            || prompt.Kind is not (SessionPromptKind.PartyDefeat or SessionPromptKind.DefeatOutcome))
        {
            _p1DosDefeat = null;
            return;
        }
        var lines = Shown(prompt).Lines;
        if (_p1DosDefeat is null || _p1DosDefeat.Kind != prompt.Kind)
        {
            var timing = DosScreensData!.Defeat!;
            var steps = StepsFor(prompt, lines, _defeatCause.Count);
            var tunes = prompt.Kind == SessionPromptKind.DefeatOutcome && _settings.Sound ? timing.TuneSeconds?.ForLines(steps) : null;
            _p1DosDefeat = new P1DosDefeatClock(prompt.Kind, steps, timing, now, tunes); // s231: a tune before each outcome line
        }
        if (_p1DosDefeat.Done(now))
        {
            _p1DosDefeat = null;
            AnswerPrompt(prompt, 1);
        }
    }

    /// <summary>
    /// The timed steps of a defeat prompt: the defeat box is one line on DOS (`core.defeat.your_party_has_been_defeated`), after the
    /// remaster's own report of the step or fight when there is one (s231: a step of its own, so the line stands alone as
    /// on DOS); the outcome is one step per line (ASTRAL PLANE, the demon, each fate).
    /// </summary>
    private static int StepsFor(SessionPrompt prompt, IReadOnlyList<string> lines, int report) =>
        prompt.Kind == SessionPromptKind.PartyDefeat ? (report > 0 ? 2 : 1) : Math.Max(1, lines.Count);

    /// <summary>
    /// A key, click or pad button (the prompt's: A, the D-pad) ends the current defeat line when DOS lets it
    /// (<c>0x3bf8</c>); true when taken. s183: wired into <see cref="HandlePrompt"/> (it was never called, so Return or the
    /// pad's A answered the prompt's one choice at once and skipped every line still to come).
    /// </summary>
    private bool HandleP1DosDefeatKeys(KeyboardState keys, GamePadState pad, SessionPrompt prompt)
    {
        if (_p1DosDefeat is not { } clock || clock.Kind != prompt.Kind)
            return false;
        if (_input.NewKeys(keys).Any() || _mouse.AnyPressed || PromptPadKeys(_input.NewButtons(pad)).Any())
            clock.Key(_updateSeconds);
        return true;
    }

    /// <summary>
    /// s157: the art the outcome draws on DOS's clock, by the pack (user: the pictures follow the art pack, not the
    /// layout): the CGA pack's own DOS pictures, the Amiga pack's defeat pictures, or none (the text panel).
    /// </summary>
    private DosDefeatArt P1DosDefeatArt => _assets is not { } a ? DosDefeatArt.None
        : P1DosDefeatScene.ArtFor(a.Pack?.DefeatPictures is not null && a.Get(PictureNames.DefeatTemple) is not null,
            a.Get(PictureNames.DefeatDemon) is not null, a.Get(PictureNames.DefeatGhost) is not null,
            a.Decor is not null, a.DecorDoor is not null, a.DecorDemonFace is not null, a.PortraitGhost is not null);

    /// <summary>
    /// s157: the outcome with pictures on DOS's clock (<see cref="P1DosDefeatScene"/>): one line at a time on the bottom
    /// row over the temple, the face from the demon's line on, each fate before its line. The Amiga pack's door is shut
    /// on the Astral Plane line and gone with the face on the demon's line (DOS's beats; the Amiga's 7-s sink has no
    /// place on a 5-s line `[~]`). False when the pack has neither set (the text panel then).
    /// </summary>
    private bool DrawP1DosDefeatPictures(SessionPrompt prompt, P1DosDefeatClock clock, IReadOnlyList<string> lines)
    {
        if (prompt.Kind != SessionPromptKind.DefeatOutcome || _prompts.ShownDefeat is not { } defeat || _assets is null
            || _spriteBatch is null || _pixel is null)
            return false;
        var art = P1DosDefeatArt;
        if (art == DosDefeatArt.None)
            return false;
        var frame = clock.InTune(_updateSeconds)
            ? P1DosDefeatScene.DuringTune(clock.Index(_updateSeconds), lines, defeat.Fates.Count)
            : P1DosDefeatScene.At(clock.Index(_updateSeconds), lines, defeat.Fates.Count);
        if (frame.Black)
        {
            _spriteBatch.Draw(_pixel, new Rectangle(0, 0, 320, UiOverlays.ScreenBottom), Color.Black);
            return true;
        }
        var row = P1DosDefeatScene.Row(defeat, frame.Fates);
        if (art == DosDefeatArt.Dos)
        {
            var pictures = _assets.Pack!.DefeatPictures!;
            UseDosDefeatPalette(pictures);
            return UiOverlays.DrawDosDefeatScene(_spriteBatch, _pixel, _assets, pictures, frame, row, DosFont);
        }
        if (!UiOverlays.DrawDefeatScene(_spriteBatch, _pixel, _assets, SessionPromptKind.DefeatOutcome,
                P1DosDefeatScene.AmigaDoor(frame), row, line: null, awaitsReturn: false, clickIsReturn: false))
            return false;
        if (frame.Line is { } line) // s231: the text is DOS's (font, row 24, columns), the pictures the pack's
            UiOverlays.DrawP1DosCentredLine(_spriteBatch, _pixel, line, DosDefeatInk(art), DosFont);
        return true;
    }

    /// <summary>OV1 <c>0x2c7</c>: CGA palette 0 for the defeat screens (the CGA pack's).</summary>
    private void UseDosDefeatPalette(DefeatPicturesLayout pictures)
    {
        if (_screen is null || pictures.Palette is not { } screenPens)
            return;
        if (!ReferenceEquals(_dosDefeatPaletteFor, screenPens))
            (_dosDefeatPalette, _dosDefeatPaletteFor) = (ScreenPalette.From(screenPens), screenPens);
        _screen.PaletteOverride = _dosDefeatPalette;
    }

    /// <summary>The defeat lines' ink: the CGA pictures' (yellow), the Amiga pack's defeat pen, else white.</summary>
    private Color DosDefeatInk(DosDefeatArt art) =>
        art == DosDefeatArt.Dos ? VirtualScreen.ParseColor(_assets!.Pack!.DefeatPictures!.TextColour)
        : _assets?.Pack is { DefeatScreen: { } layout, EndingScene.Palette: { Count: 16 } pens }
            ? VirtualScreen.ParseColor(pens[layout.TextPen]!) : Color.White;

    /// <summary>Draws the defeat prompt's lines shown so far (no "press Enter": DOS asks for no key); true when drawn.</summary>
    private bool DrawP1DosDefeat(SessionPrompt prompt)
    {
        if (_p1DosDefeat is not { } clock || clock.Kind != prompt.Kind || _spriteBatch is null || _pixel is null)
            return false;
        var lines = Shown(prompt).Lines;
        if (prompt.Kind == SessionPromptKind.PartyDefeat)
        {
            if (_defeatCause.Count > 0 && clock.Index(_updateSeconds) == 0)
                UiOverlays.DrawTextPanel(_spriteBatch, _pixel, [.. _defeatCause]); // the remaster's report first
            else
            {
                // s231: OV1 0x2c7..0x2d8: palette 0, the screen cleared, line 1 alone on row 24.
                var art = P1DosDefeatArt;
                if (art == DosDefeatArt.Dos)
                    UseDosDefeatPalette(_assets!.Pack!.DefeatPictures!);
                _spriteBatch.Draw(_pixel, new Rectangle(0, 0, 320, UiOverlays.ScreenBottom), Color.Black);
                foreach (var line in prompt.Lines.Where(l => !string.IsNullOrWhiteSpace(l)).Take(1))
                    UiOverlays.DrawP1DosCentredLine(_spriteBatch, _pixel, line, DosDefeatInk(art), DosFont);
            }
            UiOverlays.Hits?.Clear();
            return true;
        }
        if (DrawP1DosDefeatPictures(prompt, clock, lines))
        {
            UiOverlays.Hits?.Clear(); // a click ends the line (HandleP1DosDefeatKeys), it picks nothing
            return true;
        }
        var shown = clock.LinesShown(_updateSeconds, lines.Count);
        _spriteBatch.Draw(_pixel, new Rectangle(0, 0, 320, UiOverlays.ScreenBottom), Color.Black); // s231: no party strip beside it
        if (shown > 0) // s231: none yet during the first line's tune
            UiOverlays.DrawTextPanel(_spriteBatch, _pixel, [.. lines.Take(shown)]);
        UiOverlays.Hits?.Clear(); // a click ends the line (HandleP1DosDefeatKeys), it picks nothing
        return true;
    }
}
