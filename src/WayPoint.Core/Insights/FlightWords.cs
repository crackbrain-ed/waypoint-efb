using System.Globalization;
using WayPoint.Core.Sim;
using WayPoint.Core.Weather;
using WayPoint.Core.Recording;
using WayPoint.Core.Plans;

namespace WayPoint.Core.Insights;

/// <summary>The short lines about a flown flight. Null where nothing was recorded to say it from.</summary>
/// <param name="Landing">The touchdown rate against the band, with the wind's side when it is known.</param>
/// <param name="Stable">The whole verdict at 1,000 ft, or at 500 ft where the higher one can't be judged; not stable names
/// the first check that failed.</param>
/// <param name="Times">Off blocks and block time against the plan, each with its name.</param>
/// <param name="AirTime">The air time against the plan's own figure.</param>
public sealed record WordsView(string? Landing, string? Stable, string? Times, string? AirTime);

/// <summary>
/// The landing, stable and time lines, made once for the flight summary, the debrief and Insights, so the three never
/// differ. Rates in whole ft/min, times in whole minutes, G with two decimals.
/// </summary>
public static class FlightWords
{
    /// <summary>The gate the stable line is about.</summary>
    private const int GateFt = 1000, LowGateFt = 500;
    /// <summary>The last part of the approach, whose ground track stands for the runway's direction.</summary>
    private const double TrackFromNm = 1, TrackAtLeastNm = 0.3;
    /// <summary>The two halves of that part may differ by this, or the aircraft was still turning.</summary>
    private const double TurningDeg = 10;
    /// <summary>Less wind than this is not worth a side, kt.</summary>
    private const double LeastWindKt = 3;
    /// <summary>A peak of less is the ordinary air. Placeholder: to be set from real flights through a warned stretch.</summary>
    internal const double RoughG = 1.3;
    /// <summary>Within this of the track a wind has no side; within this of a right angle it has no head or tail.</summary>
    private const double StraightDeg = 10, AcrossDeg = 75;

    /// <param name="lateMin">Off blocks after the plan's time, the one the debrief shows beside it.</param>
    public static WordsView From(IReadOnlyList<Metric> metrics, IReadOnlyList<GateView> gates, double? lateMin, double? blockMin,
        int? blockPlanMin, double? trackDeg, ScoreDraft draft)
    {
        var values = metrics.ToDictionary(m => m.Key, m => m.Value);
        double? Value(string key) => values.GetValueOrDefault(key) is { } v && Sane(v) ? v : null;
        // Flown at another rate, or with a piece missing: the clock on the wall is not the time flown.
        var skewed = metrics.FirstOrDefault(m => m.Key == "flight.airTime")?.Reason is Reasons.SimRate or Reasons.Slew or Reasons.Gap;

        var times = string.Join(" ", new[]
        {
            lateMin is { } late && Sane(late) ? $"Off blocks {Late(late)}." : null,
            !skewed && blockMin is { } block && Sane(block) && blockPlanMin is { } planned ? $"Block time {Against(block, planned)}." : null,
        }.OfType<string>());
        return new(Landing(Value("landing.rate"), Wind(Value("landing.windFrom"), Value("landing.windSpeed"), trackDeg), draft),
            Stable(gates, Value, draft),
            times.Length > 0 ? times : null,
            Value("flight.airTime") is { } air && Value("flight.airTimePlan") is { } airPlan
                ? $"Air time {Against(air, airPlan)}.{NotCounted(Value("flight.goAroundTime"))}" : null);
    }

