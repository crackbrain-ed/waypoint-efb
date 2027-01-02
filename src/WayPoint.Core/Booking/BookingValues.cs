using System.Globalization;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Booking;

/// <summary>What is booked: the airports of the Start and the pilot's own pick.</summary>
/// <param name="Row">The row of the airline's list the flight was chosen from: it finds the row, and is not compared with the form.</param>
/// <param name="Network">What the airline's form calls the network it is flown on, or flying on none.</param>
public sealed record BookingValues(string From, string To, string Registration, string? Callsign, DateTimeOffset Departure, string Network,
    Lists.RowKey? Row = null)
{
    /// <summary>No time was chosen: the form keeps its own. <see cref="Departure"/> is empty until the press, and then the time the form has.</summary>
    public bool Soon { get; init; }
    /// <summary>What the flight asked for, without the time read from the form.</summary>
    public BookingValues Asked => Soon ? this with { Departure = default } : this;

    /// <summary>The pilot picks the flight on the airline's own page: nothing is known of it before.</summary>
    public static BookingValues None { get; } = new("", "", "", null, default, "");
}

/// <summary>The departure time in the form's own time zone. Anything that can't be told is null, never a guess.</summary>
public static partial class FormTime
{
    private const string ClockFormat = "HH:mm";
    private const string LocalFormat = "yyyy-MM-dd'T'HH:mm";
    private const string TextFormat = "yyyy-MM-dd HH:mm";

    [GeneratedRegex(@"^(?:UTC|GMT|Zulu|Z)(?:\s*([+-])\s*([0-9]{1,2})(?::?([0-9]{2}))?)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Zone();

    /// <summary>The one offset the zone words agree on; null when there is none, or two that disagree.</summary>
    public static TimeSpan? Offset(IReadOnlyList<string> zones)
    {
        TimeSpan? found = null;
        foreach (var zone in zones)
        {
            if (Zone().Match(zone.Trim()) is not { Success: true } m) return null;
            var offset = TimeSpan.Zero;
            if (m.Groups[1].Success)
            {
                var hours = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                var minutes = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
                if (hours > 14 || minutes > 59) return null;
                offset = new TimeSpan(hours, minutes, 0);
                if (m.Groups[1].Value == "-") offset = -offset;
            }
            if (found is { } f && f != offset) return null;
            found = offset;
        }
        return found;
    }

    private static readonly TimeSpan LateBy = TimeSpan.FromHours(1), Overnight = TimeSpan.FromHours(12), Ahead = TimeSpan.FromHours(24);

    /// <summary>The instant of the time the form itself shows. One without a day is the next such time, from an hour ago on.</summary>
    /// <param name="unclear">It is a time, but its day is not known or is not one to leave on now.</param>
    /// <returns>Null: unclear, or nothing that reads as a time.</returns>
    public static DateTimeOffset? Own(string shown, string kind, TimeSpan offset, DateTimeOffset now, out bool unclear)
    {
        unclear = false;
        var local = now.ToOffset(offset).DateTime;
        if (kind is "time" or "text" && DateTime.TryParseExact(shown, Clocks, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
        {
            at = local.Date.AddDays(-1) + at.TimeOfDay;
            while (at < local - LateBy) at = at.AddDays(1);
            unclear = at.Date > local.Date && at > local + Overnight;
        }
        else if (DateTime.TryParseExact(shown, Dated(kind), CultureInfo.InvariantCulture, DateTimeStyles.None, out at))
            unclear = at < local - LateBy || at > local + Ahead;
        else return null;
        return unclear ? null : new DateTimeOffset(at.AddSeconds(-at.Second), offset).ToUniversalTime();
    }

    private static readonly string[] Clocks = ["HH:mm", "HH:mm:ss"];

    private static string[] Dated(string kind) => kind switch
    {
        "datetime-local" => [LocalFormat, LocalFormat + ":ss"],
        "text" => [TextFormat],
        _ => [],
    };

    private static bool Today(DateTimeOffset departure, TimeSpan offset, DateTimeOffset now) =>
        departure.ToOffset(offset).Date == now.ToOffset(offset).Date;

    /// <param name="kind">time, datetime-local or text.</param>
    /// <returns>Null: the day can't be told, or the kind is not known.</returns>
    public static string? ToType(DateTimeOffset departure, string kind, TimeSpan offset, DateTimeOffset now)
    {
        var local = departure.ToOffset(offset);
        return kind switch
        {
            "datetime-local" => local.ToString(LocalFormat, CultureInfo.InvariantCulture),
            "time" or "text" => Today(departure, offset, now) ? local.ToString(ClockFormat, CultureInfo.InvariantCulture) : null,
            _ => null,
        };
    }

    /// <summary>Whether the field shows the departure, to the minute. A time without a day counts for today only.</summary>
    public static bool Same(string shown, string kind, TimeSpan offset, DateTimeOffset departure, DateTimeOffset now)
    {
        var local = departure.ToOffset(offset);
        if (kind is "time" or "text" && DateTime.TryParseExact(shown, Clocks, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return Today(departure, offset, now) && (time.Hour, time.Minute) == (local.Hour, local.Minute);
        return DateTime.TryParseExact(shown, Dated(kind), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
            && (at.Date, at.Hour, at.Minute) == (local.Date, local.Hour, local.Minute);
    }
}
