using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Insights;

/// <param name="EarlierOnType">Completed flights on the type before this one.</param>
/// <param name="Type">The type as the logbook groups it: its limit judges the G at touchdown.</param>
/// <param name="On">The flight's plugins: they say whether it was on a network, and whether an airline gave its times.</param>
/// <param name="PlaceCounts">The flight began in 1.0.16 or later. Only then does the place on the runway count: no older score changes.</param>
/// <param name="SceneryBeside">The scenery of the runway does not fit the list: how far off the centreline can't be told, so it does not count.</param>
public sealed record ScoreContext(int EarlierOnType, FlightPlugins On, bool HasPlan, string? Type, bool PlanUnread = false, bool PlaceCounts = false, bool SceneryBeside = false)
{
    /// <param name="started">The flight's first sample.</param>
    /// <param name="since">When the book came to 1.0.16. Null: the file can't say, and the place doesn't count.</param>
    public static bool Counts(DateTimeOffset started, DateTimeOffset? since) => started >= since;
}

/// <param name="State">scored, partsOnly or none.</param>
/// <param name="Counted">Parts that could be measured, of <paramref name="Of"/>.</param>
public sealed record ScoreView(string Id, string State, int? Number, int Counted, int Of, IReadOnlyList<PartView> Parts);

/// <param name="Points">Null: left out, with <paramref name="Reason"/>.</param>
/// <param name="Missing">What a counted part could not look at.</param>
public sealed record PartView(string Id, double Max, double? Points, string? Reason, IReadOnlyList<string> Missing);

/// <param name="Stable">Null when speed or sink rate can't be told, with <paramref name="Reason"/>.</param>
public sealed record GateView(int Feet, bool? Stable, string? Reason, IReadOnlyList<CheckedView> Checks);

public sealed record CheckedView(string Id, bool? Ok, string? Reason);

/// <summary>The two scores and the gates, from metrics and the draft's numbers alone.</summary>
public static class FlightScores
{
    private sealed class Values(IReadOnlyList<Metric> metrics)
    {
        private readonly Dictionary<string, Metric> _metrics = metrics.ToDictionary(m => m.Key);
        public double? this[string key] => _metrics.GetValueOrDefault(key)?.Value;
        public string Why(string key) => _metrics.GetValueOrDefault(key)?.Reason ?? Reasons.NotRecorded;
        /// <summary>Why the first of these that can't be told can't be.</summary>
        public string FirstWhy(params string[] keys) => Why(keys.FirstOrDefault(k => this[k] is null) ?? keys[0]);
    }

    /// <summary>The verdicts at 1,000 and 500 ft: the one judgement the score, the page, the notes and the history use.</summary>
    public static IReadOnlyList<GateView> Gates(IReadOnlyList<Metric> metrics, ScoreDraft draft)
    {
        var values = new Values(metrics);
        return FlightMetrics.Gates.Select(feet =>
        {
            CheckedView Check(string id, Func<double[], bool> ok, params string[] names)
            {
                var keys = names.Select(n => $"gate{feet}.{n}").ToArray();
                return keys.Any(k => values[k] is null) ? new(id, null, values.FirstWhy(keys))
                    : new(id, ok(keys.Select(k => values[k]!.Value).ToArray()), null);
            }
            List<CheckedView> checks =
            [
                Check("speed", v => Math.Abs(v[0]) <= draft.SpeedChangeKt && v[1] <= draft.SpeedSpreadKt, "speedChange", "speedSpread"),
                Check("sink", v => v[0] <= draft.SinkFpm, "sink"),
                Check("sinkSteady", v => v[0] <= draft.SinkSpreadFpm, "sinkSpread"),
                Check("flaps", v => v[0] == 0, "flapsOff"),
                Check("gear", v => v[0] == 1, "gear"),
                Check("path", v => Math.Abs(v[0]) <= draft.NeedleShare && Math.Abs(v[1]) <= draft.NeedleShare, "glideSlope", "localiser"),
            ];
            // Speed and sink rate have to be there; the rest is judged when it can be read.
            var needed = checks.Take(3).FirstOrDefault(c => c.Ok is null);
            return needed is null
                ? new GateView(feet, checks.All(c => c.Ok != false), null, checks)
                : new GateView(feet, null, needed.Reason, checks);
        }).ToList();
    }

