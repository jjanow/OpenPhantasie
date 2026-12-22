using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Core;

namespace OpenPhantasie.Client;

public partial class Game1
{
    // s231: I Amiga's town windows behind AMIGA SCREENS (FORMAT.md "Requesters and holds, s231"): WHO WILL SHOP? before the
    // Armory, the Mystic, the Inn's report with DISTRIBUTE / EXIT INN and the item hand-out it opens.
    private readonly P1TownWindowDialog _p1TownWindow = new();

    /// <summary>"THE INN" stands on the town line (h26 <c>+0x988</c>, pen 5) from the report until its windows are gone.</summary>
    private bool _p1InnLine;

    private bool P1TownWindowReady(string key) =>
        P1Requesters is { TownPalette: not null } layout && layout.Windows.ContainsKey(key) && _session?.Mode == GameMode.Town;

    /// <summary>The Armory was picked: "WHO WILL SHOP?" first. False: no such window, the Armory opens as elsewhere.</summary>
    private bool AskP1Shopper(GameSession s)
    {
        if (!P1TownWindowReady(P1TownWindows.Shop) || s.Party.Members.Count == 0)
            return false;
        _townMenu.LeaveArmory();
        _p1TownWindow.Open(P1TownWindowKind.Shop, [.. s.Party.Members.Select(P1TownWindows.ShopRow)], _members.Clamp(s.Party.Members.Count));
        SetFeedback("", _p1TownWindow.Help);
        return true;
    }

    private bool ShowP1Mystic(GameSession s)
    {
        if (!P1TownWindowReady(P1TownWindows.Mystic))
            return false;
        var reading = TownMenus.ReadMystic(s.Party);
        s.ConsultMystic();
        _p1TownWindow.Open(P1TownWindowKind.Mystic, P1TownWindows.MysticRows(reading));
        return true;
    }

    private bool ShowP1InnReport(GameSession s)
    {
        if (!P1TownWindowReady(P1TownWindows.Inn))
            return false;
        var before = s.Party.Members.Select(m => m.MagicMax).ToList();
        s.RestAtInn();
        _p1TownWindow.Open(P1TownWindowKind.Inn, [.. s.Party.Members.Select((m, i) => P1TownWindows.InnRow(m, m.MagicMax > before[i]))], 1);
        _p1InnLine = true;
        return true;
    }

    private (long Gold, long Experience)? _p1EachShare;
    private bool _p1EachShareOnBlack;
    private string _p1ShareMessage = "";

    /// <summary>
    /// "EACH SHARE IS:" for the split the town entry just made (D-037; h5 <c>+0x34a</c>): walking in, before the town's
    /// picture is drawn (<see cref="P1TownNotDrawnYet"/>); by TRANSPORTATION over the new town, after the fade.
    /// </summary>
    private void OfferP1EachShare()
    {
        if (_session?.TakeTownEntryShare() is { } share)
        {
            _p1EachShare = P1TownWindowReady(P1TownWindows.EachShare) ? share : null;
            _p1EachShareOnBlack = _lastMode != GameMode.Town;
        }
        if (_p1EachShare is not { } due)
            return;
        if (!P1TownWindowReady(P1TownWindows.EachShare))
        {
            _p1EachShare = null;
            return;
        }
        if (TransportFading || _fadePending || _screen is { Frozen: true } || OpenModal is not null || _p1Holds.Busy(_updateSeconds))
            return;
        _p1EachShare = null;
        _p1ShareMessage = _message;
        _p1TownWindow.Open(P1TownWindowKind.Share, P1TownWindows.ShareRows(due.Gold, due.Experience));
        SetFeedback("", _p1TownWindow.Help);
    }

    /// <summary>The walked-in party's report and its tone come before Pelnor.pic is loaded: the screen is cleared (h77 <c>+0x246</c>).</summary>
    private bool P1TownNotDrawnYet =>
        _p1EachShareOnBlack && (_p1EachShare is not null || _p1TownWindow is { IsOpen: true, Kind: P1TownWindowKind.Share }
            || (_p1TownWindow.Kind == P1TownWindowKind.Share && P1ToneHeld)) && _session?.Mode == GameMode.Town;

