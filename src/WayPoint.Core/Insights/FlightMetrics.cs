using WayPoint.Core.Airports;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Insights;

/// <summary>
/// What is measured of a completed flight, from its stored rows, stages, events and plan alone. No verdict and no
/// points: those are worked out from these each time.
/// </summary>
public static class FlightMetrics
{
    /// <summary>Stored with each value. A change to how one is worked out needs a new name, so old ones are redone.</summary>
    public const string Method = "metrics 4";

    public const string GoArounds = "approach.goArounds";
    public static IReadOnlyList<int> Gates { get; } = [1000, 500];

    private const string Track = "track", Plan = "plan", Both = "track+plan", Runways = "track+runways", Briefing = "briefing";
    private const double GlideSlopeStop = 119, LocaliserStop = 127;
    private const double StretchSeconds = 30;
    private const double AtAirportNm = 1;
    private const double SlowestKt = 100;

    /// <param name="planUnread">There is a plan, and it can't be read now.</param>
    /// <param name="runways">Null: no runway is known.</param>
    /// <param name="briefing">Null: nothing of what was told is kept with this flight.</param>
    public static IReadOnlyList<Metric> From(StoredFlight flight, IReadOnlyList<TrackRow> rows, IReadOnlyList<EventRow> events, PlanSummary? plan, bool planUnread = false,
        RunwayDirectory? runways = null, BriefingRecord? briefing = null)
    {
        var noPlan = planUnread ? Reasons.PlanUnread : Reasons.NoPlan;
        var metrics = new List<Metric>();
        // Times to the millisecond, as the file keeps them: live and from the file are then the same.
        rows = rows.Select(r => r with { At = Millisecond(r.At) }).ToList();
        var figures = FlightFigures.From(rows, flight.Stages);
        var view = figures.View(flight);
        var timeline = new Timeline(rows, events);
        var touchdown = view.Touchdown;
        var noTouchdown = NoTouchdown(flight, view);
        var final = touchdown is null ? null : FinalApproach.From(rows, touchdown.At);

        // 1,000 ft, or where the final approach starts, to just after the contact.
        string? landingFault = null;
        if (touchdown is not null && final is { Points.Count: > 0 })
        {
            var begins = final.Points[final.Crossing(1000) ?? 0].Row.At;
            landingFault = timeline.Fault(begins, touchdown.At.AddSeconds(2));
        }
        var flightFault = view.TakeOffAt is { } off && view.LandedAt is { } on ? timeline.Fault(off, on) : null;

        void Add(string key, string? unit, string sources, Confidence confidence, double? value, string reason, string? fault)
        {
            var why = fault ?? (value is null ? reason : null);
            metrics.Add(why is null
                ? new(key, value, unit, confidence, null, Method, sources)
                : new(key, null, unit, Confidence.CantTell, why, Method, sources));
        }

        void Landing(string key, string unit, double? value, string reason = Reasons.NotRecorded) =>
            Add("landing." + key, unit, Track, Confidence.Measured, value, touchdown is null ? noTouchdown : reason,
                touchdown is null ? null : landingFault);

        Landing("rate", "ft/min", touchdown?.RateFpm);
        // The sim's pitch is negative with the nose up.
        Landing("pitch", "°", -touchdown?.PitchDeg);
        Landing("bank", "°", touchdown?.BankDeg);
        Landing("g", "g", touchdown?.PeakG);
        Landing("windFrom", "°", touchdown?.WindFromDeg, Reasons.NoWind);
        Landing("windSpeed", "kt", touchdown?.WindSpeedKt, Reasons.NoWind);
        Landing("speed", "kt", final?.ContactSpeedKt);

        var (runway, noRunway) = touchdown is null ? (null, noTouchdown) : RunwayMatch.Of(rows, timeline, touchdown, runways ?? RunwayDirectory.Empty);
        var noPlace = runway?.NoPlace ?? Reasons.NotRecorded;
        void OnRunway(string key, string unit, double? value, string reason) =>
            Add(key, unit, Runways, Confidence.Computed, value, noRunway ?? reason, null);
        // The wind is from true north, as the runway's heading is.
        double? Wind(Func<double, double, double, double> part) => runway is not null && touchdown is { WindFromDeg: { } from, WindSpeedKt: { } speed }
            ? part(from, speed, runway.HeadingDeg) : null;
        OnRunway(MetricKeys.LandingRunway, "code", runway?.Code, Reasons.NoRunwayMatch);
        OnRunway(MetricKeys.LandingPoint, "ft", runway?.Place?.PointFt, noPlace);
        OnRunway(MetricKeys.LandingCentreline, "ft", runway?.Place?.CentrelineFt, noPlace);
        OnRunway(MetricKeys.LandingCrosswind, "kt", Wind(WindParts.Across), Reasons.NoWind);
        OnRunway(MetricKeys.LandingHeadwind, "kt", Wind((from, speed, heading) => -Along(from, speed, heading)), Reasons.NoWind);
        OnRunway(MetricKeys.LandingExact, "exact", runway?.Place is { } place ? (place.Exact ? 1 : 0) : null, noPlace);

        // A gap or a faster sim before it changes neither the time nor the place at the contact.
        var contact = touchdown is null ? null : rows.LastOrDefault(r => r.At <= touchdown.At)?.Sample;
        Add(MetricKeys.LandingSunHeight, "°", Track, Confidence.Computed,
            contact is { SimTimeUtc: { } time, Latitude: { } lat, Longitude: { } lon } ? Math.Round(SunHeight.Of(lat, lon, time), 2) : null, touchdown is null ? noTouchdown : Reasons.NotRecorded, null);

        foreach (var feet in Gates)
            Gate(metrics, feet, rows, final, touchdown is null ? noTouchdown : null, landingFault);

        var gate = final?.Crossing(1000);
        Add(MetricKeys.GateAltimeter, "hPa", Track, Confidence.Measured, gate is { } crossing ? final!.Points[crossing].Row.Sample.AltimeterHpa : null,
            touchdown is null ? noTouchdown : final is null || gate is not null ? Reasons.NotRecorded : Reasons.BeganBelow, landingFault);

        // Go-arounds: a climb that follows an approach.
        var abandoned = Abandoned(flight.Stages);
        var firstApproach = flight.Stages.FirstOrDefault(s => s.Stage == FlightStage.Approach);
        var approachFault = firstApproach is not null && touchdown is not null
            ? timeline.Fault(firstApproach.At ?? firstApproach.NoticedAt, touchdown.At) : null;
        Add(GoArounds, "count", Track, Confidence.Computed, abandoned.Count, Reasons.NotRecorded, approachFault);

        var loop = abandoned.Count == 0 ? (Seconds: 0d, From: (DateTimeOffset?)null, To: (DateTimeOffset?)null)
            : Loop(abandoned[0], rows, final, timeline);

        void Flight(string key, string? unit, string sources, Confidence confidence, double? value, string reason) =>
            Add("flight." + key, unit, sources, confidence, value, reason, flightFault);

        double? Minutes(DateTimeOffset? from, DateTimeOffset? to) =>
            from is { } a && to is { } b ? timeline.Seconds(a, b) / 60 : null;

        var noAirTime = view.TakeOffAt is null ? Reasons.NoTakeOff : noTouchdown;
        var airTime = loop.Seconds is { } taken ? Minutes(view.TakeOffAt, view.LandedAt) - taken / 60 : null;
        Flight("airTime", "min", Track, Confidence.Computed, airTime, loop.Seconds is null ? Reasons.GoAroundTime : noAirTime);

        var times = plan?.Times;
        var planned = times is { EstOff: { } estOff, EstOn: { } estOn } && estOn > estOff ? (estOn - estOff).TotalMinutes
            : times?.EnrouteSeconds / 60;
        var noTimes = plan is null ? noPlan : Reasons.NoPlanTimes;
        Flight("airTimePlan", "min", Plan, Confidence.Planned, planned, noTimes);

        var tailwind = view.TakeOffAt is { } t0 && view.LandedAt is { } t1
            ? Tailwind(rows, timeline, t0, t1, loop.From, loop.To) : null;
        var tailwindPlan = plan is null ? null : PlanTailwind(plan, planned);
        var distance = plan is null ? null : RouteNm(plan);
        double? expected = null;
        var why = planned is null ? noTimes : tailwindPlan is null ? Reasons.NoPlanWind : tailwind is null ? Reasons.NoWind : Reasons.NoPlanTimes;
        if (planned is > 0 and var air && distance is > 0 and var nm && tailwind is { } now && tailwindPlan is { } then)
        {
            var speed = nm / (air / 60);
            var divisor = speed + now - then;
            if (divisor > SlowestKt) expected = air * speed / divisor;
            else why = Reasons.NoWind;
        }
        Flight("airTimeExpected", "min", Both, Confidence.Computed, expected, why);
        Flight("goAroundTime", "min", Track, Confidence.Computed, loop.Seconds / 60, Reasons.GoAroundTime);
        Flight("tailwind", "kt", Track, Confidence.Computed, tailwind, view.TakeOffAt is null || view.LandedAt is null ? noAirTime : Reasons.NoWind);
        Flight("tailwindPlan", "kt", Plan, Confidence.Planned, tailwindPlan, plan is null ? noPlan : Reasons.NoPlanWind);

        var noTops = view.TakeOffAt is null ? Reasons.NoTakeOff : Reasons.NoTops;
        double? PlanTop(string ident) => plan?.Fixes.FirstOrDefault(f => f.Ident == ident)?.SecondsFromTakeOff / 60;
        Flight("topOfClimb", "min", Track, Confidence.Computed, Minutes(view.TakeOffAt, figures.TopOfClimbAt(flight.Stages)), noTops);
        Flight("topOfClimbPlan", "min", Plan, Confidence.Planned, PlanTop("TOC"), noTimes);
        Flight("topOfDescent", "min", Track, Confidence.Computed, Minutes(view.TakeOffAt, figures.TopOfDescentAt(flight.Stages)), noTops);
        Flight("topOfDescentPlan", "min", Plan, Confidence.Planned, PlanTop("TOD"), noTimes);
        var (level, noLevel) = touchdown is null ? (null, noTouchdown) : LevelInDescent.Of(rows, timeline, view.TakeOffAt, figures.TopOfDescentAt(flight.Stages),
            figures.FlownLevelFt(flight.Stages), final?.Points.LastOrDefault()?.Row,
            abandoned.Count == 0 ? null : abandoned[0].Climb.At ?? abandoned[0].Climb.NoticedAt);
        Add(MetricKeys.DescentLevel, "min", Track, Confidence.Computed, level, noLevel ?? Reasons.NotRecorded, null);

        Flight("level", "ft", Track, Confidence.Computed, figures.FlownLevelFt(flight.Stages), Reasons.NoTops);
        var highest = plan?.Fixes.Max(f => f.AltitudeFt);
        Flight("levelPlan", "ft", Plan, Confidence.Planned,
            plan is null ? null : plan.InitialAltitudeFt is { } initial && !(highest > initial) ? initial : highest, noTimes);

        void Late(string key, DateTimeOffset? actual, DateTimeOffset? scheduled, double? takenOut)
        {
            var reason = plan is null ? noPlan : scheduled is null ? Reasons.NoSchedule
                : takenOut is null ? Reasons.GoAroundTime : Reasons.NoTimes;
            var late = actual is { } a && scheduled is { } s ? (a - s).TotalMinutes - takenOut / 60 : null;
            Flight(key, "min", Both, Confidence.Computed, late, reason);
        }
        Late("offBlocksLate", view.OffBlocksAt, times?.SchedOut, 0);
        Late("onBlocksLate", view.OnBlocksAt, times?.SchedIn, loop.Seconds);

        var points = plan is not null && view.TakeOffAt is { } left && view.LandedAt is { } down ? ToldAndMet.WindAlong(plan, rows, left, down).Where(p => p.ToldKt is not null).ToList() : [];
        Flight("windPassed", "share", Both, Confidence.Computed, points.Count == 0 ? null : points.Count(p => p.MetKt is not null) / (double)points.Count,
            plan is null ? noPlan : view.TakeOffAt is null || view.LandedAt is null ? noAirTime : Reasons.NoPlanWind);

        var weather = ToldAndMet.Of(flight, rows, timeline, briefing, plan, planUnread, view, final);
        void Weather(string key, string unit, string sources, Confidence confidence, ToldSide side) =>
            Add(key, unit, sources, confidence, side.Value, side.Reason ?? Reasons.NotRecorded, null);
        Weather(MetricKeys.ToldStorm, "told", Briefing, Confidence.Planned, weather.StormTold);
        Weather(MetricKeys.MetStorm, "met", Briefing, Confidence.Computed, weather.StormMet);
        Weather(MetricKeys.ToldRough, "told", Briefing, Confidence.Planned, weather.RoughTold);
        Weather(MetricKeys.MetRough, "met", Track, Confidence.Computed, weather.RoughMet);

        Add("flight.fuelBurn", "kg", Track, Confidence.Computed, null, Reasons.FuelUnproven, null);
        return metrics;
    }

