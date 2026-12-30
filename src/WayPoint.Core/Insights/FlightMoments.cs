using System.Text.Json.Serialization;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Insights;

/// <summary>What was so at each minute of a flight. No place is in it.</summary>
/// <param name="From">Dispatch, else off blocks, else the first sample. Every minute here counts from it.</param>
/// <param name="To">On stand, else the last sample.</param>
/// <param name="Every">Minutes from one row to the next: 1, or more for a flight too long for that.</param>
/// <param name="Rows">In order: each such minute, <paramref name="To"/>, and the moments of <see cref="MomentName"/>. No two have the same minute.</param>
/// <param name="Phases">The stages and steps of the rows, each once: <see cref="Moment.Phase"/> counts into it from 0. So a long flight stays small.</param>
/// <param name="Atc">The same for the ATC and <see cref="Moment.Atc"/>.</param>
/// <param name="Reason">Why no row has a value of a sample: the recording can't be read. Null: it was read.</param>
public sealed record MomentsView(string Id, DateTimeOffset From, DateTimeOffset To, int Every, IReadOnlyList<Moment> Rows, IReadOnlyList<MomentPhase> Phases, IReadOnlyList<AtcMoment> Atc,
    MomentMarks Marks, TouchdownWind Touchdown, RoughMoments Rough, string? Reason);

/// <summary>One minute. Its phase and its ATC stand without a sample too. The rest is of the newest sample, at most ten seconds old; null is "can't tell".</summary>
/// <param name="Height">Feet above sea level, to 100.</param>
/// <param name="Speed">Over the ground, whole knots.</param>
/// <param name="Wind">Whole knots, and its two parts against the way flown: <paramref name="Along"/> plus from behind, <paramref name="Across"/> plus from the left. The parts are null where the way can't be told.</param>
/// <param name="Plan">The plan's wind along the way at the nearest point of its route that was passed. Null: none within 25 NM, or none to tell.</param>
public sealed record Moment(double Minute, int Phase, double? Height, bool? Ground, double? Speed, double? Wind, double? Along, double? Across, double? Plan, int Atc)
{
    /// <summary>The moment this row is, to the second. Null and not sent: a minute between them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MomentName? Name { get; init; }
}

/// <summary>A moment that was seen and has a row of its own.</summary>
public enum MomentName { OffBlocks, TakeOff, Touchdown, OnStand }

/// <param name="Stage">Null: can't tell.</param>
/// <param name="Step">Between Dispatch and off blocks: a step of <see cref="EveningAccount.Split"/>. Null at any other time.</param>
public sealed record MomentPhase(FlightStage? Stage, string? Step);

/// <param name="State">station, noneSeen, unknown (the network could not be read), or notKept (offline, before off blocks, or before 1.0.16).</param>
/// <param name="Kind">Of a station, as its callsign and its name. No person is in it.</param>
public sealed record AtcMoment(string State, AtcKind? Kind, string? Callsign, string? Name);

/// <summary>When it was, in minutes from the first row to a tenth. Null: can't tell.</summary>
/// <param name="Descent">The start of the descent.</param>
/// <param name="Gate">1,000 ft above the touchdown point on the last approach.</param>
public sealed record MomentMarks(double? OffBlocks, double? TakeOff, double? Descent, double? Gate, double? Touchdown, double? OnBlocks);

/// <summary>The wind at the touchdown against the runway's true heading, with the signs of <see cref="Moment"/>.</summary>
/// <param name="Reason">Why there are no parts; null when there are, and while they are still to come.</param>
public sealed record TouchdownWind(double? Wind, double? Along, double? Across, string? Reason);

/// <summary>Rough air on the way, told and met.</summary>
/// <param name="Stretch">The stretch that was told. Null: none, or its place is not kept.</param>
/// <param name="Told">Whether any was told, and <paramref name="Came"/> whether it came, as <see cref="ToldAndMet"/> has them.</param>
/// <param name="Met">Every stretch that was met.</param>
public sealed record RoughMoments(MinuteSpan? Stretch, ToldSide Told, ToldSide Came, IReadOnlyList<RoughMet> Met);
public sealed record MinuteSpan(double From, double To);
/// <param name="Told">1: it was told. 0: it came and was not told. Null with a reason: can't tell.</param>
public sealed record RoughMet(double From, double To, double PeakG, ToldSide Told);

/// <summary>A flight minute by minute, from its stages, its steps before off blocks, its samples and its ATC. Pure.</summary>
public static class FlightMoments
{
    /// <summary>A sample older than this says nothing of a minute.</summary>
    internal const double SampleSeconds = 10;

