using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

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

    private static (ToldSide Told, ToldSide Met) Storm(IReadOnlyList<TrackRow> rows, BriefingRecord? briefing, PlanSummary? plan, string noPlan, DateTimeOffset? landed, string noTouchdown)
    {
        (ToldSide, ToldSide) Both(string reason) => (ToldSide.None(reason), ToldSide.None(reason));
        if (briefing is null) return Both(Reasons.NotKept);
        if (landed is not { } landing) return Both(noTouchdown);
        // Forecast and report are of the plan's destination.
        if (plan is null) return Both(noPlan);
        if (plan.Destination is not { Lat: { } lat, Lon: { } lon }
            || rows.LastOrDefault(r => r.At <= landing && r.Sample is { Latitude: not null, Longitude: not null })?.Sample is not { } there) return Both(Reasons.PlaceUnsure);
        if (Geo.DistanceNm(there.Latitude!.Value, there.Longitude!.Value, lat, lon) > InsightsRules.ArrivedNm) return Both(Reasons.NotThere);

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
        var approach = stages.FirstOrDefault(s => s.Stage == FlightStage.Approach) is { } row ? row.At ?? row.NoticedAt : (DateTimeOffset?)null;
        var air = new Air(rows, timeline, approach);
        var gate = final?.Crossing(ApproachFt) is { } crossing ? final.Points[crossing].Row.At : (DateTimeOffset?)null;
        var begins = takeOff is { } off ? rows.FirstOrDefault(r => r.At > off && timeline.Seconds(off, r.At) >= AfterTakeOffSeconds)?.At : null;

        var whole = takeOff is null ? Reasons.NoTakeOff : landed is null ? noTouchdown : final is null ? Reasons.NotRecorded
            : gate is null ? Reasons.BeganBelow : begins is null || begins >= gate ? Reasons.NotRecorded : null;
        var seconds = whole is null ? air.Between(begins!.Value, gate!.Value) : [];
        var stretches = Stretches(seconds.Where(s => s.Felt == Felt.Rough).Select(s => s.Row).ToList(), timeline);

        if (briefing?.Rough is { } stretch)
        {
            var from = begins > stretch.From ? begins.Value : stretch.From;
            var to = (gate ?? landed) is { } end && end < stretch.To ? end : stretch.To;
            return (ToldSide.Yes, In(from, to), stretches);
        }
        // Told of, and the aircraft was never seen there.
        if (briefing?.RoughToldOn is { } on && on == plan?.RequestId) return (ToldSide.Yes, ToldSide.None(Reasons.NotThere), stretches);

        var told = briefing switch
        {
            null => Reasons.NotKept,
            _ when plan is null => noPlan,
            { AtLanding: null } => Reasons.NotKept,
            { AtLanding.WarningsRead: false } => Reasons.NotRead,
            // The warnings were looked for along the planned route only.
            _ => OnRoute(plan, rows, takeOff, landed) ? null : Reasons.NotThere,
        };
        return (told is null ? ToldSide.No : ToldSide.None(told), Anywhere(), stretches);

        ToldSide In(DateTimeOffset from, DateTimeOffset to)
        {
            if (from >= to) return ToldSide.None(Reasons.NotRecorded);
            if (plan is null) return ToldSide.None(noPlan);
            if (!OnRoute(plan, rows, from, to)) return ToldSide.None(Reasons.NotThere);
            var within = air.Between(from, to);
            // One second is enough here.
            if (within.Any(s => s.Felt == Felt.Rough)) return ToldSide.Yes;
            if (air.Fault(from, to) is { } fault) return ToldSide.None(fault);
            if (within.Any(s => s.Felt == Felt.Unsure)) return ToldSide.None(Reasons.PlaceUnsure);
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

    /// <summary>No minute of the flight in this time was farther than <see cref="PassedNm"/> from the planned route.</summary>
    private static bool OnRoute(PlanSummary plan, IReadOnlyList<TrackRow> rows, DateTimeOffset? from, DateTimeOffset? to)
    {
        var points = PlanRoute.Planned(plan);
        var (near, looked) = (0, (DateTimeOffset?)null);
        foreach (var row in rows)
        {
            if (row.At < from || row.At > to || (row.At - looked)?.TotalSeconds < 60 || row.Sample is not { Latitude: { } lat, Longitude: { } lon }) continue;
            looked = row.At;
            // The one that was near a minute ago comes first.
            var k = Enumerable.Range(0, points.Count).Select(i => (near + i) % points.Count).Where(i => Geo.DistanceNm(lat, lon, points[i].Lat, points[i].Lon) <= PassedNm)
                .Cast<int?>().FirstOrDefault();
            if (k is not { } found) return false;
            near = found;
        }
        return true;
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
        var flown = rows.Where(r => r.At >= takeOff && r.At <= landed && Flying(r)).ToList();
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

        static bool Flying(TrackRow r) => r is { Paused: false, Sample: { Slew: not true, Latitude: not null, Longitude: not null } };
    }

    private const double CourseNm = 0.1, CourseSeconds = 15;

    /// <summary>The way to a point of the route; to the first one, the way on from it.</summary>
    private static double? CourseAt(IReadOnlyList<(double Lat, double Lon)> places, int i)
    {
        for (var k = i - 1; k >= 0; k--)
            if (Geo.DistanceNm(places[k].Lat, places[k].Lon, places[i].Lat, places[i].Lon) > CourseNm) return Geo.BearingDeg(places[k].Lat, places[k].Lon, places[i].Lat, places[i].Lon);
        for (var k = i + 1; k < places.Count; k++)
            if (Geo.DistanceNm(places[i].Lat, places[i].Lon, places[k].Lat, places[k].Lon) > CourseNm) return Geo.BearingDeg(places[i].Lat, places[i].Lon, places[k].Lat, places[k].Lon);
        return null;
    }

    private static double? Met(IReadOnlyList<TrackRow> flown, int k)
    {
        if (flown[k].Sample is not { WindFromDeg: { } from, WindSpeedKt: { } kt }) return null;
        var (a, b) = (k, k);
        while (a > 0 && (flown[a].At - flown[a - 1].At).TotalSeconds <= SilenceSeconds && (flown[k].At - flown[a - 1].At).TotalSeconds <= CourseSeconds) a--;
        while (b + 1 < flown.Count && (flown[b + 1].At - flown[b].At).TotalSeconds <= SilenceSeconds && (flown[b + 1].At - flown[k].At).TotalSeconds <= CourseSeconds) b++;
        var (s, e) = (flown[a].Sample, flown[b].Sample);
        return Geo.DistanceNm(s.Latitude!.Value, s.Longitude!.Value, e.Latitude!.Value, e.Longitude!.Value) > CourseNm
            ? FlightMetrics.Along(from, kt, Geo.BearingDeg(s.Latitude.Value, s.Longitude.Value, e.Latitude.Value, e.Longitude.Value)) : null;
    }

    /// <summary>Points close together may be passed the other way round by this much.</summary>
    private static readonly TimeSpan OutOfOrder = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The row nearest to each point, in the order of the route: a place can be come by more than once, and a point left out by a
    /// shortcut may be near the way back. Taken is the choice with the most points passed, and of those the nearest.
    /// </summary>
    private static int?[] Passed(IReadOnlyList<PlanFix> fixes, IReadOnlyList<TrackRow> flown)
    {
        List<(int Fix, int Row, int Count, double Nm, int Before)> ways = [];
        for (var f = 0; f < fixes.Count; f++)
        {
            var known = ways.Count;
            foreach (var (row, nm) in Passes(fixes[f], flown))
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

    /// <summary>Each time the aircraft came within <see cref="PassedNm"/> of a point, the row nearest to it.</summary>
    private static List<(int Row, double Nm)> Passes(PlanFix fix, IReadOnlyList<TrackRow> flown)
    {
        List<(int, double)> passes = [];
        var scale = Math.Cos(fix.Lat * Math.PI / 180);
        (int Row, double Nm)? near = null;
        for (var i = 0; i < flown.Count; i++)
        {
            var (lat, lon) = (flown[i].Sample.Latitude!.Value, flown[i].Sample.Longitude!.Value);
            // Most rows are far away, and a flat look tells so.
            var (north, east) = ((lat - fix.Lat) * 60, Geo.TurnDeg(fix.Lon, lon) * 60 * scale);
            var nm = Math.Abs(north) > 2 * PassedNm || Math.Abs(fix.Lat) < 80 && Math.Abs(east) > 2 * PassedNm ? double.MaxValue : Geo.DistanceNm(lat, lon, fix.Lat, fix.Lon);
            if (nm <= PassedNm) near = near is { } held && held.Nm <= nm ? held : (i, nm);
            else if (near is { } over) { passes.Add(over); near = null; }
        }
        if (near is { } last) passes.Add(last);
        return passes;
    }
}
