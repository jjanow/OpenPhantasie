using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

public static partial class UiOverlays
{
    private const int HandOutPitch = 8, HandOutLeft = 26;

    /// <summary>The panel of <see cref="DrawHandOut"/> for <paramref name="members"/> characters: DOS's 8-pixel rows, whole between the bars.</summary>
    public static Rectangle HandOutPanel(int members)
    {
        var height = DistributeDialog.OriginalLines(members) * HandOutPitch + 12;
        return new Rectangle(8, Math.Max(ContentTop, (ContentTop + ContentBottom - height) / 2), 304, height);
    }

    /// <summary>
    /// DOS III's item hand-out (<see cref="DistributeDialog.OriginalRows"/>) in a panel: DOS's rows and columns, the menu
    /// row in reverse as DOS lights it. Hovering a row moves the cursor to it, a click gives (or sells).
    /// </summary>
    public static void DrawHandOut(SpriteBatch batch, Texture2D pixel, DistributeDialog dialog, GameSession session, GameDataRepository data)
    {
        var panel = HandOutPanel(session.Party.Members.Count);
        DrawPanel(batch, pixel, panel, ModalBg, PanelEdge);
        Hits?.Add(new HitRegion(ModalArea, new BackdropTag()));
        var members = session.Party.Members.Count;
        int Place(int menu) => menu == 0 ? members : menu - 2;
        foreach (var row in dialog.OriginalRows(session, data))
        {
            var y = panel.Y + 7 + row.Line * HandOutPitch;
            var lit = row.Menu == dialog.Cursor;
            if (row.Menu is int menu)
            {
                var bar = new Rectangle(panel.X + 4, y - 1, panel.Width - 8, HandOutPitch);
                if (lit)
                    Fill(batch, pixel, bar, Color.Yellow);
                HitCursorRow(bar, Place(dialog.Cursor), Place(menu), Keys.Up, Keys.Down);
            }
            foreach (var run in row.Runs)
                PixelFont.Draw(batch, pixel, HandOutLeft + run.Column * PixelFont.Advance, y, run.Text, lit ? Color.Black : run.Ink switch
                {
                    DistributeDialog.Ink.Green => new Color(85, 255, 85),
                    DistributeDialog.Ink.Red => new Color(255, 85, 85),
                    _ => Color.Yellow,
                });
        }
        if (Hits is { } hits)
            hits.Wheel = (Keys.Up, Keys.Down);
    }
}
