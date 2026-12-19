using WayPoint.Core.Booking.Lists;

namespace WayPoint.Core.Booking;

/// <summary>The airline's name as wayPoint knows it. Null means "can't tell".</summary>
/// <param name="From">"select" (the pilot chose it) or "operator" (every read row names it).</param>
/// <param name="Choices">The airlines on the select page; null when it was never seen.</param>
public sealed record AirlineIdentity(string? Name, string? From, int? Choices)
{
    public static AirlineIdentity Unknown { get; } = new(null, null, null);

    /// <summary>A choice on the select page always wins and is kept; the operator is used only while nothing was chosen.</summary>
    public static AirlineIdentity Judge(AirlineIdentity kept, string? chosenOnSelect, int? choices, IReadOnlyList<FlightRow>? rows)
    {
        var count = choices ?? kept.Choices;
        if (chosenOnSelect?.Trim() is { Length: > 0 } chosen) return new(chosen, "select", count);
        if (kept.From == "select") return kept with { Choices = count };
        var operators = (rows ?? []).Select(r => r.Operator?.Trim()).Where(o => !string.IsNullOrEmpty(o))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var allNamed = rows is { Count: > 0 } && rows.All(r => !string.IsNullOrWhiteSpace(r.Operator));
        return operators.Count == 1 && allNamed ? new(operators[0], "operator", count) : kept with { Choices = count };
    }
}
