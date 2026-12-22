using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>
/// s154: Phantasie I DOS's party-defeat lines (OV1 <c>0x24c</c>, <c>endgame.md</c> 4 "Timing"): each line holds
/// <see cref="DosDefeatTiming.LineSeconds"/> (500 hundredths, COM <c>0x3bf8</c>) and, when
/// <see cref="DosDefeatTiming.KeyEndsLine"/>, a key ends that line's wait early (the next line starts then). One clock per
/// defeat prompt: <paramref name="steps"/> lines from <paramref name="start"/> (seconds). s231: <paramref name="tunes"/>
/// holds the seconds of the tune before each line (0 or none: no tune); the tune blocks, its line comes after it, and a
/// key pressed during it is dropped (<c>0x3bf8</c> flushes the keyboard first). No MonoGame types.
/// </summary>
public sealed class P1DosDefeatClock(SessionPromptKind kind, int steps, DosDefeatTiming timing, double start,
    IReadOnlyList<double>? tunes = null)
{
    private int _index;
    private double _since = start;

    /// <summary>The prompt this clock times.</summary>
    public SessionPromptKind Kind { get; } = kind;

    /// <summary>The line up at <paramref name="now"/> (0-based; <c>steps</c> once all are over).</summary>
    public int Index(double now)
    {
        Advance(now);
        return _index;
    }

    /// <summary>True while the tune before the current line plays: the line is not up yet.</summary>
    public bool InTune(double now)
    {
        Advance(now);
        return _index < steps && now - _since < Tune(_index);
    }

    /// <summary>How many of <paramref name="count"/> lines show at <paramref name="now"/> (they add up, none is dropped; 0 only
    /// during the first line's tune).</summary>
    public int LinesShown(double now, int count) =>
        InTune(now) ? Math.Clamp(_index, 0, Math.Max(1, count)) : Math.Clamp(Index(now) + 1, 1, Math.Max(1, count));

    private double Tune(int index) => tunes is not null && index < tunes.Count ? tunes[index] : 0;

    /// <summary>True once the last line's wait is over.</summary>
    public bool Done(double now) => Index(now) >= steps;

    /// <summary>A key at <paramref name="now"/>: ends the current line's wait when DOS lets it.</summary>
    public void Key(double now)
    {
        Advance(now);
        if (!timing.KeyEndsLine || _index >= steps || InTune(now))
            return;
        _index++;
        _since = now;
    }

    private void Advance(double now)
    {
        while (_index < steps && now - _since >= Tune(_index) + timing.LineSeconds)
        {
            _since += Tune(_index) + timing.LineSeconds;
            _index++;
        }
    }
}
