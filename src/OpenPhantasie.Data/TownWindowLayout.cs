using System.Text.Json.Serialization;

namespace OpenPhantasie.Data;

/// <summary>
/// s231: one of Phantasie I Amiga's town windows as stored (Amiga <c>FORMAT.md</c> "Requesters and holds, s231"; pack
/// <c>map_requesters.windows</c>): box, backfill, outlines, its fixed texts, the rows the game fills (each a z6font text place
/// and pen; <see cref="RowSize"/> is a picked row's gadget, one pixel up and left of its text) and its buttons. Stored pens on
/// the town palette, everything relative to the box.
/// </summary>
public sealed record TownWindowLayout(Box Box, int FillPen)
{
    public IReadOnlyList<RequesterOutline> Borders { get; init; } = [];

    /// <summary>The fixed texts, UI string ids.</summary>
    public IReadOnlyList<(int X, int Y, int Pen, string Text)> Texts { get; init; } = [];

    /// <summary>The filled rows (members, scores, items).</summary>
    public IReadOnlyList<(int X, int Y, int Pen)> Rows { get; init; } = [];

    /// <summary>The hand-out's item rows under its member rows, the current item first; empty elsewhere.</summary>
    public IReadOnlyList<(int X, int Y, int Pen)> Items { get; init; } = [];

    public (int W, int H) RowSize { get; init; }

    public IReadOnlyList<RequesterButton> Buttons { get; init; } = [];

    internal static TownWindowLayout FromDto(Dto dto, Func<string, InvalidDataException> bad)
    {
        if (Box.From(dto.Box) is not { } box || dto.Buttons is not { Count: > 0 } buttons
            || (dto.Rows ?? []).Concat(dto.Items ?? []).Any(r => r.At is not { Count: 2 })
            || (dto.Texts ?? []).Any(t => t.At is not { Count: 2 } || string.IsNullOrWhiteSpace(t.Text))
            || dto.RowSize is not null and not { Count: 2 })
            throw bad("windows: box, texts ({at, pen, text}), rows / items ({at, pen}), row_size [w, h] and buttons");
        return new TownWindowLayout(box, dto.FillPen)
        {
            Borders = RequesterButton.Outlines(dto.Borders, bad),
            Texts = [.. (dto.Texts ?? []).Select(t => (t.At![0], t.At[1], t.Pen, t.Text!))],
            Rows = [.. (dto.Rows ?? []).Select(r => (r.At![0], r.At[1], r.Pen))],
            Items = [.. (dto.Items ?? []).Select(r => (r.At![0], r.At[1], r.Pen))],
            RowSize = dto.RowSize is { } size ? (size[0], size[1]) : default,
            Buttons = [.. buttons.Select(b => RequesterButton.FromDto(b, bad))],
        };
    }

    internal sealed class Dto
    {
        public List<int>? Box { get; set; }
        [JsonPropertyName("fill_pen")] public int FillPen { get; set; }
        public List<RequesterButton.OutlineDto>? Borders { get; set; }
        public List<TextDto>? Texts { get; set; }
        public List<SheetPage.RowDto>? Rows { get; set; }
        public List<SheetPage.RowDto>? Items { get; set; }
        [JsonPropertyName("row_size")] public List<int>? RowSize { get; set; }
        public List<RequesterButton.ButtonDto>? Buttons { get; set; }
    }

    internal sealed class TextDto
    {
        public List<int>? At { get; set; }
        public int Pen { get; set; }
        public string? Text { get; set; }
    }
}
