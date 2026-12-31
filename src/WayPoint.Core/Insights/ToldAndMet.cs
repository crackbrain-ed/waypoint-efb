using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Insights;

/// <summary>One side of told and met: 1 for yes, 0 for no, or why it can't be told.</summary>
public sealed record ToldSide(double? Value, string? Reason)
{
    internal static ToldSide Yes { get; } = new(1, null);
    internal static ToldSide No { get; } = new(0, null);
    internal static ToldSide None(string reason) => new(null, reason);
}

/// <summary>Rough air as the recording has it, from the first such second to the last.</summary>
public sealed record RoughAir(DateTimeOffset From, DateTimeOffset To, double PeakG);

/// <summary>What was told of storms at the landing and of rough air on the way, and whether it came.</summary>
/// <param name="Stretches">Every stretch of rough air that was met, told or not.</param>
public sealed record WeatherMet(ToldSide StormTold, ToldSide StormMet, ToldSide RoughTold, ToldSide RoughMet, IReadOnlyList<RoughAir> Stretches);

/// <summary>Whether the rough air the briefing told of came, as "told and met" has it.</summary>
/// <param name="Strongest">Its strongest second there.</param>
public sealed record RoughCame(bool Came, TrackRow? Strongest);

/// <summary>The wind at a point of the plan, along the way: plus is from behind.</summary>
/// <param name="Nm">Along the planned route.</param>
/// <param name="ToldKt">Null where the plan gives no wind.</param>
/// <param name="MetKt">Null where the point was not passed, or no wind was recorded there.</param>
/// <param name="At">When it was passed; null when it was not.</param>
public sealed record WindPoint(string Ident, double Nm, double? ToldKt, double? MetKt, DateTimeOffset? At);

/// <summary>
/// The briefing against what came. Pure. "Came" and "did not come" are said only where that side was read; else there is a reason.
/// </summary>
public static class ToldAndMet
{
    /// <summary>A point of the plan is passed, and a flight is on its route, within this.</summary>
    public const double PassedNm = 25;
    /// <summary>Rough air nobody told of: so many seconds of it within so long. First values.</summary>
    public const int RoughSeconds = 3;
    public const double RoughWithinSeconds = 300;
    private const double AfterTakeOffSeconds = 60, ApproachFt = 1000;
    /// <summary>A report farther than this from the landing is of another hour.</summary>
    private static readonly TimeSpan OfTheLanding = TimeSpan.FromHours(2);

    private const double SilenceSeconds = 10, NextSeconds = 3;
    /// <summary>The kept stretch is in whole minutes, so its ends may lie this much outside the recording.</summary>
    private const double EdgeSeconds = 70;
    /// <summary>G a turn or a pull may explain before it counts, and how near it has to come to explain all of a peak.</summary>
    private const double HandG = 0.1;
    private const double Gravity = 9.80665, MetresPerNm = 1852, FpmToMs = 0.00508;

    /// <param name="plan">Null with <paramref name="noPlan"/> as the reason.</param>
    /// <param name="noTouchdown">Why there is no landing, where there is none.</param>
    internal static WeatherMet Of(IReadOnlyList<TrackRow> rows, Timeline timeline, IReadOnlyList<StageRow> stages, BriefingRecord? briefing, PlanSummary? plan, string noPlan,
        DateTimeOffset? takeOff, DateTimeOffset? landed, FinalApproach? final, string noTouchdown)
    {
        var (stormTold, stormMet) = Storm(rows, briefing, plan, noPlan, landed, noTouchdown);
        var (roughTold, roughMet, stretches) = Rough(rows, timeline, stages, briefing, plan, noPlan, takeOff, landed, final, noTouchdown);
        return new(stormTold, stormMet, roughTold, roughMet, stretches);
    }

    /// <summary>The same for a flight as it is stored.</summary>
    internal static WeatherMet Of(StoredFlight flight, IReadOnlyList<TrackRow> rows, Timeline timeline, BriefingRecord? briefing, PlanSummary? plan, bool planUnread, FiguresView view, FinalApproach? final) =>
        Of(rows, timeline, flight.Stages, briefing, plan, planUnread ? Reasons.PlanUnread : Reasons.NoPlan, view.TakeOffAt, view.LandedAt, final, FlightMetrics.NoTouchdown(flight, view));

