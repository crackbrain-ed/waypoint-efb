using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;

namespace WayPoint.Core.Plans;

/// <summary>One value wayPoint sent to the planning page, by the name the page takes it under.</summary>
public sealed record PlanField(string Name, string Label, string Sent, PlanningValue Holds)
{
    /// <summary>The type's field holds the pilot's airframe instead.</summary>
    public bool Airframe { get; init; }

    /// <summary>Whose word the value is; null for wayPoint's own id.</summary>
    public ValueSource? Source { get; init; }

    /// <summary>Whether what the page shows is what was sent.</summary>
    public bool Matches(string shown) => Holds switch
    {
        PlanningValue.DepartsHour or PlanningValue.DepartsMinute => Number(shown) is { } a && Number(Sent) == a,
        PlanningValue.Tag => string.Equals(shown, Sent, StringComparison.Ordinal),
        _ => string.Equals(shown.Trim(), Sent.Trim(), StringComparison.OrdinalIgnoreCase),
    };

    private static long? Number(string text) =>
        text.Length is > 0 and < 10 && text.All(char.IsAsciiDigit) ? long.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : null;
}
