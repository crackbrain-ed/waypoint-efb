using System.Globalization;
using System.Text.RegularExpressions;
using WayPoint.Core.Plans;

namespace WayPoint.Core.Network;

/// <summary>What the link's text says that the plan does not.</summary>
/// <param name="CantCompare">Neither side can be judged: it is not said to differ.</param>
public sealed record TextDifference(string Field, string Filed, string Planned, bool CantCompare = false);

/// <summary>The ICAO flight plan inside a plan's filing link: the eight things the form is checked against.</summary>
/// <param name="Alternate">Null when it names none: the text always tells.</param>
public sealed partial record FilingText(
    string Callsign, string Type, string Departure, string OffBlock, string Level, string Route, string Destination, string? Alternate)
{
    /// <summary>Item 8: flight rules and type of flight, as "IS".</summary>
    public string Rules { get; init; } = "";
    /// <summary>Item 10a, before the slash.</summary>
    public string Equipment { get; init; } = "";
    /// <summary>Item 10b, after the slash.</summary>
    public string Transponder { get; init; } = "";
    /// <summary>Item 15's speed, such as N0420.</summary>
    public string Speed { get; init; } = "";
    /// <summary>Item 16's total estimated elapsed time, HHMM.</summary>
    public string Eet { get; init; } = "";
    /// <summary>All of item 18 with its spaces tidied; null when the plan has none.</summary>
    public string? Remarks { get; init; }
    /// <summary>The link's own value for the endurance, HHMM. The FPL text has no place for it.</summary>
    public string? Endurance { get; init; }

    /// <summary>The SELCAL code in the remarks, such as ABCD of "SEL/ABCD"; null without one.</summary>
    public string? Selcal => Remarks is { } text && SelcalOf().Match(text) is { Success: true } found ? found.Groups[1].Value : null;

    [GeneratedRegex(@"\bSEL/([A-S]{4})\b")]
    private static partial Regex SelcalOf();
    [GeneratedRegex(@"^([NKM]\d{3,4})")]
    private static partial Regex SpeedOf();
    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex FourDigits();
    [GeneratedRegex(@"^[NKM]\d{3,4}([FASMZ]\d{3,4}|VFR)\s+(\S.*)$", RegexOptions.Singleline)]
    private static partial Regex SpeedLevelRoute();
    [GeneratedRegex(@"^([A-Z]{4})(\d{4})$")]
    private static partial Regex AirportTime();
    [GeneratedRegex(@"^[A-Z0-9]{2,20}$")]
    private static partial Regex Word();
    [GeneratedRegex(@"^\d?([A-Z][A-Z0-9]{1,3})/[A-Z]$")]
    private static partial Regex TypeAndWake();

    /// <summary>Null when anything is missing or malformed.</summary>
    /// <param name="message">The name of the link's value that holds the plan.</param>
    /// <param name="fuelTime">The one that holds the endurance; null when it has none.</param>
    public static FilingText? Parse(Uri address, string message, string? fuelTime)
    {
        var raw = address.Query.TrimStart('?').Split('&')
            .Where(p => p.Split('=')[0] == message).Select(p => p.Length > message.Length + 1 ? p[(message.Length + 1)..] : "").ToList();
        if (raw.Count != 1) return null;
        var text = Uri.UnescapeDataString(raw[0].Replace('+', ' ')).Trim();
        if (!text.StartsWith("(FPL-", StringComparison.Ordinal) || !text.EndsWith(')')) return null;
        // Nine parts at most, so a hyphen in field 18 stays where it is.
        var parts = text[1..^1].Split('-', 9).Select(p => p.Trim().ToUpperInvariant()).ToArray();
        if (parts.Length < 8 || !Word().IsMatch(parts[1]) || TypeAndWake().Match(parts[3]) is not { Success: true } type
            || AirportTime().Match(parts[5]) is not { Success: true } departure
            || SpeedLevelRoute().Match(parts[6]) is not { Success: true } route) return null;
        var arrival = parts[7].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (arrival.Length == 0 || AirportTime().Match(arrival[0]) is not { Success: true } destination
            || arrival.Skip(1).Any(a => a.Length != 4)) return null;
        var equipment = parts[4].Split('/');
        var eet = destination.Groups[2].Value;
        var endurance = address.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
            .Where(p => p[0] == fuelTime && p.Length == 2).Select(p => p[1]).FirstOrDefault();
        return new(parts[1], type.Groups[1].Value, departure.Groups[1].Value, departure.Groups[2].Value, route.Groups[1].Value,
            Spaced(route.Groups[2].Value), destination.Groups[1].Value, arrival.Length > 1 ? arrival[1] : null)
        {
            Rules = parts[2],
            Equipment = equipment[0],
            Transponder = equipment.Length > 1 ? equipment[1] : "",
            Speed = SpeedOf().Match(parts[6]) is { Success: true } speed ? speed.Groups[1].Value : "",
            Eet = eet,
            Remarks = parts.Length > 8 && Spaced(parts[8]) is { Length: > 0 } remarks ? remarks : null,
            Endurance = endurance is not null && FourDigits().IsMatch(endurance) ? endurance : null,
        };
    }

    private static string Spaced(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The first thing in which the text does not agree with the plan; null when it does.</summary>
    public static TextDifference? AgainstPlan(FilingText text, PlanSummary plan)
    {
        var verdict = FilingComparison.Judge(plan, new Filing(
            text.Callsign, text.Departure, text.Destination, text.Alternate ?? "", text.Level, text.Type, text.Route, null));
        if (verdict.Differences.Count > 0)
        {
            var first = verdict.Differences[0];
            return new(first.Field, first.Filed, first.Planned);
        }
        if (verdict.CantTell.Count > 0)
        {
            var field = verdict.CantTell[0];
            var (mine, theirs) = field switch
            {
                "departure" => (text.Departure, plan.Origin.Icao),
                "arrival" => (text.Destination, plan.Destination.Icao),
                "alternate" => (text.Alternate ?? "no alternate", plan.Alternate),
                "level" => (text.Level, plan.InitialAltitudeFt?.ToString(CultureInfo.InvariantCulture)),
                "aircraft" => (text.Type, plan.AircraftIcao),
                _ => (text.Route, plan.Route),
            };
            return new(field, mine, theirs ?? "nothing", CantCompare: true);
        }
        if (plan.Callsign is null) return new("callsign", text.Callsign, "nothing", CantCompare: true);
        if (!text.Callsign.Equals(plan.Callsign.Trim(), StringComparison.OrdinalIgnoreCase))
            return new("callsign", text.Callsign, plan.Callsign.Trim().ToUpperInvariant());
        var times = new[] { plan.Times.EstOut, plan.Times.SchedOut }.OfType<DateTimeOffset>().ToList();
        if (times.Count == 0) return new("off block", text.OffBlock, "nothing", CantCompare: true);
        // To the minute, with the seconds dropped or rounded.
        return times.SelectMany(t => new[] { t, t.AddSeconds(30) }).Any(t => Minute(t) == text.OffBlock)
            ? null : new("off block", text.OffBlock, Minute(times[0]));
    }

    private static string Minute(DateTimeOffset at) => at.UtcDateTime.ToString("HHmm", CultureInfo.InvariantCulture);
}
