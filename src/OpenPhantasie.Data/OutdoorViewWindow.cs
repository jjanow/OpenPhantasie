using System.Text.Json.Serialization;

namespace OpenPhantasie.Data;

/// <summary>
/// The outdoor view's windows (a pack's <c>outdoor_view</c>, pack pixels; P4.X <c>_ot_open</c> / <c>_oscroll</c>): the titled
/// window's inside, where the close-up's picture sits in it, the title of each map's plane, and the message window under it.
/// </summary>
public sealed record OutdoorViewWindow(
    int Width, int Height,
    [property: JsonPropertyName("map_at")] IReadOnlyList<int> MapAt,
    int Gap,
    IReadOnlyList<string> Titles,
    [property: JsonPropertyName("title_by_map")] IReadOnlyList<int> TitleByMap,
    OutdoorMessageWindow Message)
{
    /// <summary>The string id of map <paramref name="map"/>'s title (maps count from 1).</summary>
    public string TitleOf(int map) => Titles[map >= 1 && map <= TitleByMap.Count ? TitleByMap[map - 1] : 0];

    internal OutdoorViewWindow Checked(string manifestPath) =>
        Width > 0 && Height > 0 && MapAt is { Count: 2 } && Titles is { Count: > 0 } && Message is { Line: > 0, Height: > 0 }
        && TitleByMap is not null && TitleByMap.All(t => t >= 0 && t < Titles.Count)
            ? this : throw new InvalidDataException($"{manifestPath}: bad outdoor_view.");
}

/// <summary>The message window: its height, the text's left and width in it, and a line's height.</summary>
public sealed record OutdoorMessageWindow(
    int Height,
    [property: JsonPropertyName("text_x")] int TextX,
    [property: JsonPropertyName("text_width")] int TextWidth,
    int Line);
