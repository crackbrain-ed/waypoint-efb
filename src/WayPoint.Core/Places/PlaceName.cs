using WayPoint.Core.Sim;

namespace WayPoint.Core.Places;

/// <summary>The sim's numbers as the name a pilot reads. Null where it has none, or one that is not known here.</summary>
public static class PlaceName
{
    private static readonly string[] Words =
        ["Stand", "Parking", "N Parking", "NE Parking", "E Parking", "SE Parking", "S Parking", "SW Parking", "W Parking", "NW Parking", "Gate", "Dock"];
    private static readonly string[] Directions = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
    private static readonly string[] Designators = ["", "L", "R", "C", "W", "A", "B"];

    public static string? Stand(AirportStand stand)
    {
        var word = Letter(stand.Name) is { } gate ? $"Gate {gate}" : At(Words, stand.Name) is { } known ? $"{known} " : null;
        var suffix = stand.Suffix == 0 ? "" : Letter(stand.Suffix);
        return word is null || suffix is null || stand.Number <= 0 ? null : $"{word}{stand.Number}{suffix}";
    }

    /// <summary>Other names, such as "33" or "25 out", are those of the lines to the stands.</summary>
    public static string? Taxiway(string? name) =>
        name?.Trim() is { Length: >= 1 and <= 3 } sign && char.IsLetter(sign[0]) ? $"Taxiway {sign}" : null;

    public static string? Runway(RunwayName runway)
    {
        var number = runway.Number is >= 1 and <= 36 ? $"{runway.Number:00}" : At(Directions, runway.Number - 37);
        // A W for water would read as part of the direction: "NEW".
        var side = runway is { Number: > 36, Designator: 4 } ? "" : At(Designators, runway.Designator);
        return number is null || side is null ? null : $"Runway {number}{side}";
    }

    private static string? Letter(int number) => number is >= 12 and <= 37 ? $"{(char)('A' + number - 12)}" : null;
    private static string? At(string[] list, int index) => index >= 0 && index < list.Length ? list[index] : null;
}