    /// <summary>Why there is no touchdown, where there is none.</summary>
    internal static string NoTouchdown(StoredFlight flight, FiguresView view) =>
        view.LandedAt is null && flight.Stages.All(s => s.Stage != FlightStage.TaxiIn) ? Reasons.NoTouchdown : Reasons.TouchdownUnseen;

    private static DateTimeOffset Millisecond(DateTimeOffset at) => DateTimeOffset.FromUnixTimeMilliseconds(at.ToUnixTimeMilliseconds());

    /// <summary>The approaches given up, each as its Approach row and the Climb row after it.</summary>
    private static List<(StageRow Approach, StageRow Climb)> Abandoned(IReadOnlyList<StageRow> stages)
    {
        List<(StageRow, StageRow)> given = [];
        StageRow? approach = null;
        foreach (var row in stages)
        {
            if (row.Stage == FlightStage.Approach) approach ??= row;
            else if (row.Stage == FlightStage.Climb && approach is not null)
            {
                given.Add((approach, row));
                approach = null;
            }
        }
        return given;
    }

    /// <summary>
    /// The time the go-arounds took: from the lowest point of the first approach given up to the last time that
    /// altitude is passed going down on the final one. Null seconds when it can't be worked out.
    /// </summary>
    private static (double? Seconds, DateTimeOffset? From, DateTimeOffset? To) Loop(
        (StageRow Approach, StageRow Climb) first, IReadOnlyList<TrackRow> rows, FinalApproach? final, Timeline timeline)
    {
        var from = first.Approach.At ?? first.Approach.NoticedAt;
        var low = rows.Where(r => !r.Paused && r.At >= from && r.At <= first.Climb.NoticedAt && r.Sample.AltitudeFt is not null)
            .MinBy(r => r.Sample.AltitudeFt);
        if (low is null || final is null) return (null, null, null);
        var altitude = low.Sample.AltitudeFt!.Value;
        for (var i = final.Points.Count - 1; i > 0; i--)
        {
            var (before, after) = (final.Points[i - 1].Row, final.Points[i].Row);
            if (before.Sample.AltitudeFt > altitude && after.Sample.AltitudeFt <= altitude && after.At > low.At)
                return (timeline.Seconds(low.At, after.At), low.At, after.At);
        }
        return (null, null, null);
    }

