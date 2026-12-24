using OpenPhantasie.Core;

namespace OpenPhantasie.Client;

/// <summary>
/// IV's fights shown in the original's time (combat.md section 16.11): Core resolves a key's steps at once and records them
/// (<see cref="P4Battle.TakeBeats"/>); this plays them by <see cref="P4RoundTimeline"/> at the pack's measured lengths, sounds
/// included (<see cref="SoundsThrough"/>). A key, click or pad button shows the end at once. The steps of a member who is only
/// walking keep nothing waiting: the next key acts as if they were done. A pack without <c>combat_timing</c> shows the end at once.
/// </summary>
public sealed partial class P4DungeonScreen
{
    private P4RoundTimeline? _round;
    private double _roundMs;
    private bool _roundHolds;
    private bool _roundFought;
    private P4Battle? _seenBattle;
    private IReadOnlyList<P4FieldFigure> _seenFigures = [];
    private IReadOnlyList<P4MemberView> _seenMembers = [];
    private int _seenLog;
    private string? _seenLogStart;

    /// <summary>The Sound switch: with it off no effect holds the round, as <c>_voice</c> returns at once.</summary>
    public bool SoundOn { get; set; } = true;

    /// <summary>What the field shows while a round plays, else null.</summary>
    public P4RoundFrame? RoundFrame => _round?.At(_roundMs);

    /// <summary>A round is being shown: its prompt waits, and a key only shows its end.</summary>
    public bool RoundHolds => _round is not null && _roundHolds;

    /// <summary>One frame of real time for the round shown.</summary>
    private void TickRound(double milliseconds)
    {
        if (_round is not null)
            _roundMs += milliseconds;
        SyncRound();
        RunOn();
    }

    /// <summary>
    /// Auto combat goes from round to round by itself, as the original's (user, s234). Without <c>combat_timing</c> a round is
    /// over as soon as it starts, so there a key still asks for the next one, or the whole fight would pass unseen.
    /// </summary>
    private bool AutoRunsOn => Assets?.Pack?.CombatTiming is not null;

    /// <summary>Starts Auto combat's next round once the last one has been shown; a question or page over the fight holds it.</summary>
    private void RunOn()
    {
        if (!AutoRunsOn || _round is not null || MainMenuAsked || SystemUp || !Game.LoopBuilt
            || Game.Battle is not { AutoCombat: true, Prompt: P4BattlePrompt.Options } b)
            return;
        NextAutoRound(b);
        Game.Follow();
        if (Game.Battle is null)
            ResetBattleUi();
        SyncRound();
    }

    private void NextAutoRound(P4Battle b)
    {
        b.ChooseOption(P4EncounterOption.AutoCombat);
        ResetBattleUi();
    }

    /// <summary>Takes the fight's new steps, and ends a round that has been shown.</summary>
    private void SyncRound()
    {
        var b = Game.LoopBuilt ? Game.Battle : null;
        if (!ReferenceEquals(b, _seenBattle))
        {
            _round = null;
            _seenBattle = b;
            _seenFigures = [];
        }
        if (b is null)
            return;
        var beats = b.TakeBeats();
        if (beats.Count > 0)
            StartRound(b, beats);
        if (_round is not null && _roundMs >= _round.Length)
            _round = null;
        _seenFigures = b.FieldFigures();
        _seenMembers = b.MemberViews();
        _seenLog = b.Log.Count;
        _seenLogStart = b.Log.Count > 0 ? b.Log[0] : null;
    }

    private void StartRound(P4Battle b, IReadOnlyList<P4BattleBeat> beats)
    {
        _round = null;
        if (Assets?.Pack?.CombatTiming is not { } timing)
            return;
        var first = _seenFigures.Count == 0;
        var sameLog = b.Log.Count >= _seenLog && _seenLog > 0 && ReferenceEquals(b.Log[0], _seenLogStart);
        _round = new P4RoundTimeline(beats, first ? beats[0].Figures : _seenFigures, first ? beats[0].Members : _seenMembers,
            sameLog ? _seenLog : 0, timing, b.Party.CombatMessageSpeed, SoundLength);
        _roundMs = 0;
        _roundHolds = beats.Any(x => x.Kind is not (P4BeatKind.Turn or P4BeatKind.Step or P4BeatKind.Sound));
        _roundFought = beats.Any(x => x.Kind == P4BeatKind.RoundStart);
    }

    /// <summary>How long <paramref name="moment"/>'s effect plays, ms (<c>_voice</c> outputs one byte less than its length).</summary>
    private double SoundLength(string moment) =>
        SoundOn && Assets?.Pack?.AdpcmEffects is { } fx && fx.EffectsFor(moment) is [var n, ..]
            ? 2000.0 * (fx.Lengths[n] - 1) / fx.SampleRateHz : 0;

    /// <summary>Shows the round's end at once (Auto combat then goes on); true when that is all the key does.</summary>
    public bool SkipRound()
    {
        SyncRound();
        var held = RoundHolds;
        _round = null;
        if (held)
            RunOn();
        return held;
    }

    /// <summary>
    /// Of the sounds noted up to <paramref name="noted"/> in the party's log, the last one that may play now: a round's own
    /// wait for their moment.
    /// </summary>
    public long SoundsThrough(long noted)
    {
        SyncRound();
        if (_round is null)
            return noted;
        foreach (var (at, sequence) in _round.Sounds)
            if (at > _roundMs)
                return sequence - 1;
        return noted;
    }

    /// <summary><c>_say</c>'s window (<c>0x20474</c>) for a text of <paramref name="textWidth"/> pixels said on <paramref name="square"/>.</summary>
    public static (int X, int Y, int Width, int Height) BalloonWindow(int square, int textWidth)
    {
        var width = textWidth + 8;
        var x = P4Battle.Col(square) * FieldCellWidth + 20;
        // The original runs on to the right of the field, which ends here.
        return (Math.Max(0, Math.Min(x, FieldWidth - 2 - width)), P4Battle.Row(square) * FieldCellHeight - 8, width, 22);
    }
}
