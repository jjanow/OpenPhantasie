namespace OpenPhantasie.Core;

/// <summary>What one step of a fight shows (combat.md section 16.11); <see cref="P4RoundTimeline"/> gives it its length.</summary>
public enum P4BeatKind
{
    /// <summary><c>_b_face</c>: the combatant on <c>Square</c> turns; with <c>Changed</c> his square is drawn again.</summary>
    Turn,

    /// <summary>A walked square: <c>_e_drpos(From, 0)</c>, <c>_e_drpos(Square, 0)</c>.</summary>
    Step,

    /// <summary><c>_e_drpos(square, 0)</c>: the square drawn again (somebody fell, left or appeared).</summary>
    Redraw,

    /// <summary><c>_e_drpos(square, 1)</c>: the step pose, then the standing pose.</summary>
    Swing,

    /// <summary><c>_shoot(From, Square, Picture)</c>.</summary>
    Flight,

    /// <summary><c>_flpix</c> of <c>Picture</c> (none: −1) on the square, before its <see cref="Swing"/>.</summary>
    Flash,

    /// <summary><c>_say</c>: <c>Text</c> beside the combatant on <c>Square</c>.</summary>
    Say,

    /// <summary><c>_msg(1)</c>: the message window opens.</summary>
    Open,

    /// <summary>A line printed in the message window.</summary>
    Line,

    /// <summary><c>_bwait</c>.</summary>
    Wait,

    /// <summary><c>_msg(0)</c>: <c>_bwait</c>, then the window closes.</summary>
    Close,

    /// <summary>A sound moment (<c>Text</c>), the party log's number <c>Sequence</c>.</summary>
    Sound,

    /// <summary>
    /// <c>_eoptinit</c> after a round of Auto combat: the option window is drawn again, and the next round goes on with no key.
    /// </summary>
    OptionsRedrawn,

    /// <summary>
    /// <c>_membermenu</c> with no key to wait for (an automatic round): the list of the members' actions is drawn in the
    /// Command window, a row each, before the round starts.
    /// </summary>
    OrdersList,

    /// <summary><c>_membermenu</c>'s end, after F or the automatic list: the Command window is restored.</summary>
    OrdersEnd,

    /// <summary>The members' orders are done; the field is drawn anew before the first actor of the round.</summary>
    RoundStart,
}

/// <summary>A combatant as the field shows him at one moment.</summary>
public sealed record P4FieldFigure(int Square, P4BattleMember? Member, P4BattleMonster? Monster, int Facing, bool Flying,
    bool StepPose);

/// <summary>A member's status line at one moment.</summary>
public sealed record P4MemberView(P4BattleMember Member, int Hp, int Condition, int State, bool Gone, int MoveLeft,
    P4ActionKind Order);

/// <summary>
/// One step of the fight in the original's order, with the field, the members and the log (<see cref="LogLines"/>: how many
/// lines were out) as they stood after it.
/// </summary>
public sealed record P4BattleBeat(P4BeatKind Kind, int Square, int From, int Picture, bool Changed, string Text, long Sequence,
    IReadOnlyList<P4FieldFigure> Figures, IReadOnlyList<P4MemberView> Members, int LogLines);

public sealed partial class P4Battle
{
    private readonly List<P4BattleBeat> _beats = [];
    private readonly HashSet<object> _stepPose = [];

    /// <summary>The steps since the last call, oldest first (the front end plays them). A new round's choice drops untaken ones.</summary>
    public IReadOnlyList<P4BattleBeat> TakeBeats()
    {
        var taken = _beats.ToList();
        _beats.Clear();
        return taken;
    }

    /// <summary>The combatants on the field now, all standing.</summary>
    public IReadOnlyList<P4FieldFigure> FieldFigures() => Figures(false);

    /// <summary>The members' status now.</summary>
    public IReadOnlyList<P4MemberView> MemberViews() =>
        [.. Members.Select(m => new P4MemberView(m, m.Member.Hp, m.Member.Condition, m.State, m.Gone, m.MoveLeft, m.Order.Kind))];

