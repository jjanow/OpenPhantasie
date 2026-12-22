namespace OpenPhantasie.Core;

/// <summary>
/// P3 "Reset the game" (<c>docs/plan/16-reset-game.md</c>): Purge (the original's own command: DOS I's Utility → Reset the
/// game, the manual's "Starts a new game, from scratch") or Keep (the remaster's: the characters stay, the world resets).
/// </summary>
public enum ResetMode
{
    /// <summary>An empty Guild, as on first play.</summary>
    Purge,

    /// <summary>The save's characters stay (out of the party, in the start town); the world resets.</summary>
    Keep,
}

public sealed partial class GameSession
{
    /// <summary>
    /// 16-reset-game.md section 3, Keep (I–III): <paramref name="save"/>'s roster becomes this game's roster slot for slot,
    /// everyone in the start town. No gold is lost: with the save's treasury on, the treasury comes over as it is (balance
    /// and ledger) and every party's trip gold joins it; else each party's trip gold goes to its members
    /// (<see cref="KeptRoster"/>). Runs on a game just started (<see cref="StartNewGame"/> under the save's rules); the
    /// save is not changed.
    /// </summary>
    public void AdoptResetRoster(SessionSnapshot save)
    {
        ArgumentNullException.ThrowIfNull(save);
        if (save.Game != Game)
            throw new ArgumentException($"The save is {save.Game.Prefix()}, this game is {Game.Prefix()}.", nameof(save));
        if (TreasuryOn)
        {
            Treasury = Treasury.From(save.Treasury);
            Treasury.Add(PartiesIn(save).Sum(TripGoldOf), TreasuryEntryKind.Trip);
            BindTreasury();
        }
        var roster = KeptRoster(save, TreasuryOn, Party.BankGoldCap);
        ReplaceRoster([.. roster], roster);
        foreach (var c in Roster.Occupied)
            c.CurrentTown = Campaign.StartTownId;
    }

    /// <summary>
    /// The roster a Keep reset carries over, as clones. Each party of the save (the active one and D-069's parked ones)
    /// settles with its own members, or with the whole roster when it has none: the pending XP pool (paid on town entry)
    /// and, unless <paramref name="treasuryTakesGold"/>, the trip gold (purse + sack gold) into their bank accounts. Both
    /// to the last point and coin (<see cref="ExactShares"/>); only gold that no taker's account may hold
    /// (<paramref name="bankGoldCap"/>) is lost.
    /// </summary>
    private static IReadOnlyList<Character?> KeptRoster(SessionSnapshot save, bool treasuryTakesGold, long bankGoldCap)
    {
        var roster = save.RosterSlots.Select(c => c?.Clone()).ToArray();
        foreach (var party in PartiesIn(save))
        {
            var takers = Takers(party, roster);
            if (!treasuryTakesGold)
                ExactShares.Give(TripGoldOf(party), takers.Count, (i, gold) => takers[i].AddBankGold(gold, bankGoldCap));
            ExactShares.Give(Math.Max(0, party.Sack?.Experience ?? 0), takers.Count, (i, xp) =>
            {
                takers[i].Experience += xp;
                return 0;
            });
        }
        return roster;
    }

    /// <summary>The active party, then the parked ones (D-069), each with its own purse, sack and pending XP.</summary>
    private static IEnumerable<SessionSnapshot> PartiesIn(SessionSnapshot save) => save.OtherParties.Prepend(save);

    private static long TripGoldOf(SessionSnapshot party) => Math.Max(0, party.PartyGold) + Math.Max(0, party.Sack?.Gold ?? 0);

    /// <summary>Who takes a party's trip gold and XP: its members, or with none every roster character.</summary>
    private static List<Character> Takers(SessionSnapshot party, Character?[] roster)
    {
        var members = party.PartySlotIndices.Where(i => i >= 0 && i < roster.Length && roster[i] is not null)
            .Select(i => roster[i]!).ToList();
        return members.Count > 0 ? members : [.. roster.OfType<Character>()];
    }

    /// <summary>
    /// DOS I's Reset (OV1 <c>0x4885</c> → <c>0x4914</c>, <c>save-file-format.md</c> "Other writers"): every region but OUT1 /
    /// OUT5 is fogged again and its spent fixed fights (x8) armed again (x7). A no-op on pristine DOS data. Only for regions
    /// with fog (I / II's 26×20 maps); the caller decides whether the data are DOS's (not the Amiga's own grids).
    /// </summary>
    public void ApplyDosResetFog()
    {
        foreach (var region in _overworld.Regions)
        {
            if (!region.HasFog || DosResetSkips.Contains(region.FileName))
                continue;
            DosResetCells(region.Tiles);
        }
    }

    /// <summary>The regions <c>0x4885</c> leaves alone: blocks 0 / 4 of <c>0x4ca8</c>'s read order.</summary>
    private static readonly HashSet<string> DosResetSkips = new(StringComparer.OrdinalIgnoreCase) { "OUT1.DAT", "OUT5.DAT" };

    /// <summary><c>0x4914</c>'s rule on one region's cells: unfog, x8 → x7, fog.</summary>
    public static void DosResetCells(byte[] tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        for (var i = 0; i < tiles.Length; i++)
        {
            var b = (int)tiles[i];
            if (b >= OverworldRegion.FogOffset)
                b -= OverworldRegion.FogOffset;
            if (b % 10 == 8)
                b--;
            tiles[i] = (byte)(b + OverworldRegion.FogOffset);
        }
    }
}

/// <summary>Splits an amount evenly with nothing dropped (Keep of <c>16-reset-game.md</c> section 3).</summary>
public static class ExactShares
{
    /// <summary>
    /// Gives <paramref name="amount"/> to <paramref name="takers"/> takers: even shares, the odd ones to the first takers.
    /// <paramref name="give"/>(taker, share) returns what that taker could not hold, which goes to those who still can.
    /// Returns what nobody could hold.
    /// </summary>
    public static long Give(long amount, int takers, Func<int, long, long> give)
    {
        ArgumentNullException.ThrowIfNull(give);
        var open = Enumerable.Range(0, takers).ToList();
        while (amount > 0 && open.Count > 0)
        {
            var (each, odd) = (amount / open.Count, amount % open.Count);
            amount = 0;
            var next = new List<int>();
            for (var i = 0; i < open.Count; i++)
            {
                var back = give(open[i], each + (i < odd ? 1 : 0));
                amount += back;
                if (back == 0)
                    next.Add(open[i]);
            }
            open = next;
        }
        return amount;
    }
}
