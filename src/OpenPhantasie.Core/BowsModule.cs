namespace OpenPhantasie.Core;

/// <summary>One bow of <c>GameData/shared/bows.json</c>. Its item id is <see cref="BowItems.IdOf"/> of <paramref name="Points"/>.</summary>
/// <param name="Points">III's point value, 1–20.</param>
/// <param name="Name">The remaster's own name.</param>
/// <param name="Requirement">III's requirement on STR + DEX, 0–38.</param>
/// <param name="ValueFactor">The value factor of I's / II's weapon with the same points.</param>
public sealed record BowDefinition(int Points, string Name, int Requirement, int ValueFactor);

/// <summary>
/// A bow lying beside an item a dungeon script hands out: the event (<paramref name="Feature"/>, <c>0xdd</c>…) of dungeon
/// <paramref name="LevelId"/> whose op 6 gives <paramref name="BesideItemId"/>.
/// </summary>
public sealed record BowFind(GameId Game, int LevelId, byte Feature, int BesideItemId, int BowPoints);

/// <summary>The data of <see cref="P3BowsModule"/> (<c>GameData/shared/bows.json</c>).</summary>
/// <param name="ShopMaxPoints">The best bow an Armory ever stocks.</param>
/// <param name="LootMaxPoints">The best bow a monster ever leaves.</param>
/// <param name="LootShare">How many (first) of how many (second) weapons in III's monster treasure lists are bows.</param>
public sealed record BowTables(
    IReadOnlyList<BowDefinition> Bows,
    int ShopMaxPoints,
    int LootMaxPoints,
    (int Bows, int Of) LootShare,
    IReadOnlyList<BowFind> Finds)
{
    /// <summary>The bow lying beside <paramref name="itemId"/> at this event, or null.</summary>
    public BowFind? FindAt(GameId game, int levelId, byte feature, int itemId) =>
        Finds.FirstOrDefault(f => f.Game == game && f.LevelId == levelId && f.Feature == feature && f.BesideItemId == itemId);

    /// <summary>Throws <see cref="ArgumentException"/> when the rows don't fit <see cref="BowItems"/>' ids and III's formulas.</summary>
    public BowTables Validate()
    {
        if (Bows.Count != BowItems.Count)
            throw new ArgumentException($"bows: expected {BowItems.Count} rows, got {Bows.Count}.");
        for (var i = 0; i < Bows.Count; i++)
        {
            var b = Bows[i];
            var (points, need, _) = ItemRules.CombatGate(BowItems.IdOf(i + 1));
            if (b.Points != points || b.Requirement != need)
                throw new ArgumentException($"bows: row {i} must be {points} points for {need} STR + DEX.");
            if (string.IsNullOrWhiteSpace(b.Name) || b.ValueFactor < 1)
                throw new ArgumentException($"bows: row {i} needs a name and a value.");
        }
        if (ShopMaxPoints is < 1 or > BowItems.Count || LootMaxPoints is < 1 or > BowItems.Count)
            throw new ArgumentException("bows: the shop and loot limits must be 1–20 points.");
        if (LootShare.Bows < 0 || LootShare.Of < 1 || LootShare.Bows > LootShare.Of)
            throw new ArgumentException("bows: the loot share must be a fraction.");
        if (Finds.Any(f => f.BowPoints is < 1 or > BowItems.Count))
            throw new ArgumentException("bows: a find names no bow.");
        if (Finds.Any(f => f.BowPoints <= Math.Max(ShopMaxPoints, LootMaxPoints)))
            throw new ArgumentException("bows: a dungeon bow must be better than any bow sold or left by monsters.");
        return this;
    }
}

/// <summary>
/// The item ids of the bows in Phantasie I and II: 201–220, id = 200 + points. III's own ids (41–60) are melee weapons there,
/// so the bows sit above the games' 181 items and below the byte limit. No item count includes them.
/// </summary>
public static class BowItems
{
    public const int Count = 20;
    private const int Base = 200;

    public static bool IsBow(int itemId) => itemId is > Base and <= Base + Count;

    public static int IdOf(int points)
    {
        if (points is < 1 or > Count) throw new ArgumentOutOfRangeException(nameof(points));
        return Base + points;
    }

    /// <summary>The points of bow <paramref name="itemId"/>; 0 for anything else.</summary>
    public static int PointsOf(int itemId) => IsBow(itemId) ? itemId - Base : 0;

