using System.Globalization;
using System.Text.RegularExpressions;
using WayPoint.Core.Plans;

namespace WayPoint.Core.Network;

public sealed record Difference(string Field, string Filed, string Planned);

/// <param name="State">matches, differs or cantTell.</param>
public sealed record FilingVerdict(string State, IReadOnlyList<Difference> Differences, IReadOnlyList<string> CantTell);

/// <summary>The filing against the plan: departure, arrival, alternate, level, aircraft and route. Never the remarks.</summary>
public static partial class FilingComparison
{
    [GeneratedRegex(@"^[NKM]\d{3,4}[FASMZ]\d{3,4}$")]
    private static partial Regex SpeedAndLevel();
    [GeneratedRegex(@"^(RW|RWY)?\d{2}[LCR]?$")]
    private static partial Regex RunwayToken();
    /// <summary>A SID or STAR by its shape: "DF158" is a fix.</summary>
    [GeneratedRegex(@"^[A-Z]{2,}\d[A-Z]{0,2}$")]
    private static partial Regex Procedure();

    /// <summary>The airports alone.</summary>
    public static (List<Difference> Differences, List<string> CantTell) Airports(PlanSummary plan, string? from, string? to)
    {
        var said = (new List<Difference>(), new List<string>());
        Text(said, "departure", from, plan.Origin.Icao);
        Text(said, "arrival", to, plan.Destination.Icao);
        return said;
    }

    private static void Text((List<Difference> Differences, List<string> CantTell) said, string field, string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) said.CantTell.Add(field);
        else if (!a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase))
            said.Differences.Add(new(field, a.Trim().ToUpperInvariant(), b.Trim().ToUpperInvariant()));
    }

    public static FilingVerdict Judge(PlanSummary plan, Filing filed)
    {
        var said = Airports(plan, filed.Departure, filed.Arrival);
        var (differences, cantTell) = said;
        // Empty says that there is none; null, that it was not told.
        if (filed.Alternate?.Trim() is not { } alternate || plan.Alternate?.Trim() is not { } planned) cantTell.Add("alternate");
        else if (!alternate.Equals(planned, StringComparison.OrdinalIgnoreCase))
            differences.Add(new("alternate", alternate.Length == 0 ? "no alternate" : alternate, planned.Length == 0 ? "no alternate" : planned));

        if (Level(filed.Altitude) is not { } level || plan.InitialAltitudeFt is not { } cruise) cantTell.Add("level");
        else if (Math.Abs(level - cruise) >= 1) differences.Add(new("level", LevelText(level), LevelText(cruise)));

        Text(said, "aircraft", Type(filed.Aircraft), plan.AircraftIcao);

        if (string.IsNullOrWhiteSpace(filed.Route) || string.IsNullOrWhiteSpace(plan.Route)) cantTell.Add("route");
        else
        {
            var (mine, theirs) = (Tokens(filed.Route, plan), Tokens(plan.Route, plan));
            var (a, b) = (Bare(mine).ToList(), Bare(theirs).ToList());
            if (!a.Any(x => b.Any(x.SequenceEqual)))
            {
                // One token more at an end, not shaped like a procedure: it may still be one.
                if (a.Any(x => b.Any(y => OneMore(x, y) || OneMore(y, x)))) cantTell.Add("route");
                else differences.Add(new("route", filed.Route.Trim(), plan.Route.Trim()));
            }
        }
        return new(differences.Count > 0 ? "differs" : cantTell.Count > 0 ? "cantTell" : "matches", differences, cantTell);
    }

    /// <summary>"FL250", "F250", "25000" and "250" are the same level: a bare number under 1,000 is a flight level.</summary>
    public static double? Level(string? text)
    {
        var value = (text ?? "").Trim().ToUpperInvariant();
        var flightLevel = value.StartsWith("FL", StringComparison.Ordinal) ? 2 : value.StartsWith('F') ? 1 : 0;
        if (!int.TryParse(value[flightLevel..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0) return null;
        return flightLevel > 0 || number < 1000 ? number * 100d : number;
    }

    private static string LevelText(double feet) => feet >= 10000
        ? "FL" + Math.Round(feet / 100).ToString("000", CultureInfo.InvariantCulture)
        : Math.Round(feet).ToString("N0", CultureInfo.InvariantCulture) + " ft";

    /// <summary>The type in "B738", "H/B738/L" or "B738/M-SDE2": the first part with two characters or more.</summary>
    private static string? Type(string? aircraft) =>
        aircraft?.Split('/').Select(p => p.Split('-')[0].Trim()).FirstOrDefault(p => p.Length >= 2);

    private static List<string> Tokens(string route, PlanSummary plan)
    {
        var tokens = route.ToUpperInvariant().Split([' ', '.', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).ToList();
        if (tokens.Count > 0 && SpeedAndLevel().IsMatch(tokens[0])) tokens.RemoveAt(0);
        return tokens.Select(t => t.Split('/')[0])
            .Where(t => t.Length > 0 && t != "DCT" && t != plan.Origin.Icao && t != plan.Destination.Icao && !RunwayToken().IsMatch(t))
            .ToList();
    }

    /// <summary>The route as it is, and without a procedure at either end or at both.</summary>
    private static IEnumerable<List<string>> Bare(List<string> route)
    {
        var first = route.Count > 0 && Procedure().IsMatch(route[0]) ? 1 : 0;
        var last = route.Count > first && Procedure().IsMatch(route[^1]) ? 1 : 0;
        for (var a = 0; a <= first; a++)
            for (var b = 0; b <= last; b++)
                yield return route.GetRange(a, route.Count - a - b);
    }

    private static bool OneMore(List<string> longer, List<string> shorter) =>
        longer.Count == shorter.Count + 1 && (longer.Skip(1).SequenceEqual(shorter) || longer.SkipLast(1).SequenceEqual(shorter));
}
