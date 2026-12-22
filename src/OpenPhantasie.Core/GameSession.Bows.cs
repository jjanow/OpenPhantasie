namespace OpenPhantasie.Core;

/// <summary>
/// III's bows in I and II (<c>p3.bows</c>, <see cref="P3BowsModule"/>, <c>docs/plan/17-cross-game-modules.md</c> section 5):
/// the session's item catalog and worn slots, everyone's Fire Bow skill, and the bows lying in the dungeons.
/// </summary>
public sealed partial class GameSession
{
    private readonly HashSet<int> _takenBowFinds = [];

    /// <summary>The points of the dungeon bows (<see cref="BowTables.Finds"/>) already taken in this save, by any party.</summary>
    public IReadOnlyCollection<int> TakenBowFinds => _takenBowFinds;

    /// <summary>The catalog and the slots follow the modules: with the bows off both are the game's own objects.</summary>
    private void BindBows()
    {
        var bows = _featureModules.Bows;
        _items = bows is null || _creation.Bows is null ? _gameItems : new BowCatalog(_gameItems, _creation.Bows);
        _equipment = bows is null ? Rules.Equipment : Rules.Equipment.WithBows();
    }

    /// <summary>
    /// Characters who came from elsewhere (a transfer, an original save, a save from before the skill was set) get the start
    /// value of Fire Bow. Nothing with the module off.
    /// </summary>
    private void SetBowSkills()
    {
        if (FeatureModules.Bows is null)
            return;
        foreach (var member in Roster.Occupied)
            P3BowsModule.EnsureSkill(member);
    }

    /// <summary>A character transferred in keeps a bow only if this save has bows.</summary>
    private void AdmitBowOf(Character transferred)
    {
        if (FeatureModules.Bows is not null)
            return;
        BowItems.Strip(transferred);
        transferred.FireBow = 0;
    }

    /// <summary>
    /// A dungeon script has just offered <paramref name="itemId"/> at the event the party stands on: the bow lying beside it
    /// is asked about next, unless this save has taken it. The game's own find is not touched.
    /// </summary>
    internal void OfferBowBeside(int itemId, byte feature)
    {
        if (FeatureModules.Bows is { } bows && Dungeon is { } dungeon
            && bows.Tables.FindAt(Game, dungeon.LevelId, feature, itemId) is { } find
            && !_takenBowFinds.Contains(find.BowPoints))
            AddPendingTreasure(BowItems.IdOf(find.BowPoints), null);
    }

    /// <summary>A bow was kept: a dungeon bow is not found again. One left behind, or lost to a full sack, still lies there.</summary>
    private void NoteBowKept(int itemId)
    {
        if (BowItems.IsBow(itemId) && FeatureModules.Bows is { } bows
            && bows.Tables.Finds.Any(f => f.Game == Game && BowItems.IdOf(f.BowPoints) == itemId))
            _takenBowFinds.Add(BowItems.PointsOf(itemId));
    }
}