    private List<P4FieldFigure> Figures(bool poses) =>
    [
        .. Members.Where(m => m.OnField)
            .Select(m => new P4FieldFigure(m.Square, m, null, m.Facing, m.Flying, poses && _stepPose.Contains(m))),
        .. Monsters.Where(m => m.OnField)
            .Select(m => new P4FieldFigure(m.Square, null, m, m.Facing, m.Group.Flying, poses && _stepPose.Contains(m))),
    ];

    private void Beat(P4BeatKind kind, int square = -1, int from = -1, int picture = -1, bool changed = false, string text = "",
        long sequence = 0) =>
        _beats.Add(new P4BattleBeat(kind, square, from, picture, changed, text, sequence, Figures(true), MemberViews(), _log.Count));

    private object? OnSquare(int sq) => (object?)MemberAt(sq) ?? MonsterAt(sq);

    /// <summary>Notes a sound of the fight in the party's log and in its place among the beats.</summary>
    private void Sound(string moment)
    {
        Party.Sounds.Note(moment);
        Beat(P4BeatKind.Sound, text: moment, sequence: Party.Sounds.Sequence);
    }

    /// <summary><c>_b_face</c>: the noise (nobody flying), then the redraw in the step pose when the facing changed.</summary>
    private void Face(int sq, int delta)
    {
        if (MemberAt(sq) is { } m)
        {
            var old = m.Facing;
            Footstep(m.Flying);
            m.Facing = P4BattleFacing.Turn(old, delta);
            Faced(m, m.Facing != old);
        }
        else if (MonsterAt(sq) is { } mon)
        {
            var old = mon.Facing;
            Footstep(mon.Group.Flying);
            mon.Facing = P4BattleFacing.Turn(old, delta);
            Faced(mon, mon.Facing != old);
        }

        void Faced(object who, bool changed)
        {
            if (changed)
                _stepPose.Add(who);
            Beat(P4BeatKind.Turn, sq, changed: changed);
        }
    }

    /// <summary>One walked square: the turn, then <c>_b_mmove</c> and both squares drawn.</summary>
    private void WalkStep(int from, int to, Action place)
    {
        Face(from, to - from);
        if (OnSquare(from) is { } who)
            _stepPose.Add(who);
        place();
        Beat(P4BeatKind.Step, to, from);
    }

    /// <summary><c>_f2f</c>'s picture of <paramref name="kind"/>: below 100 a missile, from 100 a flash (combat.md section 16.11).</summary>
    private void Picture(int a, int b, int kind)
    {
        if (kind < 100)
        {
            Beat(P4BeatKind.Flight, b, a, kind >= 7 && kind != WaveKind ? kind + P4RoundTimeline.ArrowDirection(a, b) : kind);
            return;
        }
        if (kind < 300)
            Swing(a);
        Beat(P4BeatKind.Flash, b, a, kind switch { > 300 => kind - 300, 300 or 200 => -1, > 200 => kind - 200, _ => 6 });
        Swing(b);
    }

    /// <summary><c>_f2f</c>'s kind for the Shock Wave.</summary>
    public const int WaveKind = 20;

    private void Swing(int sq)
    {
        if (OnSquare(sq) is { } who)
            _stepPose.Remove(who); // the standing pose is what stays
        Beat(P4BeatKind.Swing, sq);
    }

    /// <summary>A message in <c>_msg</c>'s window by itself: opened, printed, closed after the wait.</summary>
    private void Window(Action say)
    {
        Beat(P4BeatKind.Open);
        Printed(say);
        Beat(P4BeatKind.Close);
    }

    /// <summary>The lines <paramref name="say"/> adds to the log, printed in the open message window.</summary>
    private void Printed(Action say)
    {
        var from = _log.Count;
        say();
        if (_log.Count > from)
            Beat(P4BeatKind.Line, text: string.Join('\n', _log.Skip(from)));
    }

    /// <summary>
    /// <c>_say</c>: <paramref name="text"/> beside the combatant on <paramref name="square"/>, with his name before it in the
    /// log; nothing at message speed 0.
    /// </summary>
    private void Call(int square, string name, string text)
    {
        if (Party.CombatMessageSpeed == 0)
            return;
        Say(name.Length == 0 ? text : name + ": " + text);
        Beat(P4BeatKind.Say, square, text: text);
    }
}
