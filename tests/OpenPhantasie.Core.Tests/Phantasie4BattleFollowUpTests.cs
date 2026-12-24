using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Core.Tests;

/// <summary>Phantasie IV's battle, the s231 follow-up reads (<c>combat.md</c> section 16).</summary>
public class Phantasie4BattleFollowUpTests
{
    private static readonly GameOptions Manual = GameOptions.ForPreset(GameId.P4);
    private static readonly P4Tables T = GameTables.Load(GameId.P4).Phantasie4!.Tables;
    private static readonly P4BattleData B = Phantasie4World.LoadBattleData();

    private sealed class Low : IRandomSource
    {
        public int Next(int minInclusive, int maxExclusive) => minInclusive;
    }

    /// <summary>Two members and one monster (the first type, casting <paramref name="monsterSpell"/> every turn when set).</summary>
    private static P4Battle Fight(P4Party p, int monsterSpell = 0, int monsterSquare = 3)
    {
        var type = monsterSpell == 0 ? B.Monsters[0] with { SpellAbility = 0 }
            : B.Monsters[0] with { SpellAbility = 100, SpellIds = [monsterSpell, monsterSpell, monsterSpell] };
        var b = P4Battle.Dungeon(Manual, T, B with { Monsters = [type, .. B.Monsters.Skip(1)] }, p, new Low(), 0);
        foreach (var x in b.Monsters.Skip(1))
            x.Gone = true;
        b.Monsters[0].Square = monsterSquare;
        b.Monsters[0].Hp = 200;
        return b;
    }

    private static P4Party Party(params int[] spells)
    {
        var p = Phantasie4BattleLeftoversTests.Party(members: 2);
        p.StoryFlags[P4Party.FleeFlag] = 3; // never flee
        p.StoryFlags[P4Party.AttitudeFlag] = 1;
        foreach (var m in p.Members)
            (m.MpMax, m.Mp, m.Strategy) = (90, 90, [0, 0, 2, 6, 2]);
        foreach (var s in spells)
            p.Members[0].Spells[s - 1] = 1;
        return p;
    }

    private static void HandCast(P4Battle b, int spell)
    {
        b.ChooseOption(P4EncounterOption.Fight);
        Assert.True(b.Order(new P4Order(P4ActionKind.Cast, Spell: spell)));
        Assert.True(b.Order(new P4Order(P4ActionKind.Parry)));
    }

    // --- 16.1 Automatic Resurrection -----------------------------------------------------------------------------------

    public enum Fallen { InThisFight, UnderAMonster, BeforeTheFight, NoConstitution, LeftAlive }

    [OriginalDataTheory]
    [InlineData(Fallen.InThisFight, true, true)]
    [InlineData(Fallen.UnderAMonster, false, false)]   // the walk byte of his last square is 0
    [InlineData(Fallen.BeforeTheFight, false, false)]  // never placed
    [InlineData(Fallen.NoConstitution, true, false)]   // offered: only the cast itself reads Constitution
    [InlineData(Fallen.LeftAlive, true, true)]         // offered; the cast costs its MP and does nothing
    public void AutoResurrection_IsForWhoeverLeftTheFieldInThisFight(Fallen how, bool cast, bool alive)
    {
        var p = Party(40);
        p.Members[0].Strategy[4] = 4;
        var fallen = p.Members[1];
        if (how == Fallen.BeforeTheFight)
            fallen.Condition = P4Member.Dead;
        var b = Fight(p);
        b.Monsters[0].State = P4BattleMonster.Asleep;
        if (how == Fallen.UnderAMonster)
            b.Monsters[0].Square = b.Members[1].Square;
        if (how == Fallen.NoConstitution)
            fallen.Abilities[3] = 0;
        if (how == Fallen.LeftAlive)
            b.Members[1].Gone = true;
        else
            fallen.Condition = P4Member.Dead;
        b.Members[1].Square = -1;
        b.ChooseOption(P4EncounterOption.AutoRound);
        Assert.Equal(cast, p.Members[0].Mp < 90);
        Assert.Equal(alive, fallen.Alive);
        if (how == Fallen.LeftAlive)
            Assert.False(b.Members[1].OnField);
    }

    // --- 16.2, 16.3 Spells in force ------------------------------------------------------------------------------------

    [OriginalDataFact]
    public void ASpellCastByHand_IsInForce_UntilTheMonstersOpposite()
    {
        var p = Party(9);
        foreach (var m in p.Members)
            m.MpMax = 0; // no resistance to the monster's Slow
        var b = Fight(p, monsterSpell: 11);
        b.Monsters[0].State = P4BattleMonster.Asleep;
        b.Monsters[0].Wounds[(int)P4BodyPart.RightArm] = P4Body.Serious; // wakes, never acts
        HandCast(b, 9);
        Assert.Contains(9, b.PartySpellsInForce);
        b.Monsters[0].Wounds[(int)P4BodyPart.RightArm] = 0;
        b.ChooseOption(P4EncounterOption.Fight);
        b.Order(new P4Order(P4ActionKind.Parry));
        b.Order(new P4Order(P4ActionKind.Parry));
        Assert.Contains(11, b.MonsterSpellsInForce);
        Assert.DoesNotContain(9, b.PartySpellsInForce); // 0x29DB8
    }