    private static (ToldSide Told, ToldSide Met) Storm(IReadOnlyList<TrackRow> rows, BriefingRecord? briefing, PlanSummary? plan, string noPlan, DateTimeOffset? landed, string noTouchdown)
    {
        (ToldSide, ToldSide) Both(string reason) => (ToldSide.None(reason), ToldSide.None(reason));
        if (briefing is null) return Both(Reasons.NotKept);
        if (landed is not { } landing) return Both(noTouchdown);
        // Forecast and report are of the plan's destination.
        if (plan is null) return Both(noPlan);
        if (briefing.Airport is not null) return Both(Reasons.OtherWay);
        if (plan.Destination is not { Lat: { } lat, Lon: { } lon }
            || rows.LastOrDefault(r => r.At <= landing && r.Sample is { Latitude: not null, Longitude: not null })?.Sample is not { } there) return Both(Reasons.PlaceUnsure);
        if (Geo.DistanceNm(there.Latitude!.Value, there.Longitude!.Value, lat, lon) > InsightsRules.ArrivedNm) return Both(Reasons.OtherWay);

        var spell = briefing.Storms;
        var told = briefing.AtLanding switch
        {
            // Nobody read a forecast of this airport for the landing: a spell that is kept may be of a plan before this one.
            { ForecastRead: false } => ToldSide.None(Reasons.NotRead),
            // The spell is the one of the hour the landing was expected at. What was told for another hour is not kept.
            _ when spell is not null => spell.From <= landing && landing < spell.To ? ToldSide.Yes : ToldSide.None(Reasons.NotKept),
            null => ToldSide.None(Reasons.NotKept),
            _ => ToldSide.No,
        };
        return (told, StormMet(briefing, told.Value == 1 ? spell : null, landing));
    }

    /// <param name="told">The storms that were told for the landing.</param>
    private static ToldSide StormMet(BriefingRecord briefing, StormSpell? told, DateTimeOffset landing)
    {
        if (briefing.Report is not { } report) return ToldSide.None(briefing.AtLanding is null ? Reasons.NotKept : Reasons.NotRead);
        // The last report of the destination that was read has to be this one, and not one before it or of another plan.
        if (briefing.AtLanding is { } kept)
        {
            var made = kept.Report is { } text ? text.MadeAt ?? text.ReadAt : kept.Atis is { } atis ? atis.MadeAt ?? atis.ReadAt : null;
            if (made != report.At) return ToldSide.None(Reasons.NotRead);
        }
        if ((landing - report.At).Duration() > OfTheLanding) return ToldSide.None(Reasons.NotRead);
        if (report.Storms) return ToldSide.Yes;
        // Made before the storms were to come, it says nothing of them.
        return told is not null && report.At < told.From ? ToldSide.None(Reasons.NotRead) : ToldSide.No;
    }

