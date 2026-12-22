using OpenPhantasie.Client;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client.Tests;

/// <summary>T5 <c>p3.body-part-injury</c> in I / II's own screens (docs/plan/17-cross-game-modules.md section 3).</summary>
public class InjuryTextTests
{
    private static Character Member(P3AreaState leg, P3AreaState head = P3AreaState.Okay)
    {
        var c = new Character { Name = "LEGOLAS", HpCur = 5, HpMax = 9, Status = CharacterStatus.Ok };
        c.BodyCondition = new P3BodyAreas { [P3BodyArea.LeftLeg] = leg, [P3BodyArea.Head] = head }.ToCondition();
        P3BodyInjuryModule.SetAwake(c);
        return c;
    }

    [Fact]
    public void ReportsNameOutAndDown()
    {
        Assert.Contains("DOWN", HealthDialog.Line(Member(P3AreaState.Broken)));
        Assert.Contains("OUT", UiOverlays.P1TargetRow(Member(P3AreaState.Okay, P3AreaState.Broken)));
        Assert.Contains("LEGOLAS   L", CombatText.HealthLine(Member(P3AreaState.Broken), 75));
        Assert.Contains("LEGOLAS   O", CombatText.HealthLine(Member(P3AreaState.Okay, P3AreaState.Broken), 75));
    }

    [Fact]
    public void TheSheetListsHurtAreas_VitalFirst_AndNothingForAWholeBody()
    {
        Assert.Equal(["HEAD BROKEN, LEFT LEG GONE"], InjuryText.SheetLines(Member(P3AreaState.Gone, P3AreaState.Broken), 35));
        Assert.Equal(["HEAD BROKEN", "LEFT LEG GONE"], InjuryText.SheetLines(Member(P3AreaState.Gone, P3AreaState.Broken), 20));
        Assert.Empty(InjuryText.SheetLines(Member(P3AreaState.Okay), 35));
        Assert.Empty(InjuryText.SheetLines(new Character(), 35));
    }

    [OriginalDataFact]
    public void DownAndOutMembersStillShareTheirPotions()
    {
        var s = ClientSessions.Overworld();
        s.Party.Members[0].BodyCondition = new P3BodyAreas { [P3BodyArea.LeftLeg] = P3AreaState.Broken }.ToCondition();
        s.Party.Members[1].BodyCondition = new P3BodyAreas { [P3BodyArea.Head] = P3AreaState.Broken }.ToCondition();
        foreach (var m in s.Party.Members)
            P3BodyInjuryModule.SetAwake(m);
        Assert.Equal([0, 1], UsePotionDialog.Users(s)); // III root 0x8cc6 tests nobody's status
        s.Party.Members[1].Status = CharacterStatus.Sleep;
        Assert.Equal([0], UsePotionDialog.Users(s)); // I's own rule stays
    }

    [OriginalDataFact]
    public void TheHitPreviewCountsRanksAndInjury()
    {
        var s = ClientSessions.Fight();
        int Shown() => int.Parse(System.Text.RegularExpressions.Regex.Match(CombatPresenter.FormatHitTooltip(s), @"hit (\d+)%").Groups[1].Value);
        var plain = Shown();
        s.Combat!.Modules = FeatureModuleSet.ForGame(GameId.P1, enable: ["p3.party-ranks", "p3.body-part-injury"],
            injury: SharedInjuryLoader.Shipped);
        Assert.Equal(plain, Shown()); // everyone Front and whole
        s.Party.Members[0].P3.Rank = P3PartyRank.Back; // (0 + 2) / 2 = 1: 30 % below the average
        Assert.Equal(Math.Max(0, plain - 30), Shown());
        s.Party.Members[0].P3.Rank = P3PartyRank.Front;
        s.Party.Members[0].Status = CharacterStatus.Down;
        Assert.Equal(Math.Max(0, plain - 40), Shown());
    }
}