    public static (ScoreView Landing, ScoreView Flight) From(IReadOnlyList<Metric> metrics, ScoreContext context, ScoreDraft draft)
    {
        var values = new Values(metrics);
        ScoreView Score(string id, params PartView[] parts)
        {
            var counted = parts.Where(p => p.Points is not null).ToList();
            var weights = counted.Sum(p => p.Max);
            var state = counted.Count == 0 || weights <= 0 ? "none"
                : context.EarlierOnType < draft.FlightsBeforeScore ? "partsOnly" : "scored";
            int? number = state == "scored"
                ? (int)Math.Round(Math.Round(counted.Sum(p => p.Points!.Value) / weights * 100, 9), MidpointRounding.AwayFromZero) : null;
            return new(id, state, number, counted.Count, parts.Length, parts);
        }

        return (Score("landing", Stable(metrics, draft), AtTouchdown(values, context.Type, draft), Attitude(values, draft),
                Aiming(values, context, draft), Centreline(values, context, draft)),
            Score("flight", FlewPlan(values, draft), AirTime(values, draft), OnTime(values, context, draft),
                LeftOut("fuel", draft.FuelWeight, values.Why("flight.fuelBurn"))));
    }

    private static PartView LeftOut(string id, double max, string reason) => new(id, max, null, reason, []);
    private static PartView Counted(string id, double max, double share, IReadOnlyList<string>? missing = null) =>
        new(id, max, max * share, null, missing ?? []);

    private static PartView Stable(IReadOnlyList<Metric> metrics, ScoreDraft draft)
    {
        var gates = Gates(metrics, draft);
        var told = gates.Where(g => g.Stable is not null).ToList();
        if (told.Count == 0) return LeftOut("stable", draft.StableWeight, gates[0].Reason!);
        // Only what no judged gate could tell: a gate's own "can't tell" is on its row.
        var missing = told[0].Checks.Where(c => told.All(g => g.Checks.Single(x => x.Id == c.Id).Ok is null)).Select(c => c.Id)
            .Concat(gates.Where(g => g.Stable is null).Select(g => $"gate{g.Feet}")).ToList();
        return Counted("stable", draft.StableWeight, (double)told.Count(g => g.Stable == true) / told.Count, missing);
    }

    /// <summary>By the G. A landing without one is judged by its rate, and "g" is missing then.</summary>
    private static PartView AtTouchdown(Values values, string? type, ScoreDraft draft)
    {
        if (Touchdown.Judge(values["landing.g"], type).G is { } g)
            return Counted("touchdown", draft.TouchdownWeight, Touchdown.Share(g, Touchdown.LimitOf(type)));
        if (values["landing.rate"] is not { } rate) return LeftOut("touchdown", draft.TouchdownWeight, values.Why("landing.rate"));
        var outside = Math.Max(0, Math.Max(draft.BandFromFpm - rate, rate - draft.BandToFpm));
        return Counted("touchdown", draft.TouchdownWeight, Math.Max(0, 1 - outside / draft.RateFalloffFpm), ["g"]);
    }

    private static PartView Attitude(Values values, ScoreDraft draft)
    {
        var limits = new (string Id, string Key, Func<double, bool> Inside)[]
        {
            ("pitch", "landing.pitch", v => v >= draft.PitchMinDeg && v <= draft.PitchMaxDeg),
            ("bank", "landing.bank", v => Math.Abs(v) <= draft.BankMaxDeg),
        };
        var told = limits.Where(l => values[l.Key] is not null).ToList();
        if (told.Count == 0) return LeftOut("attitude", draft.AttitudeWeight, values.Why("landing.pitch"));
        return Counted("attitude", draft.AttitudeWeight, (double)told.Count(l => l.Inside(values[l.Key]!.Value)) / told.Count,
            limits.Except(told).Select(l => l.Id).ToList());
    }

    private static PartView Aiming(Values values, ScoreContext context, ScoreDraft draft)
    {
        if (!context.PlaceCounts) return LeftOut("aiming", draft.AimingWeight, Reasons.Before1016);
        if (values[MetricKeys.LandingPoint] is not { } point) return LeftOut("aiming", draft.AimingWeight, values.Why(MetricKeys.LandingPoint));
        var about = values[MetricKeys.LandingExact] == 1 ? 0 : RunwayMatch.AboutAlongFt;
        return Counted("aiming", draft.AimingWeight, point < draft.AimingFullFromFt
            ? Within(draft.AimingFullFromFt - point, about, draft.AimingFullFromFt - draft.AimingNoneFromFt + about)
            : Within(point - draft.AimingFullToFt, about, draft.AimingNoneToFt - draft.AimingFullToFt + about));
    }