    private static (ToldSide Told, ToldSide Met, IReadOnlyList<RoughAir> Stretches) Rough(IReadOnlyList<TrackRow> rows, Timeline timeline, IReadOnlyList<StageRow> stages,
        BriefingRecord? briefing, PlanSummary? plan, string noPlan, DateTimeOffset? takeOff, DateTimeOffset? landed, FinalApproach? final, string noTouchdown)
    {
        var air = new Air(rows, timeline, ApproachOf(stages));
        var gate = GateOf(final);
        var begins = Begins(rows, timeline, takeOff);

        var whole = takeOff is null ? Reasons.NoTakeOff : landed is null ? noTouchdown : final is null ? Reasons.NotRecorded
            : gate is null ? Reasons.BeganBelow : begins is null || begins >= gate ? Reasons.NotRecorded : null;
        var seconds = whole is null ? air.Between(begins!.Value, gate!.Value) : [];
        var stretches = Stretches(seconds.Where(s => s.Felt == Felt.Rough).Select(s => s.Row).ToList(), timeline);

        if (briefing?.Rough is { } stretch)
        {
            var (from, to) = Within(stretch, begins, gate, landed);
            return (ToldSide.Yes, In(from, to), stretches);
        }
        // Told of, on this plan or on one before it, and the aircraft was never seen there.
        if (briefing?.RoughToldOn is not null) return (ToldSide.Yes, ToldSide.None(Reasons.NotThere), stretches);

        var told = briefing switch
        {
            null => Reasons.NotKept,
            _ when plan is null => noPlan,
            { AtLanding: null } => Reasons.NotKept,
            { AtLanding.WarningsRead: false } => Reasons.NotRead,
            // One on a plan before this: its level or its place was not told, so nobody knows whether it was on the way.
            { RoughUnplacedOn: not null } => Reasons.NotKept,
            // The warnings were looked for along the planned route only.
            _ => OnRoute(plan, rows, takeOff, landed) ? null : Reasons.OtherWay,
        };
        return (told is null ? ToldSide.No : ToldSide.None(told), Anywhere(), stretches);

        ToldSide In(DateTimeOffset from, DateTimeOffset to)
        {
            if (from >= to) return ToldSide.None(Reasons.NotRecorded);
            if (plan is null) return ToldSide.None(noPlan);
            // Flown is also what is not looked at for its G: the first minute and the last 1,000 ft.
            var (seen, flown) = Flown(plan, rows, stretch, stretch.From, landed < stretch.To ? landed.Value : stretch.To);
            var within = air.Between(from, to);
            // One second by the route is enough here, wherever the aircraft was in the rest of that time.
            if (ByRoute(within, plan).Any()) return ToldSide.Yes;
            if (!seen) return ToldSide.None(Reasons.NotThere);
            if (air.Fault(from, to) is { } fault) return ToldSide.None(fault);
            if (within.Any(s => s.Felt == Felt.Unsure)) return ToldSide.None(Reasons.PlaceUnsure);
            if (flown is null) return ToldSide.None(Reasons.NotKept);
            if (flown < InsightsRules.RoughFlownShare) return ToldSide.None(Reasons.NotThere);
            // Only the first stretch that was told is kept: what came elsewhere may have been in a second one.
            return stretches.Count > 0 ? ToldSide.None(Reasons.NotKept) : ToldSide.No;
        }

        ToldSide Anywhere()
        {
            if (whole is not null) return ToldSide.None(whole);
            if (stretches.Count > 0) return ToldSide.Yes;
            if (air.Fault(begins!.Value, gate!.Value) is { } fault) return ToldSide.None(fault);
            return Stretches(seconds.Where(s => s.Felt != Felt.Calm).Select(s => s.Row).ToList(), timeline).Count > 0 ? ToldSide.None(Reasons.PlaceUnsure) : ToldSide.No;
        }
    }

    /// <summary>The strongest second of the rough air that was told, one that no turn and no pull explains. Null: there is none.</summary>
    public static TrackRow? Strongest(StoredFlight flight, IReadOnlyList<TrackRow> rows, IReadOnlyList<EventRow> events, RoughStretch told, PlanSummary plan)
    {
        var timeline = new Timeline(rows, events);
        var view = FlightFigures.From(rows, flight.Stages).View(flight);
        var (from, to) = Within(told, Begins(rows, timeline, view.TakeOffAt), GateOf(view.Touchdown is { } contact ? FinalApproach.From(rows, contact.At) : null), view.LandedAt);
        return ByRoute(new Air(rows, timeline, ApproachOf(flight.Stages)).Between(from, to), plan).MaxBy(r => r.Sample.PeakG);
    }

    /// <summary>When the first approach began.</summary>
    private static DateTimeOffset? ApproachOf(IReadOnlyList<StageRow> stages) => stages.FirstOrDefault(s => s.Stage == FlightStage.Approach) is { } row ? row.At ?? row.NoticedAt : null;
    /// <summary>When the last 1,000 ft began.</summary>
    private static DateTimeOffset? GateOf(FinalApproach? final) => final?.Crossing(ApproachFt) is { } crossing ? final.Points[crossing].Row.At : null;
    /// <summary>The part of the stretch that is looked at: after the take-off, and before the last 1,000 ft or, where these are not known, the landing.</summary>
    private static (DateTimeOffset From, DateTimeOffset To) Within(RoughStretch told, DateTimeOffset? begins, DateTimeOffset? gate, DateTimeOffset? landed) =>
        (begins > told.From ? begins.Value : told.From, (gate ?? landed) is { } end && end < told.To ? end : told.To);

    /// <summary>The take-off itself is over.</summary>
    private static DateTimeOffset? Begins(IReadOnlyList<TrackRow> rows, Timeline timeline, DateTimeOffset? takeOff) =>
        takeOff is { } off ? rows.FirstOrDefault(r => r.At > off && timeline.Seconds(off, r.At) >= AfterTakeOffSeconds)?.At : null;

