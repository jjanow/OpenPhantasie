namespace OpenPhantasie.Core;

/// <summary>
/// What a game's world looks like to the shared loop (Phase 09 T1): towns, the picker's list and the few items, monsters
/// and levels with a rule of their own. Each game ships its own in the <c>world</c> block of
/// <c>GameData/&lt;game&gt;/rules.json</c> (<see cref="RulesProfile.World"/>); its campaign is built from them. The static
/// ones are the same values for code paths built without game data; a test pins them to the files.
/// </summary>
public sealed record WorldFacts
{
    /// <summary>The town a new game starts in and the party wakes up in after a defeat or an ending.</summary>
    public required int HomeTown { get; init; }

    /// <summary>The towns a TRANSPORTATION cast lists, in picker order.</summary>
    public required IReadOnlyList<int> TransportTowns { get; init; }

    /// <summary>Listed towns the picker prints without a name (I: OLYMPIA).</summary>
    public IReadOnlyList<int> UnnamedTransportTowns { get; init; } = [];

    /// <summary>Town tile args that name another town than their own number (I: 99 = OLYMPIA).</summary>
    public IReadOnlyDictionary<int, int> TownAliases { get; init; } = new Dictionary<int, int>();

    /// <summary>The last region with the ocean round it: a blocked step past it is the River Styx.</summary>
    public required int LastOceanRegion { get; init; }

    /// <summary>Items that drop only on one dungeon level (item → level; I: SCROLL 17 in the Fortress of the Black Knights).</summary>
    public IReadOnlyDictionary<int, int> ItemLevels { get; init; } = new Dictionary<int, int>();

    /// <summary>Monsters (0-based) whose dungeon fight drops no item treasure (I: the BLACK LORD).</summary>
    public IReadOnlyList<int> NoTreasureMonsters { get; init; } = [];

    /// <summary>The dungeon level whose fights use the Black Knight size factor, or null.</summary>
    public int? BlackKnightLevel { get; init; }

    public bool MayDrop(int itemId, int? dungeonLevelId) =>
        !ItemLevels.TryGetValue(itemId, out var level) || dungeonLevelId == level;

    /// <summary>By value, the lists and tables too.</summary>
    public bool Equals(WorldFacts? other) => other is not null && HomeTown == other.HomeTown
        && LastOceanRegion == other.LastOceanRegion && BlackKnightLevel == other.BlackKnightLevel
        && TransportTowns.SequenceEqual(other.TransportTowns) && UnnamedTransportTowns.SequenceEqual(other.UnnamedTransportTowns)
        && NoTreasureMonsters.SequenceEqual(other.NoTreasureMonsters)
        && TownAliases.OrderBy(p => p.Key).SequenceEqual(other.TownAliases.OrderBy(p => p.Key))
        && ItemLevels.OrderBy(p => p.Key).SequenceEqual(other.ItemLevels.OrderBy(p => p.Key));

    public override int GetHashCode() => HashCode.Combine(HomeTown, LastOceanRegion, BlackKnightLevel, TransportTowns.Count);

    /// <summary>Throws <see cref="ArgumentException"/> when a value is out of range.</summary>
    public WorldFacts Validate()
    {
        if (HomeTown <= 0) throw new ArgumentException("world: the home town must be positive.");
        if (TransportTowns is not { Count: > 0 } || TransportTowns.Any(t => t <= 0) || TransportTowns.Distinct().Count() != TransportTowns.Count)
            throw new ArgumentException("world: the transport towns must be positive and listed once.");
        if (UnnamedTransportTowns.Except(TransportTowns).Any())
            throw new ArgumentException("world: an unnamed transport town is not in the list.");
        if (TownAliases.Values.Any(t => t <= 0)) throw new ArgumentException("world: a town alias names no town.");
        if (LastOceanRegion < 0) throw new ArgumentException("world: the last ocean region must not be negative.");
        return this;
    }

    public static WorldFacts PhantasieI { get; } = new()
    {
        HomeTown = Phantasie1Campaign.HomeTownId,
        TransportTowns = Enumerable.Range(1, Phantasie1Campaign.TransportTownCount).ToArray(),
        UnnamedTransportTowns = [Phantasie1Campaign.OlympiaTownId],
        TownAliases = new Dictionary<int, int> { [Phantasie1Campaign.OlympiaFeatureArg] = Phantasie1Campaign.OlympiaTownId },
        LastOceanRegion = Phantasie1Campaign.LastSurfaceRegion,
        ItemLevels = new Dictionary<int, int> { [Phantasie1Campaign.WinScrollId] = Phantasie1Campaign.BlackKnightFortressLevel },
        NoTreasureMonsters = [Phantasie1Campaign.BlackLordId],
        BlackKnightLevel = Phantasie1Campaign.BlackKnightFortressLevel,
    };

    public static WorldFacts PhantasieII { get; } = new()
    {
        HomeTown = Phantasie2Campaign.HomeTownId,
        TransportTowns = Enumerable.Range(1, Phantasie2Campaign.ReachableTownCount).ToArray(),
        LastOceanRegion = Phantasie2Campaign.LastSurfaceRegion,
    };

    public static WorldFacts PhantasieIII { get; } = new()
    {
        HomeTown = Phantasie3Campaign.HomeTownId,
        TransportTowns = Enumerable.Range(1, Phantasie3Campaign.ScandorTownCount).ToArray(),
        LastOceanRegion = Phantasie3Campaign.Scandor,
    };
}