    private static void Gate(List<Metric> metrics, int feet, IReadOnlyList<TrackRow> rows, FinalApproach? final,
        string? noTouchdown, string? fault)
    {
        var draft = ScoreDraft.Current;
        var values = new Dictionary<string, (double? Value, string Reason)>();
        var none = fault ?? noTouchdown;
        List<FinalApproach.Point> window = [];
        if (none is null && final is null) none = Reasons.NotRecorded;
        if (none is null)
        {
            if (final?.Crossing(feet) is not { } crossing) none = Reasons.BeganBelow;
            else
            {
                var time = 0.0;
                for (var i = crossing; i < final.Points.Count; i++)
                {
                    var point = final.Points[i];
                    if (i > crossing) time += Math.Min(2, (point.Row.At - final.Points[i - 1].Row.At).TotalSeconds);
                    if (time > draft.GateWindowSeconds || point.HeightFt < draft.GateFloorFt) break;
                    window.Add(point);
                }
                // The seconds counted, not the clock's: a pause inside the window is not part of it.
                var covered = window.Zip(window.Skip(1)).Sum(p => Math.Min(2, (p.Second.Row.At - p.First.Row.At).TotalSeconds));
                if (covered < draft.GateShortestSeconds) none = Reasons.WindowShort;
            }
        }

        if (none is null)
        {
            var samples = window.Select(p => (p.Row.At, p.Row.Sample)).ToList();
            var (start, end) = (samples[0].At, samples[^1].At);
            var speeds = samples.Select(s => s.Sample.IndicatedSpeedKt).ToList();
            var sinks = samples.Select(s => -s.Sample.VerticalSpeedFpm).ToList();
            double? Mean(Func<DateTimeOffset, bool> when, Func<SimSample, double?> of)
            {
                var part = samples.Where(s => when(s.At)).Select(s => of(s.Sample)).ToList();
                return part.Count == 0 || part.Any(v => v is null) ? null : part.Average();
            }
            var first = Mean(t => (t - start).TotalSeconds < 3, s => s.IndicatedSpeedKt);
            var last = Mean(t => (end - t).TotalSeconds < 3, s => s.IndicatedSpeedKt);
            values["speed"] = (first, Reasons.NotRecorded);
            values["speedChange"] = (last - first, Reasons.NotRecorded);
            values["speedSpread"] = (speeds.Any(v => v is null) ? null : speeds.Max() - speeds.Min(), Reasons.NotRecorded);
            values["sink"] = (Mean(t => (t - start).TotalSeconds < 10, s => -s.VerticalSpeedFpm), Reasons.NotRecorded);
            values["sinkSpread"] = (sinks.Any(v => v is null) ? null : sinks.Max() - sinks.Min(), Reasons.NotRecorded);

            var atGate = window[0].Row.Sample;
            var contact = final!.Points[^1].Row.Sample;
            var flaps = Undriven(rows, s => s.FlapsIndex);
            values["flapsOff"] = flaps is null && atGate.FlapsIndex is { } f && contact.FlapsIndex is { } landing
                ? (Math.Abs(landing - f), "") : (null, flaps ?? Reasons.NotRecorded);
            var gear = Undriven(rows, s => s.GearDown);
            values["gear"] = gear is null && atGate.GearDown is { } down
                ? (down ? 1 : 0, "") : (null, gear ?? Reasons.NotRecorded);

            var needles = Needles(samples.Select(s => s.Sample).ToList());
            values["glideSlope"] = (needles.GlideSlope, needles.Reason);
            values["localiser"] = (needles.Localiser, needles.Reason);
        }

        foreach (var (name, unit) in new[]
        {
            ("speed", "kt"), ("speedChange", "kt"), ("speedSpread", "kt"), ("sink", "ft/min"), ("sinkSpread", "ft/min"),
            ("flapsOff", "steps"), ("gear", "down"), ("glideSlope", "share"), ("localiser", "share"),
        })
        {
            var (value, reason) = none is null ? values[name] : (null, none);
            var key = $"gate{feet}.{name}";
            metrics.Add(value is null
                ? new(key, null, unit, Confidence.CantTell, reason, Method, Track)
                : new(key, value, unit, Confidence.Computed, null, Method, Track));
        }
    }