    /// <summary>The rough seconds that were flown by the planned route.</summary>
    private static IEnumerable<TrackRow> ByRoute(IReadOnlyList<(TrackRow Row, Felt Felt)> seconds, PlanSummary plan)
    {
        var points = PlanRoute.Planned(plan);
        return seconds.Where(s => s.Felt == Felt.Rough && s.Row.Sample is { Latitude: { } lat, Longitude: { } lon } && points.Any(p => Geo.DistanceNm(lat, lon, p.Lat, p.Lon) <= PassedNm)).Select(s => s.Row);
    }

    /// <summary>Seconds that lie close enough together, with those they share a second with.</summary>
    private static List<RoughAir> Stretches(IReadOnlyList<TrackRow> rough, Timeline timeline)
    {
        List<RoughAir> found = [];
        var last = -1;
        for (var i = 0; i + RoughSeconds <= rough.Count; i++)
        {
            var end = i + RoughSeconds - 1;
            if (timeline.Seconds(rough[i].At, rough[end].At) > RoughWithinSeconds) continue;
            var peak = rough.Skip(i).Take(RoughSeconds).Max(r => r.Sample.PeakG!.Value);
            if (i <= last) found[^1] = found[^1] with { To = rough[end].At, PeakG = Math.Max(found[^1].PeakG, peak) };
            else found.Add(new(rough[i].At, rough[end].At, peak));
            last = end;
        }
        return found;
    }

    /// <summary>
    /// How much of the told stretch was flown, by the miles of its plan. <c>Seen</c>: the aircraft was within <see cref="PassedNm"/> of the
    /// planned route all that time. Null where the length told was not kept, or was of another plan.
    /// </summary>
    private static (bool Seen, double? Share) Flown(PlanSummary plan, IReadOnlyList<TrackRow> rows, RoughStretch stretch, DateTimeOffset from, DateTimeOffset to)
    {
        var points = PlanRoute.Planned(plan);
        List<double> miles = [];
        var looked = (DateTimeOffset?)null;
        foreach (var row in rows)
        {
            if (row.At < from || row.At > to || row.Paused || (row.At - looked)?.TotalSeconds < LookSeconds || row.Sample is not { Latitude: { } lat, Longitude: { } lon }) continue;
            looked = row.At;
            if (PlanRoute.Along(plan, lat, lon) is not { } nm || !points.Any(p => Math.Abs(p.Nm - nm) <= PassedNm && Geo.DistanceNm(lat, lon, p.Lat, p.Lon) <= PassedNm)) return (false, null);
            miles.Add(nm);
        }
        if (stretch is not { FromNm: { } start, ToNm: { } end } || stretch.On != plan.RequestId) return (miles.Count > 0, null);
        // One that was found at a single point of the route.
        if (end - start < NextNm) return (miles.Count > 0, miles.Any(nm => nm >= start - RouteWarnings.EdgeNm && nm <= end + RouteWarnings.EdgeNm) ? 1 : 0);
        miles.Sort();
        var flown = miles.Zip(miles.Skip(1)).Where(m => m.Second - m.First <= NextNm).Sum(m => Math.Max(0, Math.Min(m.Second, end) - Math.Max(m.First, start)));
        return (miles.Count > 0, flown / (end - start));
    }

    /// <summary>Looked at every few seconds, two places this near have nothing left out between them.</summary>
    private const double LookSeconds = 5, NextNm = 3;

    /// <summary>
    /// No minute of the flight in this time was farther than <see cref="PassedNm"/> from the plan: from one of its legs, or from the
    /// straight way between two of its points, because a direct leaves out what lies between. A direct that leaves out a point farther
    /// than <see cref="InsightsRules.DirectLeavesOutNm"/> from it is another route.
    /// </summary>
    private static bool OnRoute(PlanSummary plan, IReadOnlyList<TrackRow> rows, DateTimeOffset? from, DateTimeOffset? to)
    {
        var fixes = PlanRoute.WithAirports(plan).Select(f => Direct.At(f.Lat, f.Lon)).ToList();
        var ways = Enumerable.Range(0, fixes.Count - 1).Select(i => new Direct(fixes[i], fixes[i + 1])).ToList();
        var (near, directs, looked) = (0, false, (DateTimeOffset?)null);
        foreach (var row in rows)
        {
            if (row.At < from || row.At > to || (row.At - looked)?.TotalSeconds < 60 || row.Sample is not { Latitude: { } lat, Longitude: { } lon }) continue;
            looked = row.At;
            var here = Direct.At(lat, lon);
            // The one that was near a minute ago comes first.
            if (ways[near].Nm(here) <= PassedNm) continue;
            near = ways.FindIndex(w => w.Nm(here) <= PassedNm);
            if (near < 0 && !directs)
            {
                // Most flights need none. The short ones come before the long ones.
                ways.AddRange(Directs(fixes));
                directs = true;
                near = ways.FindIndex(w => w.Nm(here) <= PassedNm);
            }
            if (near < 0) return false;
        }
        return true;
    }

