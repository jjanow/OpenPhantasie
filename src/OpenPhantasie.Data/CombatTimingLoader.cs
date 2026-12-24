using System.Text.Json;
using OpenPhantasie.Core;

namespace OpenPhantasie.Data;

/// <summary>Loads a pack's <c>combat_timing</c> (combat.md section 16.11) into Core's <see cref="P4CombatTiming"/>.</summary>
internal static class CombatTimingLoader
{
    internal static P4CombatTiming FromDto(IReadOnlyDictionary<string, JsonElement> dto, string manifestPath)
    {
        double Ms(string name) => dto.TryGetValue(name, out var v) && v.ValueKind == JsonValueKind.Number && v.GetDouble() >= 0
            ? v.GetDouble() : throw new InvalidDataException($"{manifestPath}: bad combat_timing ({name}).");
        // An import made before recipe 4 has no orders_*, one before recipe 5 no options_*: those steps take no time.
        double Newer(string name) => dto.ContainsKey(name) ? Ms(name) : 0;
        return new P4CombatTiming(Ms("draw"), Ms("pose_hold"), Ms("turn"), Ms("step_gap"), Ms("flight_cell"), Ms("wave_cell"),
            Ms("flash"), Ms("say_draw"), Ms("message_open"), Ms("message_close"), Ms("wait_per_speed"), Ms("damage_lead"),
            Ms("round_start"), Newer("orders_list"), Newer("orders_member"),
            Newer("orders_end"), Newer("options_draw"), Newer("options_member"));
    }
}