    /// <summary>
    /// A variable the aircraft doesn't drive reads the same all flight, as if it were set: why its values say
    /// nothing, or null where it moved.
    /// </summary>
    internal static string? Undriven<T>(IReadOnlyList<TrackRow> rows, Func<SimSample, T?> of) where T : struct =>
        rows.Select(r => of(r.Sample)).Where(v => v is not null).Distinct().Count() switch
        {
            0 => Reasons.NotRecorded,
            1 => Reasons.NeverMoved,
            _ => null,
        };

    /// <summary>
    /// The NAV 1 needles over a gate's window, each as the share of its full travel where it was furthest from the
    /// middle. The glide slope's is positive with the aircraft below the path.
    /// </summary>
    private static (double? GlideSlope, double? Localiser, string Reason) Needles(IReadOnlyList<SimSample> window)
    {
        (double?, double?, string) None(string reason) => (null, null, reason);
        if (window.Any(s => s.GlideSlopeNeedle is null || s.LocaliserNeedle is null || s.HasGlideSlope is null)) return None(Reasons.NotRecorded);
        if (window.Any(s => s.HasGlideSlope == false) || window.All(s => s.GlideSlopeNeedle == 0 && s.LocaliserNeedle == 0))
            return None(Reasons.NoGlideSlope);
        if (window.Any(s => Math.Abs(s.GlideSlopeNeedle!.Value) >= GlideSlopeStop || Math.Abs(s.LocaliserNeedle!.Value) >= LocaliserStop))
            return None(Reasons.NeedleAtStop);
        return (window.Select(s => s.GlideSlopeNeedle!.Value).MaxBy(Math.Abs) / GlideSlopeStop,
            window.Select(s => s.LocaliserNeedle!.Value).MaxBy(Math.Abs) / LocaliserStop, "");
    }

