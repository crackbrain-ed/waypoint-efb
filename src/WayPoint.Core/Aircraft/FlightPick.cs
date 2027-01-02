using System.Globalization;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Aircraft;

/// <summary>What the pilot chose on Start for the plan. Stored with the flight.</summary>
/// <param name="AircraftType">Null where it can't be told: a flight of the airline's list, or an airframe without one.</param>
/// <param name="Row">The row of the airline's list the flight was chosen from.</param>
/// <param name="Airframe">The id of the planner's profile, public or the pilot's own; null is the planner's default for the type.</param>
/// <param name="ProfileName">What the planner calls the profile; null where it can't be told.</param>
/// <param name="PlanId">The request id of the plan already made that the pilot chose to use.</param>
public sealed partial record FlightPick(string Registration, string? AircraftType, string? Callsign, DateTimeOffset DepartureTime,
    Booking.Lists.RowKey? Row = null, string? Airframe = null, string? PlanId = null,
    string? ProfileName = null)
{
    /// <summary>The pilot chose no time: the airline's form keeps its own, and until the press <see cref="DepartureTime"/> is a guess. A flight stored without this had its time chosen.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Soon { get; init; }

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,40}\z", RegexOptions.CultureInvariant)] private static partial Regex AirframeShape();

    public static string? ParseAirframe(string? text) => text is not null && AirframeShape().IsMatch(text) ? text : null;

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,64}\z", RegexOptions.CultureInvariant)] private static partial Regex PlanShape();

    public static string? ParsePlan(string? text) => text is not null && PlanShape().IsMatch(text) ? text : null;

    /// <summary>An instant in UTC, from 12 hours before to a day after <paramref name="now"/>.</summary>
    public static DateTimeOffset? ParseInstant(string? text, DateTimeOffset now) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)
        && at >= now.AddHours(-12) && at <= now.AddHours(24) ? at : null;

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9-]{1,9}\z", RegexOptions.CultureInvariant)] private static partial Regex RegistrationShape();
    [GeneratedRegex(@"^[A-Z0-9]{2,4}\z", RegexOptions.CultureInvariant)] private static partial Regex TypeShape();
    [GeneratedRegex(@"^[A-Z0-9]{2,7}\z", RegexOptions.CultureInvariant)] private static partial Regex CallsignShape();
    [GeneratedRegex(@"^([A-Z]{3})([0-9]{1,4})\z", RegexOptions.CultureInvariant)] private static partial Regex SplitShape();
    [GeneratedRegex(@"^([01][0-9]|2[0-3]):([0-5][0-9])\z", RegexOptions.CultureInvariant)] private static partial Regex TimeShape();

    private static string? Clean(string? text, Regex shape) =>
        text?.Trim().ToUpperInvariant() is { } t && shape.IsMatch(t) ? t : null;

    public static string? ParseRegistration(string? text) => Clean(text, RegistrationShape());
    public static string? ParseType(string? text) => Clean(text, TypeShape());

    /// <summary>Null is "not valid"; an empty callsign is valid and gives the empty string.</summary>
    public static string? ParseCallsign(string? text) => string.IsNullOrWhiteSpace(text) ? "" : Clean(text, CallsignShape());

    /// <summary>Three letters and one to four digits, or null: the callsign then says nothing of airline and number.</summary>
    public static (string Airline, string Number)? SplitCallsign(string? callsign) =>
        callsign is not null && SplitShape().Match(callsign) is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) : null;

    /// <summary>Now and 40 minutes, up to the next 5 minutes; an exact multiple stays. UTC.</summary>
    public static DateTimeOffset DefaultDeparture(DateTimeOffset now) => UpToFive(now, 40);

    /// <summary>As soon as possible, by the same rule as on Fly (startFields.ts, soonest): now and 10 minutes, up to the next 5.</summary>
    public static DateTimeOffset Soonest(DateTimeOffset now) => UpToFive(now, 10);

    private static DateTimeOffset UpToFive(DateTimeOffset now, int minutes)
    {
        var t = now.UtcDateTime.AddMinutes(minutes);
        var floor = new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute / 5 * 5, 0, DateTimeKind.Utc);
        if (floor < t) floor = floor.AddMinutes(5);
        return new DateTimeOffset(floor);
    }

    /// <summary>Strictly HH:MM; the occurrence nearest to now, within 12 hours either side.</summary>
    public static DateTimeOffset? ParseDeparture(string? text, DateTimeOffset now)
    {
        if (text is null || !TimeShape().IsMatch(text.Trim())) return null;
        var parts = text.Trim().Split(':');
        var u = now.UtcDateTime;
        var today = new DateTime(u.Year, u.Month, u.Day, int.Parse(parts[0], CultureInfo.InvariantCulture),
            int.Parse(parts[1], CultureInfo.InvariantCulture), 0, DateTimeKind.Utc);
        var best = today;
        foreach (var c in new[] { today.AddDays(-1), today.AddDays(1) })
            if (Math.Abs((c - u).Ticks) < Math.Abs((best - u).Ticks)) best = c;
        return new DateTimeOffset(best);
    }
}
