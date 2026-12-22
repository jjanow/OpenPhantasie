using System.Buffers.Binary;
using OpenPhantasie.Client;
using OpenPhantasie.Core;
using OpenPhantasie.Data;

namespace OpenPhantasie.Client.Tests;

/// <summary>I's DOS CGA pack drawn cell by cell (map-tile-graphics.md): every pattern and glyph the rules can ask for is there.</summary>
public class CellMapTests
{
    private static GraphicsPack Cga => GraphicsPackCatalog.Load(GameDataRepository.DefaultPathFor(GameId.P1)).Find("dos-cga")
        ?? throw new InvalidOperationException("DOS extracts missing");

    private static (int W, int H) Size(string file)
    {
        var head = File.ReadAllBytes(file).AsSpan(16, 8); // PNG IHDR
        return (BinaryPrimitives.ReadInt32BigEndian(head), BinaryPrimitives.ReadInt32BigEndian(head[4..]));
    }

    [OriginalDataFact]
    public void EveryCellOfEveryRegionAndLevel_HasItsPicture_AtDossSize()
    {
        var rule = ClientSessions.Data.MapTiles!;
        Assert.Null(Cga.MapLayout); // so the Client takes the cell-by-cell path
        foreach (var region in Enumerable.Range(1, 19))
        foreach (var raw in Enumerable.Range(0, rule.FogThreshold))
            Assert.Equal((12, 10), Size(Cga.Resolve(PictureNames.OverworldPattern(rule.OverworldPattern(raw, region)!.Value))!));
        Assert.Equal((12, 10), Size(Cga.Resolve(PictureNames.OverworldPattern(rule.PartyPattern))!));
        foreach (var glyph in Enumerable.Range(0, 256).Select(rule.DungeonGlyph).Append(rule.PartyGlyph).Distinct())
            Assert.Equal((5, 4), Size(Cga.Resolve(PictureNames.DungeonGlyph(glyph))!));
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(13, 10, 7, 3)] // the party in the middle
    [InlineData(25, 19, 13, 5)] // stopped at the far edges
    public void TheWindowFollowsTheParty_AndStopsAtTheEdges(int x, int y, int x0, int y0) =>
        Assert.Equal((x0, y0), Game1.CellWindow(x, y, 13, 15, 26, 20));
}