    /// <summary>A wind from <paramref name="from"/> along a course, both from true north: negative is headwind.</summary>
    internal static double Along(double from, double speed, double course) => -speed * Math.Cos((from - course) * Math.PI / 180);

    /// <summary>
    /// The recorded wind along the track, over stretches of about 30 s weighted by unpaused time. Null when less
    /// than the draft's share of the air time has it.
    /// </summary>
    private static double? Tailwind(IReadOnlyList<TrackRow> rows, Timeline timeline, DateTimeOffset takeOff, DateTimeOffset landed,
        DateTimeOffset? loopFrom, DateTimeOffset? loopTo)
    {
        var air = timeline.Seconds(takeOff, landed) - (loopFrom is { } a && loopTo is { } b ? timeline.Seconds(a, b) : 0);
        var (sum, covered) = (0d, 0d);
        List<TrackRow> stretch = [];

        void Close()
        {
            if (stretch.Count > 1 && stretch[0].Sample is { Latitude: { } lat1, Longitude: { } lon1 }
                && stretch[^1].Sample is { Latitude: { } lat2, Longitude: { } lon2 } && Geo.DistanceNm(lat1, lon1, lat2, lon2) > 0.1)
            {
                var course = Geo.BearingDeg(lat1, lon1, lat2, lon2);
                var winds = stretch.Where(r => r.Sample is { WindFromDeg: not null, WindSpeedKt: not null }).ToList();
                if (winds.Count > 0)
                {
                    var seconds = timeline.Seconds(stretch[0].At, stretch[^1].At);
                    sum += seconds * winds.Average(r => Along(r.Sample.WindFromDeg!.Value, r.Sample.WindSpeedKt!.Value, course));
                    covered += seconds * winds.Count / stretch.Count;
                }
            }
            stretch.Clear();
        }

        foreach (var row in rows)
        {
            if (row.At < takeOff || row.At > landed) continue;
            if (row.Paused || (row.At > loopFrom && row.At < loopTo) || (stretch.Count > 0 && (row.At - stretch[^1].At).TotalSeconds > 10))
            {
                Close();
                continue;
            }
            stretch.Add(row);
            if ((row.At - stretch[0].At).TotalSeconds >= StretchSeconds)
            {
                Close();
                stretch.Add(row);
            }
        }
        Close();
        return air > 0 && covered >= ScoreDraft.Current.WindCoverage * air ? sum / covered : null;
    }