    /// <summary>
    /// The flight summary, at most five lines: the same words as the debrief and Insights, and what came of the storms and
    /// the turbulence the briefing told of. Null when nothing was recorded to say.
    /// </summary>
    /// <param name="briefing">Null for a flight from before it was kept: then the two lines are left out.</param>
    /// <param name="nameOf">What the weather program with this id is called; null when it is not known.</param>
    public static BriefView? Summary(WordsView words, bool planned, BriefingRecord? briefing, IReadOnlyList<TrackRow> track, Func<string, string?>? nameOf = null)
    {
        List<BriefLine> lines = [];
        List<BriefRow> rows = [];
        string? Name(string id) => nameOf?.Invoke(id);
        if (words.Landing is { } landing) lines.Add(new("landing", landing));
        if (words.Stable is { } stable) lines.Add(new("stable", stable));
        if (briefing?.Rough is { } rough && Rough(rough, track) is { } peak)
        {
            var felt = peak.Sample.PeakG >= RoughG;
            var value = felt ? $"{G(peak.Sample.PeakG!.Value)} at {peak.At.UtcDateTime.ToString("HH:mm'Z'", CultureInfo.InvariantCulture)}" : null;
            lines.Add(new("turbulence", value is null ? $"No turbulence near {rough.Near}." : $"Turbulence near {rough.Near}: up to {value}."));
            rows.Add(new("turbulence", $"Turbulence near {rough.Near}", value ?? "None"));
        }
        if (briefing is { Storms: not null, Report: { } report })
        {
            lines.Add(new("storms", Storms(report, Name)));
            rows.Add(new("storms", report.Source == "atis" ? "Thunderstorms in the last ATIS" : $"Thunderstorms in {Name(report.Source) ?? AirportWeather.Unnamed}", report.Storms ? "Reported" : "None"));
        }
        if (words.Times is { } times) lines.Add(new("times", times));
        if (lines.Count == 0) return null;
        return new("summary", lines, rows, string.Join(", ", new[]
        {
            "Recorded flight", planned ? "plan" : null, briefing is { Storms: not null, Report: { } r } ? r.Source == "atis" ? "last ATIS" : Name(r.Source) ?? AirportWeather.Unnamed : null,
        }.OfType<string>()));
    }

    /// <summary>The strongest moment of the stretch, or null where none was recorded.</summary>
    private static TrackRow? Rough(RoughStretch stretch, IReadOnlyList<TrackRow> rows)
    {
        var within = rows.Where(r => !r.Paused && r.At >= stretch.From && r.At <= stretch.To && r.Sample.PeakG is { } g && Sane(g)).ToList();
        return within.MaxBy(r => r.Sample.PeakG);
    }

    private static string Storms(LastReport report, Func<string, string?> name)
    {
        var from = report.Source == "atis" ? "in the last ATIS" : name(report.Source) is { } program ? $"in {program}'s last report" : $"in the last report of {AirportWeather.Unnamed}";
        List<string> also = [];
        if (report.Rain is { } rain) also.Add(rain switch { "light" => "Light rain", "heavy" => "Heavy rain", _ => "Rain" });
        if (report.GustKt is { } gust && Sane(gust)) also.Add(also.Count == 0 ? $"Gusts {Whole(gust)} kt" : $"gusts {Whole(gust)} kt");
        return $"{(report.Storms ? "Thunderstorms" : "No thunderstorms")} {from}.{(also.Count == 0 ? "" : $" {string.Join(", ", also)}.")}";
    }

    public static string Rate(double fpm) => Whole(fpm).ToString("N0", CultureInfo.InvariantCulture) + " ft/min";
    public static string G(double g) => g.ToString("0.00", CultureInfo.InvariantCulture) + " G";

    /// <summary>The true ground track of the last miles before the touchdown, or null when the positions don't tell it.</summary>
    public static double? TrackAtTouchdown(IReadOnlyList<TrackRow> rows, DateTimeOffset? touchdown)
    {
        if (touchdown is not { } contact || FinalApproach.From(rows, contact) is not { Points: { Count: > 1 } points }) return null;
        var placed = points.Where(p => p.DistanceNm <= TrackFromNm && p.Row.Sample is { Latitude: not null, Longitude: not null }).ToList();
        if (placed.Count < 2 || placed[0].DistanceNm - placed[^1].DistanceNm < TrackAtLeastNm) return null;
        static double Between(SimSample a, SimSample b) => Geo.BearingDeg(a.Latitude!.Value, a.Longitude!.Value, b.Latitude!.Value, b.Longitude!.Value);
        var halfway = (placed[0].DistanceNm + placed[^1].DistanceNm) / 2;
        var (from, middle, to) = (placed[0].Row.Sample, placed.MinBy(p => Math.Abs(p.DistanceNm - halfway))!.Row.Sample, placed[^1].Row.Sample);
        return Math.Abs(Geo.TurnDeg(Between(from, middle), Between(middle, to))) > TurningDeg ? null : Between(from, to);
    }