    private static IEnumerable<Direct> Directs(IReadOnlyList<(double X, double Y, double Z)> fixes)
    {
        for (var over = 2; over < fixes.Count; over++)
            for (var i = 0; i + over < fixes.Count; i++)
            {
                var direct = new Direct(fixes[i], fixes[i + over]);
                var left = i + 1;
                while (left < i + over && direct.Nm(fixes[left]) <= InsightsRules.DirectLeavesOutNm) left++;
                if (left == i + over) yield return direct;
            }
    }

    /// <summary>The shortest way between two places on the globe.</summary>
    private readonly struct Direct
    {
        private const double EarthNm = 3440.065;
        private readonly (double X, double Y, double Z) _a, _b, _side, _after, _before;

        public Direct((double X, double Y, double Z) a, (double X, double Y, double Z) b)
        {
            (_a, _b) = (a, b);
            var side = Cross(a, b);
            var length = Math.Sqrt(Dot(side, side));
            _side = length < 1e-9 ? default : (side.X / length, side.Y / length, side.Z / length);
            (_after, _before) = (Cross(_side, a), Cross(b, _side));
        }

        public static (double X, double Y, double Z) At(double lat, double lon)
        {
            var (y, x) = (lat * Math.PI / 180, lon * Math.PI / 180);
            return (Math.Cos(y) * Math.Cos(x), Math.Cos(y) * Math.Sin(x), Math.Sin(y));
        }

        public double Nm((double X, double Y, double Z) place)
        {
            if (Dot(_side, _side) > 0 && Dot(_after, place) >= 0 && Dot(_before, place) >= 0) return EarthNm * Math.Asin(Math.Min(1, Math.Abs(Dot(_side, place))));
            return EarthNm * Math.Min(Between(_a, place), Between(_b, place));
        }

        private static double Between((double X, double Y, double Z) a, (double X, double Y, double Z) b)
        {
            var off = (X: a.X - b.X, Y: a.Y - b.Y, Z: a.Z - b.Z);
            return 2 * Math.Asin(Math.Min(1, Math.Sqrt(Dot(off, off)) / 2));
        }

        private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        private static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
            (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }

    private enum Felt { Calm, Unsure, Rough }

    /// <summary>The seconds of a flight, each calm or rough, or one whose G may be from the pilot's own hands.</summary>
    private sealed class Air
    {
        private readonly IReadOnlyList<TrackRow> _rows;
        private readonly Timeline _timeline;
        private readonly DateTimeOffset? _approach;
        /// <summary>The row follows the one before it, both flown and neither at a raised rate or in slew.</summary>
        private readonly bool[] _follows;

        public Air(IReadOnlyList<TrackRow> rows, Timeline timeline, DateTimeOffset? approach)
        {
            (_rows, _timeline, _approach, _follows) = (rows, timeline, approach, new bool[rows.Count]);
            for (var i = 1; i < rows.Count; i++)
                _follows[i] = Clean(rows[i - 1]) && Clean(rows[i]) && (rows[i].At - rows[i - 1].At).TotalSeconds is > 0 and <= NextSeconds;
        }

        internal static bool Clean(TrackRow row) => row is { Paused: false, Sample: { Slew: not true } s } && !(s.SimRate > 1);

        /// <summary>From the first approach on, a second below 1,000 ft above the ground is one of a landing or of a go-around.</summary>
        private bool Low(TrackRow row) => row.At >= _approach && row.Sample.HeightAboveGroundFt < ApproachFt;

        /// <summary>A peak is the highest since the sample before: after a break it says nothing of the flight.</summary>
        private bool Told(int i) => _follows[i] && _rows[i].Sample.PeakG is { } g && FlightWords.Sane(g);

        public List<(TrackRow Row, Felt Felt)> Between(DateTimeOffset from, DateTimeOffset to)
        {
            List<(TrackRow, Felt)> found = [];
            for (var i = 0; i < _rows.Count; i++)
                if (_rows[i].At >= from && _rows[i].At <= to && Told(i) && !Low(_rows[i])) found.Add((_rows[i], Of(i)));
            return found;
        }

        /// <summary>Why "none" can't be said of this time, or null when all of it was recorded.</summary>
        public string? Fault(DateTimeOffset from, DateTimeOffset to)
        {
            if (_timeline.Fault(from, to) is { } fault) return fault;
            if (_rows.Count == 0 || (_rows[0].At - from).TotalSeconds > EdgeSeconds || (to - _rows[^1].At).TotalSeconds > EdgeSeconds) return Reasons.Gap;
            var last = from;
            for (var i = 0; i < _rows.Count && _rows[i].At <= to; i++)
            {
                if (_rows[i].At < from) continue;
                if (!Told(i) && !Low(_rows[i])) { if (_timeline.Seconds(last, _rows[i].At) > SilenceSeconds) return Reasons.NotRecorded; }
                else last = _rows[i].At;
            }
            return null;
        }

        private Felt Of(int i)
        {
            var peak = _rows[i].Sample.PeakG!.Value;
            if (peak < FlightWords.RoughG) return Felt.Calm;
            var (first, last) = Around(i);
            double hand = 0;
            for (var k = first; k <= last; k++)
            {
                if (ByHand(k) is not { } g) return Felt.Unsure;
                hand = Math.Max(hand, g);
            }
            if (hand < HandG || peak - hand >= FlightWords.RoughG) return Felt.Rough;
            return hand >= peak - 1 - HandG ? Felt.Calm : Felt.Unsure;
        }

        /// <summary>Up to two rows before and after, without a break.</summary>
        private (int First, int Last) Around(int i)
        {
            var (first, last) = (i, i);
            while (i - first < 2 && _follows[first]) first--;
            while (last - i < 2 && last + 1 < _rows.Count && _follows[last + 1]) last++;
            return (first, last);
        }

        /// <summary>
        /// The G above 1 that the way flown explains: how fast the track turned, and how steadily the climb grew over four seconds. A
        /// gust goes back and forth and leaves next to nothing in either. Null when the recording doesn't show it.
        /// </summary>
        private double? ByHand(int i)
        {
            var (first, last) = Around(i);
            if (last - first < 2) return null;
            var (a, b, c) = (_rows[first], _rows[(first + last) / 2], _rows[last]);
            if (Way(a, b) is not { } before || Way(b, c) is not { } after || a.Sample.VerticalSpeedFpm is not { } from || c.Sample.VerticalSpeedFpm is not { } to) return null;
            var seconds = (c.At - a.At).TotalSeconds;
            var turn = Math.Abs(Geo.TurnDeg(before.Course, after.Course)) * Math.PI / 180;
            var across = (before.Metres + after.Metres) / seconds * turn / (seconds / 2) / Gravity;
            var up = Math.Max(0, (to - from) * FpmToMs / seconds) / Gravity;
            return Math.Sqrt((1 + up) * (1 + up) + across * across) - 1;
        }

        private static (double Metres, double Course)? Way(TrackRow a, TrackRow b) =>
            a.Sample is { Latitude: { } lat1, Longitude: { } lon1 } && b.Sample is { Latitude: { } lat2, Longitude: { } lon2 }
                ? (Geo.DistanceNm(lat1, lon1, lat2, lon2) * MetresPerNm, Geo.BearingDeg(lat1, lon1, lat2, lon2)) : null;
    }

    /// <summary>
    /// The plan's wind at each of its points and the sim's when that point was passed, both along the way. A point that was not
    /// passed within <see cref="PassedNm"/> has only what was told.
    /// </summary>
    public static IReadOnlyList<WindPoint> WindAlong(PlanSummary plan, IReadOnlyList<TrackRow> rows, DateTimeOffset takeOff, DateTimeOffset landed)
    {
        List<(double Lat, double Lon)> places = [.. plan.Fixes.Select(f => (f.Lat, f.Lon))];
        if (places.Count == 0) return [];
        if (plan.Origin is { Lat: { } oy, Lon: { } ox }) places.Insert(0, (oy, ox));
        var (along, first) = (Geo.Along(places), places.Count - plan.Fixes.Count);
        var flown = rows.Where(r => r.At >= takeOff && r.At <= landed && WindParts.Placed(r)).ToList();
        var passed = Passed(plan.Fixes, flown);
        return
        [
            .. plan.Fixes.Select((fix, i) =>
            {
                double? told = fix is { WindFromDeg: { } from, WindSpeedKt: { } kt } && CourseAt(places, first + i) is { } course ? FlightMetrics.Along(from, kt, course) : null;
                return passed[i] is not { } k ? new WindPoint(fix.Ident, along[first + i], told, null, null)
                    : new(fix.Ident, along[first + i], told, Met(flown, k), flown[k].At);
            }),
        ];
    }

    /// <summary>The way to a point of the route; to the first one, the way on from it.</summary>
    private static double? CourseAt(IReadOnlyList<(double Lat, double Lon)> places, int i)
    {
        for (var k = i - 1; k >= 0; k--)
            if (Geo.DistanceNm(places[k].Lat, places[k].Lon, places[i].Lat, places[i].Lon) > WindParts.CourseNm) return Geo.BearingDeg(places[k].Lat, places[k].Lon, places[i].Lat, places[i].Lon);
        for (var k = i + 1; k < places.Count; k++)
            if (Geo.DistanceNm(places[i].Lat, places[i].Lon, places[k].Lat, places[k].Lon) > WindParts.CourseNm) return Geo.BearingDeg(places[i].Lat, places[i].Lon, places[k].Lat, places[k].Lon);
        return null;
    }

    private static double? Met(IReadOnlyList<TrackRow> flown, int k) =>
        flown[k].Sample is { WindFromDeg: { } from, WindSpeedKt: { } kt } && WindParts.Course(flown, k) is { } course ? FlightMetrics.Along(from, kt, course) : null;

    /// <summary>Points close together may be passed the other way round by this much.</summary>
    private static readonly TimeSpan OutOfOrder = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The row nearest to each point, in the order of the route: a place can be come by more than once, and a point left out by a
    /// shortcut may be near the way back. Taken is the choice with the most points passed, and of those the nearest.
    /// </summary>
    private static int?[] Passed(IReadOnlyList<PlanFix> fixes, IReadOnlyList<TrackRow> flown)
    {
        List<(int Fix, int Row, int Count, double Nm, int Before)> ways = [];
        var miles = Geo.Along([.. flown.Select(r => (r.Sample.Latitude!.Value, r.Sample.Longitude!.Value))]);
        for (var f = 0; f < fixes.Count; f++)
        {
            var known = ways.Count;
            foreach (var (row, nm) in Passes(fixes[f], flown, miles))
            {
                var best = (Fix: f, Row: row, Count: 1, Nm: nm, Before: -1);
                for (var w = 0; w < known; w++)
                    if (flown[ways[w].Row].At - flown[row].At <= OutOfOrder && (ways[w].Count + 1 > best.Count || ways[w].Count + 1 == best.Count && ways[w].Nm + nm < best.Nm))
                        best = (f, row, ways[w].Count + 1, ways[w].Nm + nm, w);
                ways.Add(best);
            }
        }
        var passed = new int?[fixes.Count];
        if (ways.Count == 0) return passed;
        for (var w = ways.IndexOf(ways.OrderByDescending(x => x.Count).ThenBy(x => x.Nm).First()); w >= 0; w = ways[w].Before) passed[ways[w].Fix] = ways[w].Row;
        return passed;
    }

    /// <summary>
    /// Each time the aircraft came within <see cref="PassedNm"/> of a point, the row nearest to it. From far away it has to fly the
    /// miles that are missing first, so the rows until then are left out.
    /// </summary>
    /// <param name="miles">Flown up to each row.</param>
    private static List<(int Row, double Nm)> Passes(PlanFix fix, IReadOnlyList<TrackRow> flown, double[] miles)
    {
        List<(int, double)> passes = [];
        (int Row, double Nm)? near = null;
        for (var i = 0; i < flown.Count; i++)
        {
            var nm = Geo.DistanceNm(flown[i].Sample.Latitude!.Value, flown[i].Sample.Longitude!.Value, fix.Lat, fix.Lon);
            if (nm <= PassedNm)
            {
                near = near is { } held && held.Nm <= nm ? held : (i, nm);
                continue;
            }
            if (near is { } over) passes.Add(over);
            near = null;
            // A little less, for what is lost in the sums.
            var next = Array.BinarySearch(miles, i + 1, miles.Length - i - 1, miles[i] + nm - PassedNm - 0.01);
            i = Math.Max(i, (next < 0 ? ~next : next) - 1);
        }
        if (near is { } last) passes.Add(last);
        return passes;
    }
}