    /// <summary>Each leg with the wind at its end fix, weighted by the leg's time.</summary>
    private static double? PlanTailwind(PlanSummary plan, double? airMinutes)
    {
        var (sum, covered) = (0d, 0d);
        var (lat, lon, at) = (plan.Origin.Lat, plan.Origin.Lon, (double?)0);
        foreach (var fix in plan.Fixes)
        {
            if (lat is { } y && lon is { } x && fix is { SecondsFromTakeOff: { } to, WindFromDeg: { } from, WindSpeedKt: { } speed }
                && at is { } since && to > since)
            {
                sum += (to - since) * Along(from, speed, Geo.BearingDeg(y, x, fix.Lat, fix.Lon));
                covered += to - since;
            }
            (lat, lon, at) = (fix.Lat, fix.Lon, fix.SecondsFromTakeOff);
        }
        return airMinutes is > 0 and var air && covered >= ScoreDraft.Current.WindCoverage * air * 60 ? sum / covered : null;
    }

    /// <summary>The plan's route with both airports, where they have positions.</summary>
    private static double? RouteNm(PlanSummary plan)
    {
        var points = plan.Fixes.Select(f => (f.Lat, f.Lon)).ToList();
        if (plan.Origin is { Lat: { } oy, Lon: { } ox } && (points.Count == 0 || Geo.DistanceNm(oy, ox, points[0].Lat, points[0].Lon) > AtAirportNm))
            points.Insert(0, (oy, ox));
        if (plan.Destination is { Lat: { } dy, Lon: { } dx } && (points.Count == 0 || Geo.DistanceNm(dy, dx, points[^1].Lat, points[^1].Lon) > AtAirportNm))
            points.Add((dy, dx));
        var nm = points.Zip(points.Skip(1)).Sum(leg => Geo.DistanceNm(leg.First.Lat, leg.First.Lon, leg.Second.Lat, leg.Second.Lon));
        return nm > 0 ? nm : null;
    }
}
