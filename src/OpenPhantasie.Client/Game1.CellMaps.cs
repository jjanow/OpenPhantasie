using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client;

/// <summary>
/// Maps drawn cell by cell from a pack with DOS's own patterns and no map layout (I's DOS CGA pack;
/// <c>reverse-engineering/dos/logic-specs/map-tile-graphics.md</c>): the overworld's <c>PAT</c> patterns by OV2 <c>0x54fa</c>'s
/// rule, the dungeon's 5×4 glyphs by <c>0x21df</c>'s.
/// </summary>
public partial class Game1
{
    // The original's full screens: the region's 26×20 cells of 12×10 from (0, 0) (0x54fa), the level's 33×38 glyphs from
    // column 72 (0x588a). DOS's glyph map starts at row 24; here at 14, so its 152 rows clear the message band.
    private const int CellMapLeft = 0;
    private const int CellMapTop = 0;
    private const int CellDungeonLeft = 72;
    private const int CellDungeonTextX = 242; // right of the map (72 + 165)

    /// <summary>The selection rule when <paramref name="assets"/>' pack is drawn cell by cell, else null.</summary>
    private MapTileManifest? CellMaps(AssetCatalog? assets) =>
        assets is { Maps: null, TileMaps: null } && _data?.MapTiles is { } rule && assets.GetOverworldPattern(0) is not null
            ? rule : null;

    /// <summary>F2's full-screen overworld is a cell map: it takes the whole screen, so the message band lies over it.</summary>
    private bool FullScreenCellMap(GameSession s) =>
        _settings.MapOnly && ViewMode(s) == GameMode.Overworld && CellMaps(_assets) is not null;

    /// <summary>
    /// The window of a cell map: the columns and rows from the top-left cell shown, centred on the party and stopped at the
    /// region's edges.
    /// </summary>
    public static (int X0, int Y0) CellWindow(int partyX, int partyY, int cols, int rows, int width, int height) =>
        (Math.Clamp(partyX - cols / 2, 0, width - cols), Math.Clamp(partyY - rows / 2, 0, height - rows));

    private void DrawCellOverworld(GameSession session, OverworldRegion region, MapTileManifest rule, AssetCatalog assets,
        Texture2D pixel, int left, int top, int cols, int rows)
    {
        var (cw, ch) = (rule.OverworldTileWidth, rule.OverworldTileHeight);
        var (px, py) = (session.Overworld.X, session.Overworld.Y);
        var (x0, y0) = CellWindow(px, py, cols, rows, region.GridWidth, region.GridHeight);
        HitMapView(left, top, cols, rows, cw, ch, x0, y0);
        for (var vy = 0; vy < rows; vy++)
        for (var vx = 0; vx < cols; vx++)
        {
            var (x, y) = (x0 + vx, y0 + vy);
            // DOS copies the party's pattern over its cell, which it also un-fogs (0x53c5); fog is black (0x54fa).
            var pattern = x == px && y == py ? rule.PartyPattern : rule.OverworldPattern(region.GetRaw(x, y), region.RegionId);
            var cell = new Rectangle(left + vx * cw, top + vy * ch, cw, ch);
            if (pattern is { } p && assets.GetOverworldPattern(p) is { } picture)
                _spriteBatch!.Draw(picture, cell, Color.White);
            else
                _spriteBatch!.Draw(pixel, cell, Color.Black);
        }
    }
}