    /// <summary>Drop every bow <paramref name="member"/> has, worn and carried (a save that can't hold one). Returns how many went.</summary>
    public static int Strip(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        var gone = 0;
        for (var i = 0; i < member.InventoryItemIds.Count; i++)
            if (IsBow(member.InventoryItemIds[i]))
            {
                CarriedItems.ClearSlot(member, i);
                gone++;
            }
        if (IsBow(member.WornBow))
            member.WornBow = 0;
        return gone;
    }
}

/// <summary>A game's item catalog with the bows added while the module is on. <see cref="Count"/> stays the game's own.</summary>
public sealed class BowCatalog : IItemCatalog
{
    private readonly IItemCatalog _game;
    private readonly Dictionary<int, ItemCatalogEntry> _bows;

    public BowCatalog(IItemCatalog game, BowTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        _game = game ?? throw new ArgumentNullException(nameof(game));
        _bows = tables.Bows.ToDictionary(b => BowItems.IdOf(b.Points), b => new ItemCatalogEntry
        {
            Id = BowItems.IdOf(b.Points),
            Name = b.Name,
            ValueFactor = b.ValueFactor,
            Kind = "bow",
            Points = b.Points,
            Requirement = b.Requirement,
            StrCheck = "str_plus_dex",
        });
    }

    public int Count => _game.Count;

    public ItemCatalogEntry? Get(int itemId) => _bows.GetValueOrDefault(itemId) ?? _game.Get(itemId);
}

/// <summary>
/// Phantasie III's bows in Phantasie I and II (<see cref="FeatureModuleRegistry.Bows"/>, T5;
/// <c>docs/plan/17-cross-game-modules.md</c> section 5): the Fire Bow order at any rank, one shot, chance Fire Bow skill −
/// half the monster's defence, damage 1…(2 · points + 4), no rank term (III: "Being at the back does not affect spells or
/// bows"). Also the module's own parts outside a fight: the skill's growth, the Armories' bows and the bows monsters leave.
/// </summary>
public sealed class P3BowsModule(BowTables? tables = null) : ICombatActionModule
{
    private static readonly CombatChoice[] MenuOrder = [CombatChoice.FireBow];

    /// <summary>III's cap on every trained skill (<c>training.md</c> section 5).</summary>
    public const int SkillCap = 250;

    public FeatureModuleDescriptor Descriptor => FeatureModuleRegistry.Bows;

    public IReadOnlyList<CombatChoice> Choices => MenuOrder;

    public BowTables Tables => tables ?? throw new InvalidOperationException("p3.bows needs GameData/shared/bows.json.");

    // ---- The order -----------------------------------------------------------------------------------------------------

    public bool TryChoose(in CombatOrderRequest request, IRandomSource rng, out int packedAction)
    {
        packedAction = CombatAction.Cleared;
        if (request.Choice != CombatChoice.FireBow)
            return false;
        packedAction = CanFire(request.Member)
            ? CombatAction.FireBow(Math.Clamp(request.RankIndex, 0, CombatAction.MaxTossRank))
            : CombatAction.Thrust(0);
        return true;
    }

    /// <summary>
    /// III root <c>0xfc41</c>: a bow is worn, no arm or leg is Broken or Gone, and the member is not Down. Without the injury
    /// module nobody has a body, so only the bow counts.
    /// </summary>
    public static bool CanFire(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return member.WornBow != 0 && member.Status != CharacterStatus.Down
            && (member.BodyCondition is null || !P3BodyAreas.Of(member).BlocksBow);
    }

    /// <summary>The menu asks "which rank?" when the shot would be fired and there is a second rank.</summary>
    public bool? AsksRank(CombatEncounter encounter, int memberIndex, CombatChoice choice)
    {
        ArgumentNullException.ThrowIfNull(encounter);
        return choice == CombatChoice.FireBow ? CanFire(encounter.Party.Members[memberIndex])
            && encounter.Ranks.Count(r => !r.IsWiped) > 1 : null;
    }

    public bool TryResolve(
        CombatEncounter encounter, int memberIndex, int packedAction, IRandomSource rng, List<string> log)
    {
        ArgumentNullException.ThrowIfNull(encounter);
        if (!CombatAction.TryDecodeFireBow(packedAction, out var rankIndex))
            return false;
        if (CanFire(encounter.Party.Members[memberIndex]))
            CombatResolver.ResolveBowShot(encounter, memberIndex, rankIndex, rng, log);
        else // III tests again in the attack itself (root 0xc03b): hurt since the order was given
            CombatResolver.ResolvePartyMelee(encounter, memberIndex, CombatAction.Thrust(0), rng, log);
        return true;
    }