    /// <summary>
    /// Once a frame: the closed window's answer. The Mystic, the Inn and a cancelled shopper play the tone first, the window
    /// already gone (h23 <c>+0x88e</c>, h26 <c>+0xafe</c>, h23 <c>+0x22a</c>); a picked shopper plays none.
    /// </summary>
    private void UpdateP1TownWindow()
    {
        OfferP1EachShare();
        if (_p1InnLine && !_p1TownWindow.IsOpen && !_p1TownWindow.AnswerWaiting && !_distributeDialog.IsOpen && !P1ToneHeld && !_p1Holds.Busy(_updateSeconds))
            _p1InnLine = false;
        if (_session is not { Mode: GameMode.Town } s || _p1TownWindow.TakeAnswer() is not { } answer)
            return;
        if (_p1TownWindow.Kind == P1TownWindowKind.Shop && answer >= 0)
        {
            _members.Row = answer;
            if (answer < s.Party.Members.Count && CarriedItems.IsFull(s.Party.Members[answer])) // h8 +0xe6: HE HAS NINE ITEMS, then the question again
            {
                if (_assets?.Pack?.CueSounds?.Alerts is { } alerts)
                    PlayP1CueInTurn(alerts.Sound, P1ToneView.Gone);
                OpenP1TownHeld("nine_items", _ => AskP1Shopper(s));
                return;
            }
            _townMenu.EnterArmory();
            _townCursor = 0;
            SetFeedback(UiText.F("game.x_is_shopping", s.Party.Members[_members.Clamp(s.Party.Members.Count)].Name), HelpForMode(s.Mode));
            return;
        }
        SetFeedback(_p1TownWindow.Kind == P1TownWindowKind.Share ? _p1ShareMessage : "", HelpForMode(s.Mode));
        if (P1MapCues && _assets!.Pack!.CueSounds!.ListTone is int tone)
            PlayP1Cue(tone, P1ToneView.Gone);
        if (_p1TownWindow.Kind == P1TownWindowKind.Inn && answer == P1TownWindowDialog.Distribute)
            _p1Holds.Defer(_updateSeconds, 0, () =>
            {
                if (ReferenceEquals(_session, s) && s.Mode == GameMode.Town)
                    RunTownChoice(s, TownChoice.Distribute, null);
            });
    }

    /// <summary>After a buy: the ninth item shows h26 <c>+0x0(1)</c>'s requester (no beep) and asks for a shopper again (h8 <c>+0x17c</c>).</summary>
    private void AfterP1Buy(GameSession s, Character shopper, bool bought)
    {
        if (bought && CarriedItems.IsFull(shopper) && P1TownWindowReady(P1TownWindows.Shop))
            OpenP1TownHeld("ninth_item", _ => AskP1Shopper(s));
    }

    /// <summary>The town window or hand-out for <paramref name="modal"/>, or null.</summary>
    private RequesterScene? P1TownWindowFor(IModalDialog modal, GameSession s)
    {
        if (P1Requesters is not { } layout || s.Mode != GameMode.Town || _data is null)
            return null;
        if (ReferenceEquals(modal, _p1TownWindow))
            return _p1TownWindow.Kind switch
            {
                P1TownWindowKind.Shop => P1TownWindows.Scene(layout, P1TownWindows.Shop, _p1TownWindow.Rows, i => Keys.D1 + i, _ => Keys.Escape),
                P1TownWindowKind.Share => P1TownWindows.Scene(layout, P1TownWindows.EachShare, _p1TownWindow.Rows, null, _ => Keys.Enter),
                P1TownWindowKind.Mystic => P1TownWindows.Scene(layout, P1TownWindows.Mystic, _p1TownWindow.Rows, null, _ => Keys.Enter),
                _ => P1TownWindows.Scene(layout, P1TownWindows.Inn, _p1TownWindow.Rows, null, i => i == 0 ? Keys.D : Keys.Escape),
            };
        if (!ReferenceEquals(modal, _distributeDialog))
            return null;
        var pool = s.ItemDistribution?.Remaining ?? [];
        return P1TownWindows.Scene(layout, P1TownWindows.HandOut,
            [.. s.Party.Members.Select((m, i) => P1TownWindows.HandOutRow(i, m, DistributeDialog.ClassName(m)))],
            i => Keys.D1 + i, i => i == 0 ? Keys.D7 : Keys.D8,
            [.. pool.Take(6).Select(id => P1TownWindows.ItemRow(id, DistributeDialog.ItemName(_data, id), s.Party, s.Gear))]);
    }

    /// <summary>The box the keyboard's or the pad's cursor stands on, once either is in use there; or null.</summary>
    private Rectangle? P1TownWindowMark(IModalDialog modal, RequesterScene scene)
    {
        int index;
        if (ReferenceEquals(modal, _p1TownWindow))
        {
            if (!(PadWording.Active || _p1TownWindow.CursorShown))
                return null;
            index = _p1TownWindow.Kind == P1TownWindowKind.Shop ? _p1TownWindow.Cursor : P1TownWindows.ButtonIndex + _p1TownWindow.Cursor;
        }
        else if (ReferenceEquals(modal, _distributeDialog) && (PadWording.Active || _distributeDialog.CursorShown))
            index = _distributeDialog.Cursor >= 2 ? _distributeDialog.Cursor - 2 : P1TownWindows.ButtonIndex + _distributeDialog.Cursor;
        else
            return null;
        return scene.Buttons.Where(b => b.Index == index).Select(b => (Rectangle?)new Rectangle(b.Rect.X, b.Rect.Y, b.Rect.W, b.Rect.H)).FirstOrDefault();
    }

    /// <summary>"THE INN" on the town line in the town palette's pen 5, over the town's name (h80 <c>+0x818</c> clears the line).</summary>
    private void DrawP1InnLine()
    {
        if (_p1InnLine && _assets?.TownScreen is { } layout && P1Requesters?.TownPalette is { } palette)
            UiOverlays.DrawTownLine(_spriteBatch!, _pixel!, layout, UiText.S("p1town.the_inn"), VirtualScreen.ParseColor(palette[5]));
    }
}