    [OriginalDataTheory]
    [InlineData(11, 9)]   // the monsters' Speed 1 (0x2C2B6)
    [InlineData(9, 11)]   // their Slow 1 (0x2C13A)
    [InlineData(13, 14)]  // their Sink (0x2C390)
    [InlineData(17, 31)]  // Protection 2: their Weakness 2 (0x2C5F8)
    public void APartySpell_ClearsTheMonstersOpposite(int spell, int monsters)
    {
        var b = Fight(Party(spell), monsters);
        b.ChooseOption(P4EncounterOption.Fight);
        b.Order(new P4Order(P4ActionKind.Parry));
        b.Order(new P4Order(P4ActionKind.Parry));
        Assert.Contains(monsters, b.MonsterSpellsInForce);
        b.Monsters[0].Wounds[(int)P4BodyPart.RightArm] = P4Body.Serious;
        HandCast(b, spell);
        Assert.DoesNotContain(monsters, b.MonsterSpellsInForce);
        Assert.Contains(spell, b.PartySpellsInForce);
    }

    [OriginalDataFact]
    public void ACasterStoppedBeforeHisTurn_LeavesNothingInForce()
    {
        var b = Fight(Party(9));
        b.ChooseOption(P4EncounterOption.Fight);
        b.Order(new P4Order(P4ActionKind.Cast, Spell: 9));
        b.Members[0].Member.Condition = P4Member.Asleep;
        b.Order(new P4Order(P4ActionKind.Parry));
        Assert.DoesNotContain(9, b.PartySpellsInForce);
    }

    [OriginalDataFact]
    public void MonstersLevitation_StandsForOneRoundOfOrders()
    {
        var b = Fight(Party(), monsterSpell: 13);
        void Round()
        {
            b.ChooseOption(P4EncounterOption.Fight);
            b.Order(new P4Order(P4ActionKind.Parry));
            b.Order(new P4Order(P4ActionKind.Parry));
        }
        Round();
        Assert.Contains(13, b.MonsterSpellsInForce); // the next orders can answer it with Sink
        b.Monsters[0].Wounds[(int)P4BodyPart.RightArm] = P4Body.Serious;
        Round();
        Assert.DoesNotContain(13, b.MonsterSpellsInForce);
    }

    // --- 16.4 Equipment, 16.5 attack memory ----------------------------------------------------------------------------

    [OriginalDataFact]
    public void AFight_NeverEquips()
    {
        var p = Party();
        var worn = p.Members[0].Worn;
        Assert.NotEqual(0, worn.Weapon);
        p.Members[0].Items = [1, 9, 0, 0, 0, 0, 0, 0, 0]; // a shield and clothing picked up outside town
        var m = Fight(p).Members[0];
        Assert.Equal((worn.Weapon, worn.WeaponValue, 0, 0), (m.WeaponId, m.WeaponValue, m.ShieldId, m.ArmourId));
    }

    [OriginalDataFact]
    public void Equip_ClearsTheValues_AndKeepsAnIdNothingReplaces()
    {
        var m = Party().Members[0];
        var weapon = m.Worn.Weapon;
        m.Items = new int[P4Member.CarriedSlots];
        P4Equipment.Equip(Manual, T.Towns, Phantasie4World.LoadServiceData().Items, m);
        Assert.Equal((weapon, 0), (m.Worn.Weapon, m.Worn.WeaponValue));
        P4Equipment.Clear(m);
        Assert.Equal(P4Worn.None, m.Worn);
    }

    [OriginalDataFact]
    public void AttackMemory_IsKeptForTheNextFight()
    {
        var p = Party();
        var b = Fight(p, monsterSquare: 38);
        b.Members[0].Square = 45;
        b.ChooseOption(P4EncounterOption.Fight);
        b.Order(new P4Order(P4ActionKind.Thrust, 38));
        b.Order(new P4Order(P4ActionKind.Parry));
        Assert.Equal(2, p.AttackMemory[0][38]);
        var next = Fight(p);
        Assert.Equal(2, next.Members[0].AttackMemory[38]);
        Assert.Equal(0, next.Members[0].MemorySquare);
    }

    // --- 16.10 Message speed, 16.12 facing -----------------------------------------------------------------------------