    /// <summary>The shot's chance in percent before the target's status: skill − half the monster's defence, at least 1.</summary>
    public static int Chance(int skill, int monsterDefense) => Math.Max(1, skill - monsterDefense / 2);

    /// <summary>The damage die: 1…(2 · points + 4).</summary>
    public static int DamageRange(int bowPoints) => 2 * bowPoints + 4;

    // ---- The skill -----------------------------------------------------------------------------------------------------

    /// <summary>III's seed (<see cref="P3Combat.FireBowSeed"/>) − 49: the skill of someone who never trained it.</summary>
    public static int StartValue(Character member) => Next(member, now: 0);

    /// <summary>
    /// The skill <paramref name="member"/> shoots with. A member without one yet (made or trained before it was set) has the
    /// start value.
    /// </summary>
    public static int SkillOf(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return member.FireBow > 0 ? member.FireBow : StartValue(member);
    }

    /// <summary>
    /// A level gained (or creation): III's training step <c>now / 2 + seed − 49</c>, with the seed of the new level. I and II
    /// have no skill picks, so it happens by itself, and like their own skills it never drops.
    /// </summary>
    public static void Grow(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        member.FireBow = Math.Max(member.FireBow, Next(member, member.FireBow));
    }

    /// <summary>Give <paramref name="member"/> the start value if there is none yet.</summary>
    public static void EnsureSkill(Character member) => member.FireBow = SkillOf(member);

    private static int Next(Character member, int now) =>
        Math.Clamp(now / 2 + P3Combat.FireBowSeed(member.Level, member.Stats, member.Class, member.Race) - 49, 1, SkillCap);

    // ---- Armories ------------------------------------------------------------------------------------------------------

    /// <summary>Stock wipes and restocks per arrival: I's 18 of 120 ids and 4 draws of 45, scaled to the bows an Armory may have.</summary>
    public const int RestockWipes = 2, RestockAdds = 2;

    /// <summary>
    /// A town's first bows: for every weapon it stocks, as many of the bow with the same points. Nothing when it has bow stock.
    /// </summary>
    public void OpenStock(TownState town)
    {
        ArgumentNullException.ThrowIfNull(town);
        if (town.BowStock is not null)
            return;
        town.BowStock = new int[BowItems.Count + 1];
        for (var id = 1; id < TownState.StockSlotCount; id++)
            if (ItemRules.IsWeapon(id) && ItemRules.CombatGate(id).Points is >= 1 and var p && p <= Tables.ShopMaxPoints)
                town.BowStock[p] = Math.Max(town.BowStock[p], town.GetStock(id));
    }

    /// <summary>
    /// The bow part of a town arrival, after <see cref="ArmoryRestock"/> and in its manner: bows vanish, then others come in,
    /// drawn up to the party's average level as I's restock list is. A town that never sells anything (I's PHANTASIA: a list
    /// of zeros) gets none.
    /// </summary>
    public void Restock(TownState town, int averagePartyLevel, IDosRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(town);
        ArgumentNullException.ThrowIfNull(rng);
        OpenStock(town);
        if (town.RestockItems.All(id => id == 0))
            return;
        for (var k = 0; k < RestockWipes; k++)
            town.SetStock(BowItems.IdOf(1 + rng.NextDosWord() * Tables.ShopMaxPoints / 0x8000), 0);
        for (var k = 0; k < RestockAdds; k++)
        {
            var i = averagePartyLevel > 0 ? rng.NextDosWord() / Math.Max(1, 0x7fff / averagePartyLevel) : 0;
            town.SetStock(BowItems.IdOf(Math.Min(Tables.ShopMaxPoints, 1 + i)), 1);
        }
    }

    // ---- Loot ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What monster treasure <paramref name="itemId"/> (after its shift roll) turns into: a melee weapon is the bow with the
    /// same points in <see cref="BowTables.LootShare"/> of the finds. Anything else, and a weapon better than
    /// <see cref="BowTables.LootMaxPoints"/>, stays as it is and draws no number.
    /// </summary>
    public int Loot(int itemId, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (!ItemRules.IsWeapon(itemId))
            return itemId;
        var points = Math.Max(1, ItemRules.CombatGate(itemId).Points); // the STICK has 0
        if (points > Tables.LootMaxPoints || rng.Next(0, Tables.LootShare.Of) >= Tables.LootShare.Bows)
            return itemId;
        return BowItems.IdOf(points);
    }
}
