namespace OpenPhantasie.Core;

/// <summary>
/// The lengths of a fight's steps in milliseconds, measured on the X68000 (combat.md section 16.11; the pack's
/// <c>combat_timing</c>).
/// </summary>
/// <param name="Draw">One square drawn (<c>_e_drpos</c>); the change shows at its end.</param>
/// <param name="PoseHold">The loop after the step pose of <c>_e_drpos(sq, 1)</c>.</param>
/// <param name="Turn"><c>_b_face</c> itself.</param>
/// <param name="StepGap">From a walked square to the next turn.</param>
/// <param name="FlightCell">A missile's 8-pixel step.</param>
/// <param name="WaveCell">The Shock Wave's 8-pixel step.</param>
/// <param name="Flash"><c>_flpix</c> on the target up to the redraw.</param>
/// <param name="SayDraw"><c>_say</c> without its wait.</param>
/// <param name="MessageOpen"><c>_msg(1)</c> with its first line.</param>
/// <param name="MessageClose"><c>_msg(0)</c> after its wait.</param>
/// <param name="WaitPerSpeed"><c>_bwait</c> for each step of the message speed.</param>
/// <param name="DamageLead">From the last picture to the damage sound.</param>
/// <param name="RoundStart">From <c>_membermenu</c>'s end to the first actor of the round.</param>
/// <param name="OrdersList"><c>_membermenu</c>'s list, drawn before an automatic round's start, without its rows.</param>
/// <param name="OrdersMember">What each member adds to it.</param>
/// <param name="OrdersEnd">The Command window restored after the orders (<c>_paste_buf</c>).</param>
/// <param name="OptionsDraw"><c>_eoptinit</c> between two rounds of Auto combat, without its rows.</param>
/// <param name="OptionsMember">What each member adds to it.</param>
public sealed record P4CombatTiming(double Draw, double PoseHold, double Turn, double StepGap, double FlightCell, double WaveCell,
    double Flash, double SayDraw, double MessageOpen, double MessageClose, double WaitPerSpeed, double DamageLead, double RoundStart,
    double OrdersList = 0, double OrdersMember = 0, double OrdersEnd = 0,
    double OptionsDraw = 0, double OptionsMember = 0);

/// <summary>What the field shows from <see cref="At"/> milliseconds on.</summary>
/// <param name="Balloon"><c>_say</c>'s text and the square of who says it.</param>
/// <param name="Message">The lines in <c>_msg</c>'s window (null: closed).</param>
/// <param name="Picture">A missile or flash picture and its top-left corner, field pixels.</param>
/// <param name="Wave">The Shock Wave's cells drawn so far.</param>
public sealed record P4RoundFrame(double At, IReadOnlyList<P4FieldFigure> Figures, IReadOnlyList<P4MemberView> Members, int LogLines,
    (int Square, string Text)? Balloon = null, IReadOnlyList<string>? Message = null, (int Picture, int X, int Y)? Picture = null,
    IReadOnlyList<(int X, int Y)>? Wave = null, bool WaveAcross = false);

/// <summary>
/// The schedule of a fight's steps (<see cref="P4BattleBeat"/>): what is on the field at each moment and when each sound
/// starts. A sound that starts while the one before still plays waits for its end and holds everything after it, as
/// <c>_ADPCMOUT</c> does (two turns in a row: 76 ms, the length of the noise). No graphics, no clock: the front end asks by time.
/// </summary>
public sealed class P4RoundTimeline
{
    private readonly List<P4RoundFrame> _frames = [];
    private readonly List<(double At, long Sequence)> _sounds = [];

