using System.Security.Cryptography;
using System.Text;
using OpenPhantasie.Data;

namespace OpenPhantasie.Core.Tests;

/// <summary>
/// T5 <c>p3.bows</c> switched off: town arrivals (Armory churn), treasure, creation and training draw the numbers and give
/// the results they gave before the module was built. The hashes were recorded on the commit before it (b99136f2).
/// </summary>
public class BowsOffGoldenTests
{
    [OriginalDataTheory]
    [InlineData(GameId.P1, "C4833E9A957C8C5E7285B0E02DE8CF79")]
    [InlineData(GameId.P2, "AF9251FC7F55CA2A2116B5618F53966B")]
    public void ShopsLootAndTraining_AreAsBeforeTheModule(GameId game, string expected)
    {
        var data = GameDataRepository.Load(GameDataRepository.DefaultPathFor(game));
        var rng = new SeededDosRandomSource(2026);
        var s = GameSessionFactory.Create(data, rng);
        s.StartNewGame();
        s.OpenGuild();
        var trace = new StringBuilder();
        for (var i = 0; i < 6; i++)
        {
            var c = s.RollNewMember(Race.Human, (CharacterClass)i);
            Assert.True(s.TryEnrollNewMember(c, "M" + i, out var error), error);
            Assert.True(s.TryAddToParty(c, out error), error);
            c.Experience = 1_000_000_000;
        }
        s.LeaveGuild();
        for (var round = 0; round < 60; round++)
        {
            s.TownExitAverageLevel = round / 4;
            s.EnterTown(1 + round % 12);
            s.Party.GoldCarried = 60_000;
            var m = s.Party.Members[round % 6];
            trace.Append(s.Train(m).Message).Append(m.Level).Append(m.HpMax).Append(m.Skills).Append('\n');
            trace.AppendJoin(',', s.CurrentTown!.Stock).Append('\n');
        }
        foreach (var monster in data.Monsters)
        {
            var enc = new CombatEncounter(s.Party) { TreasureItemIds = [.. monster.TreasureItems], MonsterLevel = 5 };
            for (var k = 0; k < 10; k++)
                trace.AppendJoin(',', TreasureDrop.Roll(enc, null, data.Items.Count, rng, [])).Append(';');
        }
        trace.Append(rng.NextDosWord());
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(trace.ToString())))[..32];
        Assert.Equal(expected, hash);
    }
}