    private static PartView Centreline(Values values, ScoreContext context, ScoreDraft draft)
    {
        if (!context.PlaceCounts) return LeftOut("centreline", draft.CentrelineWeight, Reasons.Before1016);
        if (values[MetricKeys.LandingCentreline] is not { } off)
            return LeftOut("centreline", draft.CentrelineWeight, values.Why(MetricKeys.LandingCentreline));
        if (context.SceneryBeside) return LeftOut("centreline", draft.CentrelineWeight, Reasons.SceneryBeside);
        var about = values[MetricKeys.LandingExact] == 1 ? 0 : RunwayMatch.AboutAcrossFt;
        return Counted("centreline", draft.CentrelineWeight, Within(Math.Abs(off), draft.CentrelineFullFt + about, draft.CentrelineNoneFt + about));
    }

    private static PartView FlewPlan(Values values, ScoreDraft draft)
    {
        double? Top(string key) => values[$"flight.{key}"] is { } flown && values[$"flight.{key}Plan"] is { } plan
            ? Math.Max(0, 1 - draft.TopLossPerMinute * Math.Floor(Math.Abs(flown - plan))) : null;
        double? level = values["flight.level"] is { } at && values["flight.levelPlan"] is { } planned
            ? Math.Max(0, 1 - draft.LevelLossPer1000Ft * Math.Ceiling(Math.Max(0, Math.Abs(at - planned) - draft.LevelAsPlannedFt) / 1000))
            : null;
        var thirds = new (string Id, double? Share, string[] Keys)[]
        {
            ("climb", Top("topOfClimb"), ["flight.topOfClimbPlan", "flight.topOfClimb"]),
            ("descent", Top("topOfDescent"), ["flight.topOfDescentPlan", "flight.topOfDescent"]),
            ("levels", level, ["flight.levelPlan", "flight.level"]),
        };
        var told = thirds.Where(t => t.Share is not null).ToList();
        return told.Count < draft.PlanThirdsNeeded
            ? LeftOut("plan", draft.PlanWeight, values.FirstWhy(thirds.First(t => t.Share is null).Keys))
            : Counted("plan", draft.PlanWeight, told.Average(t => t.Share!.Value), thirds.Except(told).Select(t => t.Id).ToList());
    }

    /// <summary>1 within <paramref name="full"/>, 0 from <paramref name="zero"/>, a straight line between.</summary>
    private static double Within(double off, double full, double zero) =>
        off <= full ? 1 : off >= zero ? 0 : (zero - off) / (zero - full);

    private static PartView AirTime(Values values, ScoreDraft draft)
    {
        if (values["flight.airTime"] is not { } time || values["flight.airTimeExpected"] is not { } expected)
            return LeftOut("airTime", draft.AirTimeWeight, values.FirstWhy("flight.airTimeExpected", "flight.airTime"));
        var full = Math.Max(draft.AirTimeFullShare * expected, draft.AirTimeFullMinutes);
        return Counted("airTime", draft.AirTimeWeight, Within(Math.Abs(time - expected), full, draft.AirTimeZeroShare * expected));
    }

    private static PartView OnTime(Values values, ScoreContext context, ScoreDraft draft)
    {
        // Online, the times are ATC's as much as the pilot's; without an airline offline, the pilot picks them.
        if (context.On.Online) return LeftOut("onTime", draft.OnTimeWeight, Reasons.Online);
        if (!context.On.Booked) return LeftOut("onTime", draft.OnTimeWeight, Reasons.NoSchedule);
        if (!context.HasPlan) return LeftOut("onTime", draft.OnTimeWeight, context.PlanUnread ? Reasons.PlanUnread : Reasons.NoPlan);
        var halves = new (string Id, string Key)[] { ("offBlocks", "flight.offBlocksLate"), ("onBlocks", "flight.onBlocksLate") };
        var told = halves.Where(h => values[h.Key] is not null).ToList();
        return told.Count == 0 ? LeftOut("onTime", draft.OnTimeWeight, values.Why(halves[0].Key))
            : Counted("onTime", draft.OnTimeWeight,
                told.Average(h => Within(Math.Abs(values[h.Key]!.Value), draft.OnTimeFullMinutes, draft.OnTimeZeroMinutes)),
                halves.Except(told).Select(h => h.Id).ToList());
    }
}
