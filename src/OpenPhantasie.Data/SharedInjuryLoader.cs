using System.Text.Json;
using OpenPhantasie.Core;

namespace OpenPhantasie.Data;

/// <summary>
/// Reads <c>GameData/shared/injury.json</c>: III's hit-location odds and I's / II's tall and limbless monsters for the
/// cross-game module <c>p3.body-part-injury</c> (<see cref="InjuryTables"/>, <c>docs/plan/17-cross-game-modules.md</c>
/// section 3). Every game's creation tables carry it to the session.
/// </summary>
public static class SharedInjuryLoader
{
    public const string FileName = "injury.json";

    private static readonly Lazy<InjuryTables?> ShippedTables = new(() =>
    {
        var path = Path.Combine(GameDataRepository.SharedDataPath, FileName);
        return File.Exists(path) ? Load(path) : null;
    });

    /// <summary>The shipped tables (read once), or null when the file is missing.</summary>
    public static InjuryTables? Shipped => ShippedTables.Value;

    public static InjuryTables Load(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        static int[] Ints(JsonElement e) => e.EnumerateArray().Select(v => v.GetInt32()).ToArray();
        var rows = root.GetProperty("hit_location_rows").EnumerateArray().Select(r => (IReadOnlyList<int>)Ints(r)).ToList();
        var monsters = new Dictionary<GameId, InjuryMonsters>();
        foreach (var p in root.GetProperty("monsters").EnumerateObject())
        {
            var game = Enum.GetValues<GameId>().FirstOrDefault(g => g.Prefix() == p.Name);
            if (game == default)
                throw new InvalidDataException($"{FileName}: monsters names no game '{p.Name}'.");
            monsters[game] = new InjuryMonsters(
                Ints(p.Value.GetProperty("tall")).ToHashSet(), Ints(p.Value.GetProperty("limbless")).ToHashSet());
        }
        return new InjuryTables(new P3HitLocationTable(rows).Validate(), monsters);
    }
}