    private static string? Landing(double? rate, string? wind, ScoreDraft draft) => rate is not { } fpm ? null
        : $"Landing {(Milestones.InBand(fpm, draft) ? "in" : "outside")} your band{(wind is null ? "" : ", " + wind)}.";

    private static string? Wind(double? from, double? speed, double? track)
    {
        if (from is not { } wind || speed is not { } kt || track is not { } ahead) return null;
        if (kt < LeastWindKt) return "hardly any wind";
        var off = Geo.TurnDeg(ahead, wind);
        var (angle, side) = (Math.Abs(off), off < 0 ? "left" : "right");
        if (angle is >= AcrossDeg and <= 180 - AcrossDeg) return $"crosswind from the {side}";
        var along = angle < 90 ? "headwind" : "tailwind";
        return angle is <= StraightDeg or >= 180 - StraightDeg ? along : $"{along} from the {side}";
    }

    private static string? Stable(IReadOnlyList<GateView> gates, Func<string, double?> value, ScoreDraft draft)
    {
        var (high, low) = (gates.FirstOrDefault(g => g.Feet == GateFt), gates.FirstOrDefault(g => g.Feet == LowGateFt));
        if (high?.Stable is null) return low is null ? null : Stable(low, value, draft);
        // Stable first and then not: said as one line, or the first half alone would read as praise.
        return high.Stable == true && low?.Stable == false
            ? $"Stable at {Feet(GateFt)}, no longer at {Feet(LowGateFt)}: {Failed(low, value, draft)}." : Stable(high, value, draft);
    }

    private static string Feet(int feet) => $"{feet.ToString("N0", CultureInfo.InvariantCulture)} ft";

    private static string? Stable(GateView gate, Func<string, double?> value, ScoreDraft draft)
    {
        if (gate.Stable is not { } stable) return null;
        return stable ? $"Stable at {Feet(gate.Feet)}." : $"Not yet stable at {Feet(gate.Feet)}: {Failed(gate, value, draft)}.";
    }

    private static string Failed(GateView gate, Func<string, double?> value, ScoreDraft draft)
    {
        double Of(string name) => value($"gate{gate.Feet}.{name}") ?? 0;
        var (path, line) = (Math.Abs(Of("glideSlope")) > draft.NeedleShare, Math.Abs(Of("localiser")) > draft.NeedleShare);
        return gate.Checks.First(c => c.Ok == false).Id switch
        {
            "speed" => Math.Abs(Of("speedChange")) > draft.SpeedChangeKt
                ? $"speed moved by {Whole(Math.Abs(Of("speedChange")))} kt" : $"speed varied by {Whole(Of("speedSpread"))} kt",
            "sink" => $"sinking at {Rate(Of("sink"))}",
            "sinkSteady" => $"sink rate varied by {Rate(Of("sinkSpread"))}",
            "flaps" => "flaps not yet set for landing",
            "gear" => "gear not down",
            _ => path && line ? "off the glide path and the localiser" : path ? "off the glide path" : "off the localiser",
        };
    }

    private static string Late(double minutes) => Whole(minutes) switch
    {
        0 => "on time",
        var n => $"{Math.Abs(n)} min {(n > 0 ? "late" : "early")}",
    };

    /// <summary>Both rounded first, so the difference is the one between the two figures as they are shown.</summary>
    private static string Against(double flown, double planned) => (Whole(flown) - Whole(planned)) switch
    {
        0 => "as planned",
        var n => $"{Math.Abs(n)} min {(n > 0 ? "over" : "under")} plan",
    };

    private static string NotCounted(double? aroundMin) =>
        aroundMin is { } n && Whole(n) > 0 ? $" The go-around's {Whole(n)} min are not counted." : "";

    /// <summary>A stored value no flight can have is damage, and says nothing.</summary>
    internal static bool Sane(double value) => Math.Abs(value) < 100_000;

    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
