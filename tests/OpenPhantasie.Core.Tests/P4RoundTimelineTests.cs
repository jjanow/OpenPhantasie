using OpenPhantasie.Core;

namespace OpenPhantasie.Core.Tests;

/// <summary>The schedule of a fight's steps (combat.md section 16.11): order, lengths, the noise that holds the next one.</summary>
public class P4RoundTimelineTests
{
    private static readonly P4CombatTiming Timing = new(Draw: 190, PoseHold: 127, Turn: 2, StepGap: 16, FlightCell: 25,
        WaveCell: 94, Flash: 23, SayDraw: 47, MessageOpen: 415, MessageClose: 322, WaitPerSpeed: 65.6, DamageLead: 42,
        RoundStart: 70, OrdersList: 410, OrdersMember: 42, OrdersEnd: 275, OptionsDraw: 84, OptionsMember: 82);

    private static P4FieldFigure At(int square, int facing = 0, bool step = false) => new(square, null, null, facing, false, step);

    private static P4BattleBeat Beat(P4BeatKind kind, int square = -1, int from = -1, int picture = -1, bool changed = false,
        string text = "", long sequence = 0, int log = 0, params P4FieldFigure[] figures) =>
        new(kind, square, from, picture, changed, text, sequence, figures, [], log);

    private static P4RoundTimeline Play(int speed, double noise, params P4BattleBeat[] beats) =>
        new(beats, [At(24)], [], 0, Timing, speed, m => m == P4Sounds.CombatStep ? noise : 0);

    [Fact]
    public void AWalkedSquare_EmptiesThenFills_InTwoDraws()
    {
        var t = Play(5, 77,
            Beat(P4BeatKind.Sound, text: P4Sounds.CombatStep, sequence: 7, figures: At(24)),
            Beat(P4BeatKind.Turn, 24, figures: At(24)),
            Beat(P4BeatKind.Step, 17, 24, figures: At(17, 1, step: true)));
        Assert.Equal([(0.0, 7L)], t.Sounds);
        Assert.Equal(24, t.At(191).Figures.Single().Square);
        Assert.Empty(t.At(192).Figures); // the square he left is drawn first
        Assert.Equal(At(17, 1, step: true), t.At(382).Figures.Single());
        Assert.Equal(2 + 190 + 190 + 16, t.Length); // measured 390-450 from noise to noise
    }

    [Fact]
    public void AnAutomaticRound_DrawsTheListOfOrders_BeforeItStarts()
    {
        var members = Enumerable.Range(0, 2).Select(_ => new P4MemberView(null!, 1, 1, 3, false, 1, default)).ToList();
        var start = Beat(P4BeatKind.RoundStart, figures: At(17));
        var list = Beat(P4BeatKind.OrdersList, figures: At(17)) with { Members = members };
        var end = Beat(P4BeatKind.OrdersEnd, figures: At(17));
        Assert.Equal(70, Play(5, 0, start).Length); // the monsters surprise the party: no orders
        Assert.Equal(345, Play(5, 0, end, start).Length); // measured 321-375 from the F key
        Assert.Equal(410 + 2 * 42 + 345, Play(5, 0, list, end, start).Length); // measured 787-854 for two members
        var again = Beat(P4BeatKind.OptionsRedrawn, figures: At(17)) with { Members = members };
        Assert.Equal(84 + 2 * 82, Play(0, 0, again).Length); // Auto combat's next round: measured 246-249
        Assert.Equal(Play(5, 0, list, end, start).Length, Play(0, 0, list, end, start).Length); // drawing, not a wait
    }

    [Fact]
    public void TwoTurnsInARow_TheSecondNoiseWaitsForTheFirst()
    {
        P4BattleBeat[] beats =
        [
            Beat(P4BeatKind.Sound, text: P4Sounds.CombatStep, sequence: 1), Beat(P4BeatKind.Turn, 24),
            Beat(P4BeatKind.Sound, text: P4Sounds.CombatStep, sequence: 2), Beat(P4BeatKind.Turn, 17),
        ];
        Assert.Equal([(0.0, 1L), (77.0, 2L)], Play(5, 77, beats).Sounds);
        Assert.Equal(4, Play(5, 0, beats).Length); // _voice returns at once with the sound off
        beats[1] = beats[1] with { Changed = true };
        Assert.Equal([(0.0, 1L), (192.0, 2L)], Play(5, 77, beats).Sounds); // the redraw outlasts it
    }

    [Fact]
    public void ASwing_ShowsTheStepPose_ThenStands()
    {
        var t = Play(5, 0, Beat(P4BeatKind.Swing, 24, figures: At(24)));
        Assert.False(t.At(189).Figures.Single().StepPose);
        Assert.True(t.At(190).Figures.Single().StepPose);
        Assert.False(t.At(507).Figures.Single().StepPose);
        Assert.Equal(507, t.Length);
    }

    [Fact]
    public void Damage_SoundsThenTellsDamageAndWound_InOneWindow()
    {
        var t = Play(5, 0,
            Beat(P4BeatKind.Sound, text: P4Sounds.MonsterDamaged, sequence: 1),
            Beat(P4BeatKind.Open), Beat(P4BeatKind.Line, text: "Duck took 5 damage!", log: 1), Beat(P4BeatKind.Wait),
            Beat(P4BeatKind.Line, text: "Duck's head is wounded!", log: 2), Beat(P4BeatKind.Close, log: 2));
        Assert.Equal(42, t.Sounds.Single().At);
        Assert.Null(t.At(456).Message);
        Assert.Equal(["Duck took 5 damage!"], t.At(457).Message);
        Assert.Equal(1, t.At(457).LogLines);
        Assert.Equal(["Duck took 5 damage!", "Duck's head is wounded!"], t.At(457 + 328).Message);
        Assert.Equal(42 + 415 + 328 + 328 + 322, t.Length, 6);
        Assert.Null(t.At(t.Length).Message);
    }

    [Theory]
    [InlineData(5, 375)] // measured: 356 / 375 / 420
    [InlineData(1, 112.6)]
    [InlineData(10, 703)]
    public void ACall_LastsByTheMessageSpeed(int speed, double length)
    {
        var t = Play(speed, 0, Beat(P4BeatKind.Say, 24, text: "Attack!"));
        Assert.Equal((24, "Attack!"), t.At(0).Balloon);
        Assert.Equal(length, t.Length, 6);
        Assert.Null(t.At(t.Length).Balloon);
    }

    [Theory]
    [InlineData(0, 6, 36)]
    [InlineData(48, 0, 36)]
    [InlineData(3, 45, 30)] // measured: 30 cells in 751 ms
    [InlineData(24, 24, 0)]
    public void AMissile_TakesOneCellPerStepOfTheLongerAxis(int from, int to, int cells)
    {
        Assert.Equal(cells, P4RoundTimeline.Cells(from, to).Count);
        Assert.Equal(25 * cells, Play(5, 0, Beat(P4BeatKind.Flight, to, from, 7)).Length);
    }

    [Theory]
    [InlineData(24, 31, 0)]
    [InlineData(24, 17, 1)]
    [InlineData(24, 23, 2)]
    [InlineData(24, 25, 3)]
    [InlineData(24, 18, 4)]
    [InlineData(24, 16, 5)]
    [InlineData(24, 30, 6)]
    [InlineData(24, 32, 7)]
    public void AnArrow_PointsWhereItFlies(int from, int to, int picture) =>
        Assert.Equal(picture, P4RoundTimeline.ArrowDirection(from, to));
}
