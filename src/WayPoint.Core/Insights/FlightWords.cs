using System.Globalization;
using WayPoint.Core.Sim;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <summary>The short lines about a flown flight. Null where nothing was recorded to say it from.</summary>
/// <param name="Landing">The touchdown rate against the band, with the wind's side when it is known.</param>
/// <param name="Stable">The whole verdict at 1,000 ft; not stable names the first check that failed.</param>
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
    private const int GateFt = 1000;
    /// <summary>The last part of the approach, whose ground track stands for the runway's direction.</summary>
    private const double TrackFromNm = 2, TrackAtLeastNm = 0.3;
    /// <summary>Less wind than this is not worth a side, kt.</summary>
    private const double LeastWindKt = 3;
    /// <summary>Within this of the track a wind has no side; within this of a right angle it has no head or tail.</summary>
    private const double StraightDeg = 10, AcrossDeg = 75;

    public static WordsView From(IReadOnlyList<Metric> metrics, IReadOnlyList<GateView> gates, double? blockMin, int? blockPlanMin,
        double? trackDeg, ScoreDraft draft)
    {
        var values = metrics.ToDictionary(m => m.Key, m => m.Value);
        double? Value(string key) => values.GetValueOrDefault(key);

        var times = string.Join(" ", new[]
        {
            Value("flight.offBlocksLate") is { } late ? $"Off blocks {Late(late)}." : null,
            blockMin is { } block && blockPlanMin is { } planned ? $"Block time {Against(block, planned)}." : null,
        }.OfType<string>());
        return new(Landing(Value("landing.rate"), Wind(Value("landing.windFrom"), Value("landing.windSpeed"), trackDeg), draft),
            gates.FirstOrDefault(g => g.Feet == GateFt) is { } gate ? Stable(gate, Value, draft) : null,
            times.Length > 0 ? times : null,
            Value("flight.airTime") is { } air && Value("flight.airTimePlan") is { } airPlan ? $"Air time {Against(air, airPlan)}." : null);
    }

    public static string Rate(double fpm) => Whole(fpm).ToString("N0", CultureInfo.InvariantCulture) + " ft/min";
    public static string G(double g) => g.ToString("0.00", CultureInfo.InvariantCulture) + " G";

    /// <summary>The true ground track of the last miles before the touchdown, or null when the positions don't tell it.</summary>
    public static double? TrackAtTouchdown(IReadOnlyList<TrackRow> rows, DateTimeOffset? touchdown)
    {
        if (touchdown is not { } contact || FinalApproach.From(rows, contact) is not { Points: { Count: > 1 } points }) return null;
        var placed = points.Where(p => p.DistanceNm <= TrackFromNm && p.Row.Sample is { Latitude: not null, Longitude: not null }).ToList();
        if (placed.Count < 2 || placed[0].DistanceNm - placed[^1].DistanceNm < TrackAtLeastNm) return null;
        var (from, to) = (placed[0].Row.Sample, placed[^1].Row.Sample);
        return Geo.BearingDeg(from.Latitude!.Value, from.Longitude!.Value, to.Latitude!.Value, to.Longitude!.Value);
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

    private static string? Stable(GateView gate, Func<string, double?> value, ScoreDraft draft)
    {
        if (gate.Stable is not { } stable) return null;
        var at = $"{gate.Feet.ToString("N0", CultureInfo.InvariantCulture)} ft";
        if (stable) return $"Stable at {at}.";
        double Of(string name) => value($"gate{gate.Feet}.{name}") ?? 0;
        var why = gate.Checks.First(c => c.Ok == false).Id switch
        {
            "speed" => Math.Abs(Of("speedChange")) > draft.SpeedChangeKt
                ? $"speed moved by {Whole(Math.Abs(Of("speedChange")))} kt" : $"speed varied by {Whole(Of("speedSpread"))} kt",
            "sink" => $"sinking at {Rate(Of("sink"))}",
            "sinkSteady" => $"sink rate varied by {Rate(Of("sinkSpread"))}",
            "flaps" => "flaps not yet set for landing",
            "gear" => "gear not down",
            _ => Math.Abs(Of("glideSlope")) > draft.NeedleShare ? "off the glide path" : "off the centreline",
        };
        return $"Not yet stable at {at}: {why}.";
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

    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