    /// <param name="speed">The combat message speed 0–10 (<see cref="P4Party.CombatMessageSpeed"/>).</param>
    /// <param name="soundLength">How long a moment's effect plays, ms (0: silent or sound off).</param>
    public P4RoundTimeline(IReadOnlyList<P4BattleBeat> beats, IReadOnlyList<P4FieldFigure> before,
        IReadOnlyList<P4MemberView> membersBefore, int logBefore, P4CombatTiming timing, int speed, Func<string, double> soundLength)
    {
        ArgumentNullException.ThrowIfNull(beats);
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(soundLength);
        double t = 0, soundEnd = 0;
        var wait = timing.WaitPerSpeed * speed;
        var shown = new P4RoundFrame(0, before, membersBefore, logBefore);
        _frames.Add(shown);
        List<string>? window = null;

        void Show(P4RoundFrame f)
        {
            shown = f with { At = t };
            _frames.Add(shown);
        }

        foreach (var b in beats)
        {
            P4RoundFrame After() => shown with { Figures = b.Figures, Members = b.Members, LogLines = b.LogLines, Picture = null };
            switch (b.Kind)
            {
                case P4BeatKind.Sound:
                    if (b.Text is P4Sounds.MemberDamaged or P4Sounds.MonsterDamaged)
                        t += timing.DamageLead;
                    var length = soundLength(b.Text);
                    if (length > 0)
                    {
                        t = Math.Max(t, soundEnd);
                        soundEnd = t + length;
                    }
                    _sounds.Add((t, b.Sequence));
                    break;
                case P4BeatKind.Turn:
                    t += timing.Turn;
                    if (b.Changed)
                        t += timing.Draw;
                    Show(After());
                    break;
                case P4BeatKind.Step:
                    t += timing.Draw;
                    Show(After() with { Figures = [.. b.Figures.Where(f => f.Square != b.Square)] });
                    t += timing.Draw;
                    Show(After());
                    t += timing.StepGap;
                    break;
                case P4BeatKind.Redraw:
                    t += timing.Draw;
                    Show(After());
                    break;
                case P4BeatKind.Swing:
                    t += timing.Draw;
                    Show(After() with { Figures = [.. b.Figures.Select(f => f.Square == b.Square ? f with { StepPose = true } : f)] });
                    t += timing.PoseHold + timing.Draw;
                    Show(After());
                    break;
                case P4BeatKind.Flash:
                    Show(After() with
                    {
                        Picture = b.Picture < 0 ? null
                            : (b.Picture, P4Battle.Col(b.Square) * 48 + PictureInset, P4Battle.Row(b.Square) * 40 + PictureInset),
                    });
                    t += timing.Flash;
                    break;
                case P4BeatKind.Flight when b.Picture == P4Battle.WaveKind:
                    var cells = Cells(b.From, b.Square);
                    for (var i = 1; i <= cells.Count; i++)
                    {
                        Show(After() with { Wave = [.. cells.Take(i)], WaveAcross = Across(b.From, b.Square) });
                        t += timing.WaveCell;
                    }
                    Show(After() with { Wave = null });
                    break;
                case P4BeatKind.Flight:
                    foreach (var c in Cells(b.From, b.Square))
                    {
                        Show(After() with { Picture = (b.Picture, 8 * c.X + PictureInset, 8 * c.Y + PictureInset) });
                        t += timing.FlightCell;
                    }
                    Show(After());
                    break;
                case P4BeatKind.Say:
                    Show(After() with { Balloon = (b.Square, b.Text) });
                    t += timing.SayDraw + wait;
                    Show(After() with { Balloon = null });
                    break;
                case P4BeatKind.Open:
                    t += timing.MessageOpen;
                    window = [];
                    break;
                case P4BeatKind.Line:
                    (window ??= []).AddRange(b.Text.Split('\n'));
                    Show(After() with { Message = [.. window] });
                    break;
                case P4BeatKind.Wait:
                    t += wait;
                    break;
                case P4BeatKind.Close:
                    t += wait + timing.MessageClose;
                    window = null;
                    Show(After() with { Message = null });
                    break;
                case P4BeatKind.OptionsRedrawn:
                    t += timing.OptionsDraw + timing.OptionsMember * b.Members.Count;
                    break;
                case P4BeatKind.OrdersList:
                    t += timing.OrdersList + timing.OrdersMember * b.Members.Count;
                    break;
                case P4BeatKind.OrdersEnd:
                    t += timing.OrdersEnd;
                    break;
                case P4BeatKind.RoundStart:
                    t += timing.RoundStart;
                    Show(After());
                    break;
            }
        }
        Length = t;
    }

    /// <summary>
    /// From a cell's corner to a flight or flash picture's (32 × 32) corner: the picture's centre lies on the point
    /// <c>_shoot</c> maps to a square, (8 x + 24, 8 y + 24) <c>[~]</c>.
    /// </summary>
    public const int PictureInset = 8;

    /// <summary>When everything has been shown.</summary>
    public double Length { get; }

    public IReadOnlyList<P4RoundFrame> Frames => _frames;

    /// <summary>When each sound of the party's log starts.</summary>
    public IReadOnlyList<(double At, long Sequence)> Sounds => _sounds;

    /// <summary>What the field shows <paramref name="milliseconds"/> after the start.</summary>
    public P4RoundFrame At(double milliseconds)
    {
        int lo = 0, hi = _frames.Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (_frames[mid].At <= milliseconds)
                lo = mid;
            else
                hi = mid - 1;
        }
        return _frames[lo];
    }

    /// <summary>The last sound started by <paramref name="milliseconds"/>, or null.</summary>
    public long? SoundAt(double milliseconds)
    {
        long? last = null;
        foreach (var (at, sequence) in _sounds)
            if (at <= milliseconds)
                last = sequence;
        return last;
    }

    /// <summary><c>_itmpix</c>: what the direction of flight adds to an arrow's picture.</summary>
    public static int ArrowDirection(int from, int to) => P4BattleFacing.Toward(from, to) switch
    {
        -7 => 1,
        -1 => 2,
        1 => 3,
        -6 => 4,
        -8 => 5,
        6 => 6,
        8 => 7,
        _ => 0,
    };

    private static bool Across(int from, int to) =>
        Math.Abs(P4Battle.Col(to) - P4Battle.Col(from)) * 6 > Math.Abs(P4Battle.Row(to) - P4Battle.Row(from)) * 5;

    /// <summary>
    /// <c>_shoot</c>'s cells <c>[C]</c>: the field is a grid of 6 × 5 cells of 8 pixels per square; a Bresenham line from the
    /// first square's cell toward the second's, one per step of the longer axis, the target's own cell not among them.
    /// </summary>
    public static IReadOnlyList<(int X, int Y)> Cells(int from, int to)
    {
        var (x, y) = (P4Battle.Col(from) * 6, P4Battle.Row(from) * 5);
        var dx = P4Battle.Col(to) * 6 - x;
        var dy = P4Battle.Row(to) * 5 - y;
        var (sx, sy) = (Math.Sign(dx), Math.Sign(dy));
        var (ax, ay) = (Math.Abs(dx), Math.Abs(dy));
        var cells = new List<(int X, int Y)>();
        var xMajor = Across(from, to);
        var n = xMajor ? ax : ay;
        var err = n;
        for (var i = 0; i < n; i++)
        {
            cells.Add((x, y));
            err -= xMajor ? ay : ax;
            var minor = err < 0;
            if (minor)
                err += n;
            if (xMajor || minor)
                x += sx;
            if (!xMajor || minor)
                y += sy;
        }
        return cells;
    }
}
