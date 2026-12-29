using System.Globalization;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.RealWorld;

/// <summary>What the pilot's own flight did, in the units the words use. A null is a value that could not be read.</summary>
/// <param name="LandingRunway">The runway end landed on, as the code of <see cref="Insights.MetricKeys.LandingRunway"/>.</param>
public sealed record FlownFacts(double? AirMinutes, double? DistanceNm, double? ClimbMinutes, double? DescentMinutes, string? PlanRunwayOff, string? PlanRunwayOn,
    double? LandingRunway = null);

/// <summary>A kept line read back. A null side is one the words say is not known.</summary>
public sealed record ComparedValues(string Topic, double? Yours, double? Real, string Unit);

/// <summary>
/// Five sentences on how the flight differed from the real one. Pure. The words hold durations, distances and the pilot's
/// own runways only, planned and landed on: no time of day, registration, position, id or real runway ident, so they can outlive the raw rows.
/// </summary>
public static partial class RealComparison
{
    /// <summary>How a version wrote its lines. The last three are its words for a side that is missing, and for both.</summary>
    private sealed record Form(string AirTime, string Nm, string NoYours, string NoReal, string Neither);

    /// <summary>
    /// Every form a released version kept, today's first: since 1.0.15, from 1.0.8 to 1.0.14, and before 1.0.8. The lines stay as
    /// they were written, so a form is never taken out: a change of the words is a new one.
    /// </summary>
    private static readonly Form[] Forms =
    [
        new("Air time", "NM", "yours not recorded", "the real flight's not known", "yours not recorded, the real flight's not known"),
        new("In the air", "nm", "yours not recorded", "the real flight's not known", "yours not recorded, the real flight's not known"),
        new("In the air", "nm", "yours can't tell", "the real flight can't tell", "can't tell on either side"),
    ];

    private const string OldRunway = "wayPoint doesn't record which runway you used", OldUnknown = "The runway you landed on can't be told";
    /// <summary>No flight has a value with more digits, and no line of ours is as long.</summary>
    private const int MostDigits = 6, MostLetters = 200;

    public static RealComparisonRecord Make(FlownFacts flown, RealFlightSummary? full, IReadOnlyList<RealTrackPoint>? track, DateTimeOffset now)
    {
        var (climb, descent) = track is { Count: > 1 } ? Tops(track) : (null, null);
        double? realAir = full?.FlightTimeSeconds is { } s ? s / 60
            : full is { TakeOff: { } t, Landed: { } l } ? (l - t).TotalMinutes
            : track is { Count: > 1 } && track.Where(p => p.AltitudeFt is > 0).ToList() is { Count: > 1 } air ? (air[^1].At - air[0].At).TotalMinutes : null;
        double? realDistance = full?.DistanceKm is { } km ? km / 1.852 : null;
        return new RealComparisonRecord(
        [
            Line("airTime", flown.AirMinutes, realAir),
            Line("distance", flown.DistanceNm, realDistance),
            new("runway", Runway(flown.LandingRunway, flown.PlanRunwayOff, flown.PlanRunwayOn)),
            Line("climb", flown.ClimbMinutes, climb),
            Line("descent", flown.DescentMinutes, descent),
        ], now);
    }

    /// <summary>Top of climb is the first airborne point within 500 ft of the highest; top of descent the last such point.</summary>
    public static (double? ClimbMinutes, double? DescentMinutes) Tops(IReadOnlyList<RealTrackPoint> track)
    {
        var air = track.Where(p => p.AltitudeFt is > 0).ToList();
        if (air.Count < 2) return (null, null);
        var top = air.Max(p => p.AltitudeFt!.Value) - 500;
        var high = air.Where(p => p.AltitudeFt >= top).ToList();
        return ((high[0].At - air[0].At).TotalMinutes, (air[^1].At - high[^1].At).TotalMinutes);
    }

