using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>
/// The outdoor view as P4.X shows it (XEiJ s231; the pack's <c>outdoor_view</c>): a titled window with the plane's name round
/// the map (<c>_ot_open</c>) and the white message window under it (<c>_oscroll</c>). The two stand closer together than the
/// original's, whose screen has more rows. A message of more lines than the window's two makes it taller, upward over the
/// close-up's grey; one that still does not fit goes to the text column as before.
/// </summary>
public sealed partial class P4DungeonScreen
{
    private static bool IsOutdoorScene(string? scene) => scene is OutdoorCloseUp or OutdoorOverview;

    /// <summary>The wrapped lines of <paramref name="text"/> in the message window, or null when they need more than it can take.</summary>
    public static List<string>? OutdoorMessageRows(OutdoorViewWindow view, IReadOnlyList<string> text, bool overview, Func<string, int> width)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(text);
        var m = view.Message;
        var pieces = text.Where(l => l.Length > 0).Select((l, i) => ((int?)0, (int?)(i * m.Line), l, 0, 0, 0));
        var rows = FlowText(pieces, 0, 0, m.TextWidth, m.Line, (t, _, _) => width(t)).Select(r => r.Text).ToList();
        return rows.Count * m.Line <= OutdoorMessageRoom(view, overview) ? rows : null;
    }

    /// <summary>The message window's greatest height: its own, and in the close-up the grey under the map and the gap.</summary>
    private static int OutdoorMessageRoom(OutdoorViewWindow view, bool overview) =>
        view.Message.Height + (overview ? 0 : view.Height - view.MapAt[1] - CloseUpSize - NoYesFrame - 2);

    /// <summary>The close-up's picture: 26 squares of 8 pack pixels.</summary>
    private const int CloseUpSize = 208;

    /// <summary>The lines in the message window now; null while they are in the text column.</summary>
    private List<string>? OutdoorMessage => Assets?.Pack?.OutdoorView is { } view && Game.LoopBuilt && IsOutdoorScene(SceneName)
        ? OutdoorMessageRows(view, MenuOpen ? [] : O.Box, O.MapOverview, t => PackWidth(t, 1f / Assets.PackPixelsPerLayoutPixel)) : null;

    private bool DrawOutdoorWindow(SpriteBatch batch, Texture2D pixel, OutdoorViewWindow view, LoadedScene scene,
        IEnumerable<(Rectangle Box, Color Color)> marks)
    {
        var (w, h) = TitledArea(view.Width, view.Height);
        var total = h + view.Gap + view.Message.Height + 3;
        return DrawBeside(batch, pixel, w, total, (origin, k) =>
        {
            DrawTitledFrame(batch, pixel, origin, view.Width + 2, view.Height, PanelText(view.TitleOf(O.Map), ""), k);
            var at = origin + new Vector2(1, PanelTitleRows) * k;
            batch.Draw(pixel, at, null, Pal(14, Color.LightGray), 0f, Vector2.Zero, new Vector2(view.Width * k, view.Height * k),
                SpriteEffects.None, 0f);
            var map = at;
            if (!O.MapOverview)
            {
                DrawSunken(batch, pixel, at, new PanelRect(view.MapAt[0], view.MapAt[1], scene.Width, scene.Height), k);
                map += new Vector2(view.MapAt[0], view.MapAt[1]) * k;
            }
            DrawSceneAt(batch, pixel, scene, marks, map, k);
            var rows = OutdoorMessage ?? [];
            var height = Math.Max(view.Message.Height, rows.Count * view.Message.Line);
            var bottom = h + view.Gap + 1 + view.Message.Height;
            WhiteWindow(batch, pixel, origin, k, 1, bottom - height, view.Width, height, Pal(0, Color.Black), Pal(15, Color.White));
            for (var i = 0; i < rows.Count; i++)
                PackText(batch, pixel, origin + new Vector2(1 + view.Message.TextX, bottom - height + i * view.Message.Line) * k,
                    rows[i], Pal(0, Color.Black), k);
        }, 0, (int)Math.Floor(total / Assets!.PackPixelsPerLayoutPixel));
    }
}
