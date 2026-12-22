using System.Text.Json.Nodes;

namespace OpenPhantasie.Importer.Pipelines.P1Dos;

/// <summary>
/// Phantasie I DOS's text font, the disk's <c>FONT</c> file (port of <c>tools/scripts/extract_dos_font.py</c>): 16 bytes a
/// character by ASCII code, 8 rows of 8 CGA 2-bit pixels, ink = colour 3.
/// </summary>
internal static class DosFont
{
    public const string Id = "dos-font-8x8";

    private const string Note = "Phantasie I DOS disk, FONT (opened by PHANTASI.COM): 16 bytes a character by ASCII code, " +
        "8 rows of 8 CGA 2-bit pixels, ink = colour 3; characters 0x20-0x7e; extracted by tools/scripts/extract_dos_font.py. " +
        "Fixed width: the pen moves 8.";

    public static JsonObject ToFontJson(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length < 127 * 16)
            throw Py.Bad($"FONT: expected at least {127 * 16} bytes, got {data.Length}");
        var glyphs = new JsonObject();
        for (var c = 0x20; c < 0x7F; c++)
        {
            var rows = new JsonArray();
            for (var y = 0; y < 8; y++)
            {
                var word = data[c * 16 + 2 * y] << 8 | data[c * 16 + 2 * y + 1];
                rows.Add((JsonNode)string.Concat(Enumerable.Range(0, 8).Select(x => (word >> (14 - 2 * x) & 3) != 0 ? '#' : '.')));
            }
            glyphs[((char)c).ToString()] = new JsonObject { ["rows"] = rows, ["advance"] = 8 };
        }
        return new JsonObject
        {
            ["_schema"] = "phantasie.font/v1",
            ["_note"] = Note,
            ["id"] = Id,
            ["height"] = 8,
            ["line_height"] = 8,
            ["space_advance"] = 8,
            ["fallback"] = "?",
            ["fold_to_upper"] = false,
            ["glyphs"] = glyphs,
        };
    }
}
