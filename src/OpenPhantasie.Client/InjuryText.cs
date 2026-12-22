using OpenPhantasie.Core;

namespace OpenPhantasie.Client;

/// <summary>
/// T5 <c>p3.body-part-injury</c> in I and II: the words for III's Out and Down and a member's hurt body areas in I's / II's
/// own screens. Nobody is Out or Down, and nobody has a body, without the module, so those screens stay as they were.
/// </summary>
public static class InjuryText
{
    /// <summary>"OUT" / "DOWN", or null for a status I and II have themselves.</summary>
    public static string? Word(CharacterStatus status) => status switch
    {
        CharacterStatus.Out => UiText.S("injury.out"),
        CharacterStatus.Down => UiText.S("injury.down"),
        _ => null,
    };

    /// <summary>The fight's health report letter: O (Out), L (Down; D is DEAD there), or null.</summary>
    public static char? Letter(CharacterStatus status) => status switch
    {
        CharacterStatus.Out => 'O',
        CharacterStatus.Down => 'L',
        _ => null,
    };

    /// <summary>The areas that are not Okay, "HEAD BROKEN", in the manual's order (Head, Torso, arms, legs).</summary>
    public static IReadOnlyList<string> Areas(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (member.BodyCondition is null)
            return [];
        var body = P3BodyAreas.Of(member);
        P3BodyArea[] order =
        [
            P3BodyArea.Head, P3BodyArea.Torso, P3BodyArea.LeftArm, P3BodyArea.RightArm, P3BodyArea.LeftLeg, P3BodyArea.RightLeg,
        ];
        return [.. order.Where(a => body[a] != P3AreaState.Okay)
            .Select(a => $"{P3BodyInjuryModule.AreaName(a)} {P3BodyInjuryModule.StateName(body[a])}")];
    }

    /// <summary>The hurt areas for a character sheet, comma-separated, in lines of at most <paramref name="columns"/>.</summary>
    public static IReadOnlyList<string> SheetLines(Character member, int columns)
    {
        var lines = new List<string>();
        foreach (var area in Areas(member))
            if (lines.Count > 0 && lines[^1].Length + 2 + area.Length <= columns)
                lines[^1] += ", " + area;
            else
                lines.Add(area);
        return lines;
    }
}