    [OriginalDataTheory]
    [InlineData(5, true)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void MessageSpeed0_SkipsTheFightsMessages_ButNotTheReport(int speed, bool said)
    {
        var p = Party();
        p.CombatMessageSpeed = speed;
        var b = Fight(p, monsterSquare: 38);
        b.Members[0].Square = 45;
        b.Monsters[0].Hp = 1;
        b.ChooseOption(P4EncounterOption.Fight);
        b.Order(new P4Order(P4ActionKind.Thrust, 38));
        b.Order(new P4Order(P4ActionKind.Parry));
        Assert.Equal(P4BattleEnd.AllKilled, b.End);
        var fell = P4MessageWindow.Format("p4x.0x44269", b.Monsters[0].Name).Trim();
        Assert.Equal(said, b.Log.Contains(fell));
        Assert.Contains(b.Log, l => l.Contains(GameText.S("p4x.0x44494"), StringComparison.Ordinal));
    }

    [OriginalDataFact]
    public void AMonsterThatWalkedBeforeItsSpell_IsNotTurned_AndItsAimFacesTheSquareItLeft()
    {
        var p = Party();
        var b = Fight(p, monsterSpell: 9, monsterSquare: 21); // Speed: no _f2f of its own
        b.Members[1].Gone = true;
        b.Members[1].Square = -1;
        var (mon, aim) = (b.Monsters[0], b.Members[0]);
        aim.Square = 24;
        b.ChooseOption(P4EncounterOption.Fight);
        b.Order(new P4Order(P4ActionKind.Parry));
        Assert.NotEqual(21, mon.Square); // it walked along the row toward him
        Assert.Equal(P4BattleFacing.Right, mon.Facing); // its last step's facing
        Assert.Equal(P4BattleFacing.Left, aim.Facing);
    }

    [OriginalDataFact]
    public void Save_KeepsTheWornItemsAndTheMessageSpeed()
    {
        var p = Party();
        p.CombatMessageSpeed = 0;
        var q = P4PartySnapshot.From(p).ToParty();
        Assert.Equal(p.Members[0].Worn, q.Members[0].Worn);
        Assert.Equal(0, q.CombatMessageSpeed);
    }

    // --- 16.11 A round's steps in the original's order ------------------------------------------------------------------

    [OriginalDataFact]
    public void AKillingBlow_CallsTurnsSwingsFlashes_ThenTellsTheDamage_AndFalls()
    {
        var p = Party();
        var b = Fight(p, monsterSquare: 0);
        b.Monsters[0].Hp = 1;
        b.Monsters[0].Square = b.Members[0].Square - P4Battle.Size;
        b.ChooseOption(P4EncounterOption.Fight);
        b.TakeBeats();
        Assert.True(b.Order(new P4Order(P4ActionKind.Thrust, b.Monsters[0].Square)));
        Assert.True(b.Order(new P4Order(P4ActionKind.Parry)));
        var beats = b.TakeBeats();
        Assert.Equal(P4BattleEnd.AllKilled, b.End);
        Assert.Equal(
            [
                P4BeatKind.OrdersEnd, P4BeatKind.RoundStart, P4BeatKind.Say, P4BeatKind.Sound, P4BeatKind.Turn, P4BeatKind.Sound,
                P4BeatKind.Turn,
                P4BeatKind.Swing, P4BeatKind.Flash, P4BeatKind.Swing, P4BeatKind.Sound, P4BeatKind.Open, P4BeatKind.Line,
                P4BeatKind.Wait,
            ], beats.Take(14).Select(x => x.Kind));
        Assert.Contains("damage", beats[12].Text, StringComparison.Ordinal);
        Assert.Equal([P4BeatKind.Sound, P4BeatKind.Line, P4BeatKind.Close, P4BeatKind.Redraw], beats.TakeLast(4).Select(x => x.Kind));
        Assert.Contains("fell", beats[^3].Text, StringComparison.Ordinal);
        Assert.Contains(beats[^2].Figures, f => f.Monster is not null); // he stands until the window has closed
        Assert.DoesNotContain(beats[^1].Figures, f => f.Monster is not null);
        Assert.Empty(b.TakeBeats());
    }

    [OriginalDataFact]
    public void AMonstersCast_IsCalledByTheSpellsName()
    {
        var b = Fight(Party(), monsterSpell: 9);
        b.ChooseOption(P4EncounterOption.Fight);
        b.Order(new P4Order(P4ActionKind.Parry));
        b.TakeBeats();
        b.Order(new P4Order(P4ActionKind.Parry));
        var beats = b.TakeBeats().ToList();
        var call = beats.FindIndex(x => x.Kind == P4BeatKind.Say);
        Assert.Equal(GameText.S("p4x.0x43eb7") + 9, beats[call].Text); // no names in this data: the number
        Assert.Equal((P4BeatKind.Sound, P4Sounds.MonsterCasts), (beats[call + 1].Kind, beats[call + 1].Text));
    }
}
