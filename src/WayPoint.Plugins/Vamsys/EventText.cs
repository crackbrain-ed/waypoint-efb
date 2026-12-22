using System.Globalization;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vamsys;

/// <summary>The words of the events pages turned into values. Pure.</summary>
public static partial class EventText
{
    [GeneratedRegex(@"\|\s*([A-Z0-9]{4})\s*(?:/|$)")]
    private static partial Regex Listed();

    [GeneratedRegex(@"(?:–|—|-)\s*([A-Z]{4})\b")]
    private static partial Regex Dashed();

    [GeneratedRegex(@"(\d{1,2})(?:st|nd|rd|th)?\s+([A-Za-z]{3,9})\.?\s+(\d{4}|\d{2})\s+(\d{1,2}):(\d{2})")]
    private static partial Regex Moment();

    [GeneratedRegex(@"(?<![\d.,])(\d{1,3}(?:,\d{3})+|\d{1,7})\s*(?:points?|pts)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PointsAfter();

    [GeneratedRegex(@"^\+?(\d{1,3}(?:,\d{3})+|\d{1,7})$")]
    private static partial Regex Number();

    private static readonly string[] Labels =
        ["Details", "Type", "Points", "Start", "End", "Airports", "Connected Airports", "Restrictions", "Networks", "Logbook", "Description", "Registrations",
            "You're Not Registered", "You're Registered"];

    /// <summary>The names a restriction of the site is known to use.</summary>
    private static readonly string[] KnownNetworks = ["VATSIM", "IVAO", "PilotEdge", "POSCON", "Offline"];

    /// <summary>"Amsterdam Schiphol Airport | EHAM / AMS": the ICAO between the bar and the slash.</summary>
    public static string? Icao(string line) => Listed().Match(line) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>Airports written in a description, "Oslo – ENGM": read only when the Airports block is empty.</summary>
    public static IReadOnlyList<string> FromDescription(IEnumerable<string> lines) =>
        lines.SelectMany(l => Dashed().Matches(l).Select(m => m.Groups[1].Value)).Distinct().ToList();

    public static AirlineEventKind? Kind(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "focus airport" or "focus" => AirlineEventKind.Focus,
        "tour" => AirlineEventKind.Tour,
        "event" => AirlineEventKind.Event,
        _ => null,
    };

    /// <summary>"1st December 26 09:00", in UTC. Anything else can't be told.</summary>
    public static DateTimeOffset? Time(string? text)
    {
        if (text is null || Moment().Match(text) is not { Success: true } m) return null;
        var month = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames,
            n => n.Length > 0 && m.Groups[2].Value.StartsWith(n, StringComparison.OrdinalIgnoreCase)) + 1;
        if (month == 0) return null;
        var year = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        if (year < 100) year += 2000;
        var (day, hour, minute) = (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture),
            int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture));
        if (day < 1 || day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59) return null;
        return new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.Zero);
    }

    /// <summary>"1st December 26 09:00 to 1st January 27 09:00 UTC": both ends, or neither.</summary>
    public static (DateTimeOffset Start, DateTimeOffset End)? Period(string text)
    {
        var at = text.IndexOf(" to ", StringComparison.OrdinalIgnoreCase);
        if (at < 0 || !text.Contains("UTC", StringComparison.Ordinal)) return null;
        return Time(text[..at]) is { } start && Time(text[(at + 4)..]) is { } end && end > start ? (start, end) : null;
    }

    private static int? Points(string text) =>
        Number().Match(text.Trim()) is { Success: true } n ? Parse(n.Groups[1].Value)
        : PointsAfter().Match(text) is { Success: true } m ? Parse(m.Groups[1].Value) : null;

    private static int? Parse(string digits) => int.TryParse(digits.Replace(",", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>The value of a label: the rest of its line, or the next line.</summary>
    private static string? After(IReadOnlyList<string> lines, string label)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Equals(label, StringComparison.OrdinalIgnoreCase)) return i + 1 < lines.Count && !IsLabel(lines[i + 1]) ? lines[i + 1] : null;
            if (line.StartsWith(label + ":", StringComparison.OrdinalIgnoreCase) || line.StartsWith(label + " ", StringComparison.OrdinalIgnoreCase))
            {
                var rest = line[label.Length..].TrimStart(':', ' ');
                if (rest.Length > 0) return rest;
            }
        }
        return null;
    }

    private static bool IsLabel(string line) => Labels.Any(l => line.Equals(l, StringComparison.OrdinalIgnoreCase));

    /// <summary>The lines of a block: from its label to the next label.</summary>
    private static IEnumerable<string> Block(IReadOnlyList<string> lines, string label)
    {
        var start = -1;
        for (var i = 0; i < lines.Count; i++)
            if (lines[i].Equals(label, StringComparison.OrdinalIgnoreCase)) { start = i; break; }
        return start < 0 ? [] : lines.Skip(start + 1).TakeWhile(l => !IsLabel(l));
    }

    private static string? FlightTime(IEnumerable<string> lines) =>
        lines.FirstOrDefault(l => l.StartsWith("Flight time", StringComparison.OrdinalIgnoreCase)) is { } t && t.Length <= 80 ? t : null;

    /// <summary>A card of the list: what it shows. The event's own page fills in the airports.</summary>
    public static AirlineEventCard Card(string id, string href, string? named, IReadOnlyList<string> lines)
    {
        var period = Period(string.Join(' ', lines));
        var name = named is { Length: > 0 } n && !IsLabel(n) && Kind(n) is null ? n : lines.FirstOrDefault(l => Kind(l) is null && !IsLabel(l));
        return new(id, href, name ?? id, new()
        {
            Kind = lines.Select(Kind).FirstOrDefault(k => k is not null), Start = period?.Start, End = period?.End, FlightTime = FlightTime(lines),
            // Only "2500 points": a bare number on a card may be the registrations.
            Points = lines.Select(l => PointsAfter().Match(l)).FirstOrDefault(m => m.Success) is { } hit ? Parse(hit.Groups[1].Value) : null,
        });
    }

    /// <summary>The event's own page: its Details block.</summary>
    public static AirlineEventText Page(IReadOnlyList<string> page)
    {
        // The Details block only, when the page has one: the words above it are the description.
        var lines = page.SkipWhile(l => !l.Equals("Details", StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } block ? block : page;
        var airports = Block(lines, "Airports").Select(Icao).OfType<string>().Distinct().ToList();
        if (airports.Count == 0) airports = FromDescription(page.TakeWhile(l => !l.Equals("Details", StringComparison.OrdinalIgnoreCase))).ToList();
        return new()
        {
            Kind = Kind(After(lines, "Type")), Points = After(lines, "Points") is { } points ? Points(points) : null,
            Start = Time(After(lines, "Start")), End = Time(After(lines, "End")), FlightTime = FlightTime(page),
            Airports = [.. airports], Connected = [.. Block(lines, "Connected Airports").Select(Icao).OfType<string>().Distinct()],
            Networks = [.. Block(lines, "Restrictions").Concat(Block(lines, "Networks")).Append(After(lines, "Networks") ?? "")
                .SelectMany(l => KnownNetworks.Where(n => Regex.IsMatch(l, $@"\b{n}\b", RegexOptions.IgnoreCase))).Distinct()],
        };
    }
}
