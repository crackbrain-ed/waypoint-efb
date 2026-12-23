using WayPoint.Core.Aircraft;

namespace WayPoint.Core.Plans;

/// <summary>One option of the planner's type field, as the page wrote it.</summary>
public sealed record RawAirframe(string Value, string Text);

/// <summary>A saved airframe of the pilot's account at the planner. A null value is "can't tell", never a guess.</summary>
/// <param name="Id">The value of the option: sent as the type.</param>
public sealed record Airframe(string Id, string Name, string? Registration, string? AircraftType);

public static class Airframes
{
    public const int Most = 100;

    /// <summary>The saved airframes among the options; a plain type is none of them.</summary>
    public static IReadOnlyList<Airframe> From(IReadOnlyList<RawAirframe> options, IReadOnlyList<string> knownTypes) =>
        [.. options.Select(o => Parse(o.Value, o.Text, knownTypes)).OfType<Airframe>().DistinctBy(a => a.Id).Take(Most)];

    public static Airframe? Parse(string value, string text, IReadOnlyList<string> knownTypes)
    {
        // A value shaped like a type code is the planner's own type.
        if (FlightPick.ParseAirframe(value) is not { } id || FlightPick.ParseType(id) is not null) return null;
        var name = text.Trim();
        if (name.Length == 0) return null;
        var tokens = name.ToUpperInvariant().Split([' ', '(', ')', '[', ']', ',', ';', '/', '|'], StringSplitOptions.RemoveEmptyEntries)
            .Distinct().ToList();
        string? Only(Func<string, bool> fits) => tokens.Where(fits).Take(2).ToList() is [var one] ? one : null;
        return new(id, name,
            Only(t => t.Contains('-') && t.Trim('-') == t && FlightPick.ParseRegistration(t) is not null),
            Only(knownTypes.Contains));
    }
}