    /// <param name="track">Null: it can't be read.</param>
    /// <param name="briefing">Null: nothing of what was told is kept with this flight.</param>
    public static MomentsView Of(BookRow row, StoredFlight flight, PlanSummary? plan, bool planUnread, BriefingRecord? briefing, IReadOnlyList<TrackRow>? track, IReadOnlyList<EventRow> events)
    {
        var rows = track ?? [];
        var (offBlocks, takeOff, landed, onBlocks) = FlightFigures.Times(flight.Stages);
        var from = Min(flight.Start?.At, offBlocks) ?? flight.StartedAt;
        var to = onBlocks ?? rows.LastOrDefault()?.At ?? flight.EndedAt ?? from;
        if (to < from) to = from;
        double Minute(DateTimeOffset at) => Tenth((at - from).TotalMinutes);
        double? When(DateTimeOffset? at) => at is { } a ? Minute(a) : null;

        var whole = (to - from).TotalMinutes;
        // Five are left: for the first row, for the end and for the moments before it.
        var every = Math.Max(1, (int)Math.Ceiling(whole / (InsightsRules.MomentRows - 5)));
        // By the minute as it is sent. Within the same tenth the end stands for a whole minute, a moment for both, and the later of two moments for the earlier.
        SortedDictionary<double, (DateTimeOffset At, MomentName? Name)> moments = [];
        for (var m = 0; m <= whole; m += every) moments[m] = (from.AddMinutes(m), null);
        moments[Tenth(whole)] = (to, null);
        foreach (var (seen, name) in new[] { (offBlocks, MomentName.OffBlocks), (takeOff, MomentName.TakeOff), (landed, MomentName.Touchdown), (onBlocks, MomentName.OnStand) })
            if (seen is { } at && at >= from && at <= to) moments[Minute(at)] = (at, name);

        var pieces = EveningAccount.Split(row.Flight);
        var air = new Samples(rows, plan, takeOff, landed);
        List<MomentPhase> phases = [];
        List<AtcMoment> atc = [];
        var all = moments.Select(row =>
        {
            var ((at, name), m) = (row.Value, (row.Value.At - from).TotalMinutes);
            var step = at < offBlocks ? pieces.FirstOrDefault(p => p.From <= m && m < p.To)?.Kind : null;
            return air.At(at) with { Minute = row.Key, Name = name, Phase = Known(phases, new(StageAt(flight.Stages, offBlocks, at), step)), Atc = Known(atc, AtcAt(flight.Atc, at)) };
        }).ToList();

        var figures = track is null ? FlightFigures.Unreadable : FlightFigures.From(rows, flight.Stages);
        var view = figures.View(flight);
        var final = view.Touchdown is { } contact ? FinalApproach.From(rows, contact.At) : null;
        var gate = final?.Crossing(1000) is { } crossing ? final.Points[crossing].Row.At : (DateTimeOffset?)null;
        return new(flight.Id, from, to, every, all, phases, atc,
            new(When(offBlocks), When(takeOff), When(figures.TopOfDescentAt(flight.Stages)), When(gate), When(view.Touchdown?.At ?? landed), When(onBlocks)),
            WindAt(row), track is null ? new(null, new(null, Reasons.Unreadable), new(null, Reasons.Unreadable), [])
                : RoughOf(ToldAndMet.Of(flight, rows, new(rows, events), briefing, plan, planUnread, view, final), briefing?.Rough, at => Minute(at < from ? from : at > to ? to : at)),
            track is null ? Reasons.Unreadable : null);
    }

    /// <summary>Which of the list it is; a new one is added.</summary>
    private static int Known<T>(List<T> all, T one)
    {
        if (all.IndexOf(one) is >= 0 and var at) return at;
        all.Add(one);
        return all.Count - 1;
    }

    private static DateTimeOffset? Min(DateTimeOffset? a, DateTimeOffset? b) => a is null || b < a ? b : a;

    /// <summary>The flight was being prepared until its first stage was seen, also before the sim was loaded. One picked up in the air has no such time.</summary>
    private static FlightStage? StageAt(IReadOnlyList<StageRow> stages, DateTimeOffset? offBlocks, DateTimeOffset at) =>
        stages.Any(s => (s.At ?? s.NoticedAt) <= at) ? Gaps.StageAt(stages, at)
            : at < offBlocks || stages.FirstOrDefault()?.Stage == FlightStage.Prepare ? FlightStage.Prepare : null;

    /// <summary>Of several at once the most local one: tower before approach before centre, and of two alike the one that came last.</summary>
    private static AtcMoment AtcAt(IReadOnlyList<AtcSpanRow> spans, DateTimeOffset at)
    {
        var there = spans.Where(s => s.From <= at && !(s.To <= at)).ToList();
        // The end of the flight is the end of the last one.
        if (there.Count == 0) there = spans.Where(s => s.To == at).ToList();
        if (there.Count == 0) return new(Reasons.NotKept, null, null, null);
        if (there.Where(s => s.Kind is not (AtcKind.NoneSeen or AtcKind.Unknown)).OrderByDescending(s => s.Kind).ThenByDescending(s => s.From).FirstOrDefault() is { } online)
            return new(AtcSpan.Station, online.Kind, online.Callsign, online.Name);
        return new(there.Any(s => s.Kind == AtcKind.Unknown) ? AtcSpan.Unknown : AtcSpan.NoneSeen, null, null, null);
    }

