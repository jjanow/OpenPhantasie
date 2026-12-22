using System.Globalization;
using System.Text.Json;
using OpenPhantasie.Core;

namespace OpenPhantasie.Data;

/// <summary>
/// Reads <c>GameData/shared/bows.json</c>: the bows of the cross-game module <c>p3.bows</c> for I and II (<see cref="BowTables"/>,
/// <c>docs/plan/17-cross-game-modules.md</c> section 5). Every game's creation tables carry it to the session.
/// </summary>
public static class SharedBowsLoader
{
    public const string FileName = "bows.json";

    private static readonly Lazy<BowTables?> ShippedTables = new(() =>
    {
        var path = Path.Combine(GameDataRepository.SharedDataPath, FileName);
        return File.Exists(path) ? Load(path) : null;
    });

    /// <summary>The shipped tables (read once), or null when the file is missing.</summary>
    public static BowTables? Shipped => ShippedTables.Value;

    /// <summary>The bows as item rows, for the screens that look items up in the data; empty when the file is missing.</summary>
    public static IReadOnlyDictionary<int, ItemDefinition> Items => ShippedItems.Value;

    private static readonly Lazy<IReadOnlyDictionary<int, ItemDefinition>> ShippedItems = new(() =>
        (Shipped?.Bows ?? []).ToDictionary(b => BowItems.IdOf(b.Points), b => new ItemDefinition(
            BowItems.IdOf(b.Points), b.Name, b.ValueFactor, "bow", b.Points, b.Requirement, "str_plus_dex")));

    public static BowTables Load(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        static int Int(JsonElement e, string name) => e.GetProperty(name).GetInt32();
        var share = root.GetProperty("loot_share");
        return new BowTables(
            [.. root.GetProperty("bows").EnumerateArray().Select(b => new BowDefinition(
                Int(b, "points"), b.GetProperty("name").GetString() ?? "", Int(b, "requirement"), Int(b, "value_factor")))],
            Int(root, "shop_max_points"),
            Int(root, "loot_max_points"),
            (Int(share, "bows"), Int(share, "of")),
            [.. root.GetProperty("finds").EnumerateArray().Select(f => new BowFind(
                Enum.GetValues<GameId>().First(g => g.Prefix() == f.GetProperty("game").GetString()),
                Int(f, "level"),
                byte.Parse(f.GetProperty("event").GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                Int(f, "beside_item"),
                Int(f, "bow_points")))]).Validate();
    }
}