    /// <summary>
    /// The values of a kept line, where it is letter for letter one that <see cref="Pair"/> writes or a released version wrote. Null
    /// for any other: it is shown whole, and nothing is guessed from it. A time or distance below zero is none either.
    /// </summary>
    public static ComparedValues? Read(ComparisonLine line)
    {
        if (line is not { Words: { Length: <= MostLetters } words, Topic: { } topic } || Named(topic, Forms[0]) is not var (_, unit)) return null;
        var numbers = Digits().Matches(words).Select(m => m.Value).ToList();
        if (numbers.Count > 2 || numbers.Any(n => n.Length > MostDigits)) return null;
        var said = numbers.Select(n => (double?)int.Parse(n, CultureInfo.InvariantCulture)).ToList();
        (double? Yours, double? Real)[] sides = said switch
        {
            [] => [(null, null)],
            [var one] => [(one, null), (null, one)],
            _ => [(said[0], said[1])],
        };
        // The writer itself is asked, so nothing looser than its own words is taken.
        foreach (var form in Forms)
            foreach (var (yours, real) in sides)
                if (Pair(topic, yours, real, form) == words) return new(topic, yours, real, unit);
        return null;
    }

    /// <summary>
    /// The lines as they are shown. A runway line in the words of an earlier version is made anew from
    /// the flight's own values. Every other line stays as it was kept, and what is stored is not touched.
    /// </summary>
    /// <param name="planUnread">The flight's plan could not be read, so nothing is said of its runways.</param>
    public static IReadOnlyList<ComparisonLine> Shown(IReadOnlyList<ComparisonLine> kept, double? landingRunway, string? planOff, string? planOn, bool planUnread) =>
        [.. kept.Select(l => l is not { Topic: "runway", Words: { } words } ? l
            : words.StartsWith(OldRunway, StringComparison.Ordinal) ? l with { Words = Runway(landingRunway, planOff, planOn, planUnread) }
            // What it says of the plan was true when it was kept, and stays also where the plan can't be read now.
            : words.StartsWith(OldUnknown, StringComparison.Ordinal) ? l with { Words = Landed(landingRunway) + words[OldUnknown.Length..] } : l)];

    private static string Landed(double? code) => End(code) is { } end ? $"You landed on runway {end}" : "wayPoint doesn't know which runway you landed on";

    private static string Runway(double? landed, string? planOff, string? planOn, bool planUnread = false)
    {
        var plan = new[] { planOff, planOn }.Where(r => r is not null).ToList();
        var planned = planUnread ? "" : plan.Count == 0 ? "; the plan names none" : $"; the plan names {string.Join(" and ", plan)} (plan)";
        return $"{Landed(landed)}{planned}. The real flight's runways show in its summary while it is kept.";
    }

    /// <summary>The name of a runway end from its code: 241 is 24L, 60 is 06.</summary>
    private static string? End(double? code)
    {
        if (code is not (>= 10 and < 370) || code % 1 != 0) return null;
        var (number, side) = Math.DivRem((int)code, 10);
        return side > 3 ? null : number.ToString("00", CultureInfo.InvariantCulture) + (side == 0 ? "" : "LCR"[side - 1]);
    }

    /// <summary>What a line of the topic begins with, and its unit. Null for a topic without two sides.</summary>
    private static (string What, string Unit)? Named(string topic, Form form) => topic switch
    {
        "airTime" => (form.AirTime, "min"),
        "distance" => ("Distance flown", form.Nm),
        "climb" => ("Time to top of climb", "min"),
        "descent" => ("Time from top of descent", "min"),
        _ => null,
    };

    private static ComparisonLine Line(string topic, double? yours, double? real) => new(topic, Pair(topic, yours, real, Forms[0]));

    private static string Pair(string topic, double? yours, double? real, Form form)
    {
        var (what, unit) = Named(topic, form)!.Value;
        string Say(double d) => $"{Math.Round(d).ToString(CultureInfo.InvariantCulture)} {unit}";
        if (yours is null && real is null) return $"{what}: {form.Neither}.";
        return $"{what}: {(yours is { } y ? $"yours {Say(y)}" : form.NoYours)}, {(real is { } r ? $"the real flight {Say(r)}" : form.NoReal)}.";
    }

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Digits();
}