    private static TouchdownWind WindAt(BookRow row)
    {
        var (ahead, across) = (AnswerPages.Told(row, MetricKeys.LandingHeadwind), AnswerPages.Told(row, MetricKeys.LandingCrosswind));
        return new(AnswerPages.Told(row, "landing.windSpeed"), 0 - ahead, across,
            across is not null || row.Flight.WaitsFor(MetricKeys.LandingCrosswind) ? null : Answers.Why(row, MetricKeys.LandingCrosswind));
    }

    private static RoughMoments RoughOf(WeatherMet met, RoughStretch? stretch, Func<DateTimeOffset, double> minute)
    {
        return new(stretch is null ? null : new(minute(stretch.From), minute(stretch.To)), met.RoughTold, met.RoughMet,
            met.Stretches.Select(s => new RoughMet(minute(s.From), minute(s.To), Math.Round(s.PeakG, 2, MidpointRounding.AwayFromZero), Told(s))).ToList());

        ToldSide Told(RoughAir s) => met.RoughTold.Value switch
        {
            0 => ToldSide.No,
            null => met.RoughTold,
            _ when s.From <= stretch?.To && s.To >= stretch.From => met.RoughMet.Value == 1 ? ToldSide.Yes : ToldSide.None(met.RoughMet.Reason ?? Reasons.NotKept),
            // Only the first stretch that was told is kept, so this one may have been in a second.
            _ => ToldSide.None(Reasons.NotKept),
        };
    }

    private static double Tenth(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero) + 0.0;
    private static double? Whole(double? value) => value is { } v ? Answers.Whole(v) : null;

    /// <summary>A height as it is shown.</summary>
    internal static double? ToHundred(double? feet) => feet is { } f ? Math.Round(f / 100, MidpointRounding.AwayFromZero) * 100 + 0.0 : null;

    /// <summary>The last row at or before a moment, or -1.</summary>
    private static int Newest(IReadOnlyList<TrackRow> rows, DateTimeOffset at)
    {
        var (low, high) = (0, rows.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (rows[middle].At <= at) low = middle + 1;
            else high = middle;
        }
        return low - 1;
    }

    /// <summary>What the recording and the plan say of a moment.</summary>
    private sealed class Samples
    {
        private readonly IReadOnlyList<TrackRow> _rows, _placed;
        private readonly DateTimeOffset? _takeOff, _landed;
        /// <summary>The points of the plan that were passed and have a wind, in the order they were passed.</summary>
        private readonly List<(DateTimeOffset At, double Lat, double Lon, double ToldKt)> _points = [];

        public Samples(IReadOnlyList<TrackRow> rows, PlanSummary? plan, DateTimeOffset? takeOff, DateTimeOffset? landed)
        {
            (_rows, _placed, _takeOff, _landed) = (rows, rows.Where(WindParts.Placed).ToList(), takeOff, landed);
            if (plan is null || takeOff is not { } off || landed is not { } on || rows.Count == 0) return;
            _points = ToldAndMet.WindAlong(plan, rows, off, on).Zip(plan.Fixes).Where(p => p.First is { At: not null, ToldKt: not null })
                .Select(p => (p.First.At!.Value, p.Second.Lat, p.Second.Lon, p.First.ToldKt!.Value)).OrderBy(p => p.Item1).ToList();
        }

        /// <summary>The moment without its phase and its ATC.</summary>
        public Moment At(DateTimeOffset at)
        {
            var none = new Moment(0, 0, null, null, null, null, null, null, null, 0);
            if (Newest(_rows, at) is not (>= 0 and var i) || (at - _rows[i].At).TotalSeconds > SampleSeconds) return none;
            var (row, s) = (_rows[i], _rows[i].Sample);
            var course = Newest(_placed, row.At) is >= 0 and var k && _placed[k].Seq == row.Seq ? WindParts.Course(_placed, k) : null;
            double? Part(Func<double, double, double, double> of) => s is { WindFromDeg: { } from, WindSpeedKt: { } kt } && course is { } way ? Answers.Whole(of(from, kt, way)) : null;
            return none with
            {
                Height = ToHundred(s.AltitudeFt), Ground = s.OnGround, Speed = Whole(s.GroundSpeedKt),
                Wind = Whole(s.WindSpeedKt), Along = Part(WindParts.Along), Across = Part(WindParts.Across), Plan = Whole(PlanAt(row)),
            };
        }

        /// <summary>At the last point passed or at the next one, whichever is nearer. Another part of the route that comes near is neither.</summary>
        private double? PlanAt(TrackRow row)
        {
            if (row.At < _takeOff || row.At > _landed || row.Sample is not { Latitude: { } lat, Longitude: { } lon }) return null;
            var next = _points.FindIndex(p => p.At > row.At);
            if (next < 0) next = _points.Count;
            var near = _points.Skip(next - 1).Take(next == 0 ? 1 : 2).Select(p => (Nm: Sim.Geo.DistanceNm(lat, lon, p.Lat, p.Lon), p.ToldKt)).Where(p => p.Nm <= ToldAndMet.PassedNm).ToList();
            return near.Count == 0 ? null : near.MinBy(p => p.Nm).ToldKt;
        }
    }
}
