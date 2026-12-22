using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace OpenPhantasie.Client;

public static partial class UiOverlays
{
    /// <summary>
    /// s156: one of I DOS's map pages at DOS's places (<see cref="P1DosPageLayout"/>): the cells black, a band's 2-px white
    /// rules in its top row's lines 1–2 and its bottom row's lines 5–6 across the screen, or a report window's frame inset the
    /// same way in its edge cells (DOSBox-X: the wall band s154, the gate text s156, the swim / inn windows s43 / s45); each
    /// character in its own 8-px cell, in the remaster's font (DOS's CGA font is not drawn), white.
    /// </summary>
    public static void DrawP1DosPage(SpriteBatch batch, Texture2D pixel, P1DosPageLayout layout, IFontSource? font = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        const int cell = 8;
        int x0 = layout.Left * cell, x1 = (layout.Right + 1) * cell, y0 = layout.Top * cell, y1 = (layout.Bottom + 1) * cell;
        Fill(batch, pixel, new Rectangle(x0, y0, x1 - x0, y1 - y0), Color.Black);
        if (layout.Framed)
        {
            int left = x0 + 1, right = layout.Right * cell + 5, top = y0 + 1, bottom = layout.Bottom * cell + 5;
            Fill(batch, pixel, new Rectangle(left, top, right + 2 - left, 2), Color.White);
            Fill(batch, pixel, new Rectangle(left, bottom, right + 2 - left, 2), Color.White);
            Fill(batch, pixel, new Rectangle(left, top, 2, bottom + 2 - top), Color.White);
            Fill(batch, pixel, new Rectangle(right, top, 2, bottom + 2 - top), Color.White);
        }
        else
        {
            Fill(batch, pixel, new Rectangle(x0, y0 + 1, x1 - x0, 2), Color.White);
            Fill(batch, pixel, new Rectangle(x0, layout.Bottom * cell + 5, x1 - x0, 2), Color.White);
        }
        foreach (var text in layout.Texts)
            DrawDosCells(batch, pixel, text.Column, text.Row, text.Text, font, Color.White);
        Hits?.Clear(); // a key or a click turns the page
    }

    /// <summary>s231: a line on DOS's grid with its row cleared first (<c>0xb9d1(0, row, 39, row)</c>), white.</summary>
    public static void DrawP1DosRow(SpriteBatch batch, Texture2D pixel, int column, int row, string line, IFontSource? font = null)
    {
        Fill(batch, pixel, new Rectangle(0, row * 8, 320, 8), Color.Black);
        DrawDosCells(batch, pixel, column, row, line, font, Color.White);
    }

    /// <summary>
    /// s231: a line as OV1 <c>0x24c</c> prints it: row 24 cleared, the text centred on DOS's 40 columns
    /// (<see cref="P1DosDefeatScene.CentredRows"/>; a line longer than a row takes rows upward, nothing is cut).
    /// </summary>
    public static void DrawP1DosCentredLine(SpriteBatch batch, Texture2D pixel, string line, Color ink, IFontSource? font)
    {
        foreach (var (column, row, text) in P1DosDefeatScene.CentredRows(line))
        {
            Fill(batch, pixel, new Rectangle(0, row * 8, 320, 8), Color.Black);
            DrawDosCells(batch, pixel, column, row, text, font, ink);
        }
    }

    /// <summary>A character a cell, in the game's own 8 × 8 font (<see cref="DosScreens.Font"/>), or the current one centred in it.</summary>
    private static void DrawDosCells(SpriteBatch batch, Texture2D pixel, int column, int row, string text, IFontSource? font, Color ink)
    {
        const int cell = 8;
        using var scope = PixelFont.With(font);
        var i = 0;
        foreach (var r in text.EnumerateRunes())
        {
            var x = (column + i++) * cell;
            if (r.Value != ' ')
                PixelFont.Draw(batch, pixel, x + (cell - PixelFont.Font.Glyph(r.Value).Advance + 1) / 2, row * cell, r.ToString(), ink);
        }
    }
}
