using System.Text.RegularExpressions;
using WayPoint.Core.Airports;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Insights;

/// <summary>Where on a runway a landing was, as it is told.</summary>
/// <param name="PointFt">Past the threshold, the displaced one where there is one, to 100 ft, also where the sim gave it: the list is no finer. Minus is before it. Null: not known closely enough.</param>
/// <param name="CentrelineFt">To 10 ft. Plus is right of the centreline, seen in the landing direction. Null: not known closely enough.</param>
/// <param name="Exact">The sim gave the place itself. False: it is worked out from the track, so it is "about".</param>
public sealed record LandingPlace(double? PointFt, double? CentrelineFt, bool Exact);

/// <summary>The runway of a landing.</summary>
/// <param name="HeadingDeg">True, never magnetic, from the runway's own two ends.</param>
/// <param name="Place">Null: the runway is known, but not where on it.</param>
/// <param name="NoPlace">Why there is no place, or a part of it is missing.</param>
public sealed record LandingRunway(RunwayEnd End, int Code, double HeadingDeg, LandingPlace? Place, string? NoPlace);

/// <summary>
/// Which runway a landing was on and where, from the track at one sample a second. Pure. What does not fit has a reason and no guess.
/// </summary>
public static partial class RunwayMatch
{
    /// <summary>How far off a place worked out from the track may be, along the runway and across it, with its rounding in it.</summary>
    public const double AboutAlongFt = 150, AboutAcrossFt = 15;

    /// <summary>What a runway's strip is widened by on every side: the list and the scenery differ.</summary>
    private const double WiderFt = 150;
    /// <summary>For a runway whose width the list does not have.</summary>
    private const double UsualWidthFt = 150;
    private const double MostTurnDeg = 20;
    /// <summary>The longest runway of the list is about 4 miles, so a landing on it is near one of its ends.</summary>
    private const double NearNm = 5;
    /// <summary>
    /// Slower through the air at the wheel contact is a helicopter: no category is recorded. Over the ground a light aircraft in a
    /// strong headwind is that slow too.
    /// </summary>
    private const double SlowestKt = 40;
    private const double FaultSeconds = 10, StepSeconds = 2;
    /// <summary>A track shorter than this has no direction to go by.</summary>
    private const double ShortestTrackFt = 10;
    /// <summary>A way on the ground has to be this long to say which way it went, and is followed for so many seconds.</summary>
    private const double RollFt = 200, RollSeconds = 5;
    /// <summary>An aircraft that touched down beside the centreline is steered back first: only what comes after says which way the runway goes.</summary>
    private const double SettledSeconds = 4;
    /// <summary>
    /// How far the list may disagree with itself: its length and the distance of its two positions, its heading and their line. Beyond it
    /// one of them is wrong. Where heading and line disagree, the settled roll says whether it is the line: it is off by more than
    /// <see cref="RollOffDeg"/>, towards the heading.
    /// </summary>
    private const double LengthOffFt = 300, HeadingOffDeg = 2, RollOffDeg = 3;
    /// <summary>A distance shorter than the length by about the displaced thresholds: the positions are the thresholds, not where the runway begins.</summary>
    private const double ThresholdFt = 150;
    /// <summary>A longer step over the contact has room for a float or a bounce that no sample shows: no point then. The sim sends once a second.</summary>
    private const double PointSeconds = 1.2;
    /// <summary>
    /// The gear and the tyres give by up to this between the contact and the first sample on the ground, and nothing says by how much.
    /// </summary>
    private const double GearGivesFt = 2;
    /// <summary>How far the sink rate between two samples may be outside of the ones that were read.</summary>
    private const double SinkRoomFps = 0.5;
    /// <summary>Farther from the way that was flown, the sim's own place is of no use.</summary>
    private const double HeldOffFt = 1500;
    private const double PointStepFt = 100, CentrelineStepFt = 10;
    private const double FeetPerNm = 6076.12, FeetPerSecondPerKt = FeetPerNm / 3600;

    private const int SceneryLandings = 5;
    /// <summary>Farther off than this, to the same side every time, is the scenery and not the pilot.</summary>
    public const double SceneryFt = 60;

    /// <summary>
    /// The scenery of a runway does not fit the list: 5 or more landings on one end, every one of them over 60 ft off to the same
    /// side. Its centreline can't be told then where flights are counted.
    /// </summary>
    /// <param name="centrelinesFt">Of all landings on that end that have one.</param>
    public static bool SceneryIsBeside(IReadOnlyCollection<double> centrelinesFt) =>
        centrelinesFt.Count >= SceneryLandings && SceneryMayBeBeside(centrelinesFt);

    /// <summary>So far every landing on that end is that far off to the same side. One that is not says for good that the scenery fits.</summary>
    internal static bool SceneryMayBeBeside(IReadOnlyCollection<double> centrelinesFt) =>
        centrelinesFt.All(c => c > SceneryFt) || centrelinesFt.All(c => c < -SceneryFt);

    /// <returns>The runway, or the reason it can't be told.</returns>
    internal static (LandingRunway? Runway, string? Reason) Of(IReadOnlyList<TrackRow> rows, Timeline timeline, TouchdownView touchdown,
        RunwayDirectory runways)
    {
        var at = -1;
        for (var i = 0; i < rows.Count && rows[i].At <= touchdown.At; i++)
            if (rows[i].At == touchdown.At && rows[i].Sample.OnGround == true) at = i;
        if (at < 0 || rows[at].Sample is not { Latitude: { } lat, Longitude: { } lon } ground) return (null, Reasons.NotRecorded);
        var before = at - 1;
        while (before >= 0 && (rows[before].Paused || rows[before].Sample is not { OnGround: false, Latitude: not null, Longitude: not null }))
            before--;
        var air = before < 0 ? null : rows[before].Sample;

        // What spoils the last way in the air: there is no place then, and the samples after the contact have to tell the runway.
        var spoiled = timeline.Fault(touchdown.At.AddSeconds(-FaultSeconds), touchdown.At) ?? (air is null ? Reasons.NotRecorded : null);
        var (flown, step, speed) = ((East: 0d, North: 0d), 0d, 0d);
        if (spoiled is null)
        {
            var seconds = timeline.Seconds(rows[before].At, rows[at].At);
            flown = From(air!.Latitude!.Value, air.Longitude!.Value, lat, lon);
            step = Length(flown);
            speed = (air.GroundSpeedKt ?? ground.GroundSpeedKt) * FeetPerSecondPerKt ?? (seconds > 0 ? step / seconds : 0);
            // Longer than a step is, or farther than it can have flown: the aircraft was put there.
            if (seconds > StepSeconds || step > speed * StepSeconds + PointStepFt) spoiled = Reasons.Gap;
        }

        var ends = runways.Near(lat, lon, NearNm);
        if (ends.Count == 0) return (null, Reasons.NoRunwayData);
        if (spoiled is not null)
        {
            if (Rolled(rows, timeline, at) is not { } rolled) return (null, spoiled);
            flown = rolled;
        }
        else if (step < ShortestTrackFt) return (null, Reasons.NoRunwayMatch);

        if (Fit(ends, lat, lon, flown) is not var (end, strip)) return (null, Reasons.NoRunwayMatch);

        LandingRunway On(LandingPlace? place, string? noPlace) => new(end, Code(end.Name), strip.HeadingDeg, place, noPlace);
        if (spoiled is not null) return (On(null, spoiled), null);
        var slow = (air!.IndicatedSpeedKt ?? ground.IndicatedSpeedKt) is { } kt ? kt < SlowestKt : speed < SlowestKt * FeetPerSecondPerKt;
        if (slow || Soft().IsMatch(end.Surface ?? "")) return (On(null, Reasons.NoPlaceHere), null);
        // A landing's own drift never blames a list that agrees with itself: its place stays, however far off it is.
        var agrees = end.TrueHeading is { } heading ? Math.Abs(Geo.TurnDeg(heading, strip.HeadingDeg)) <= HeadingOffDeg : (bool?)null;
        if (agrees == false && Rolled(rows, timeline, at, SettledSeconds) is { } way)
        {
            var settled = Degrees(way.East, way.North);
            var off = Math.Abs(Geo.TurnDeg(settled, strip.HeadingDeg));
            if (off > RollOffDeg && off > Math.Abs(Geo.TurnDeg(settled, end.TrueHeading!.Value))) return (On(null, Reasons.RunwayUnsure), null);
        }
        // The threshold, the length or both are wrong. The line between the two positions can be right all the same, if the heading says so too.
        var shorter = end.LengthFt - strip.LengthFt;
        var lengthOff = Math.Abs(shorter ?? 0) > LengthOffFt;
        if (lengthOff && agrees != true) return (On(null, Reasons.RunwayUnsure), null);
        var doubtful = lengthOff || (shorter > ThresholdFt && FromThresholds(end, ends, shorter.Value));
        var displaced = end.DisplacedFt ?? 0;
        if (Held(rows, before, at) is { } held && strip.Holds(held.Lat, held.Lon))
        {
            var (along, right) = strip.Place(held.Lat, held.Lon);
            return (On(new(doubtful ? null : Rounded(along - displaced, PointStepFt), Rounded(right, CentrelineStepFt), Exact: true), doubtful ? Reasons.RunwayUnsure : null), null);
        }
        // 0 kt between two samples that moved: no time can be worked out from it.
        if (speed <= 0) return (On(null, Reasons.PlaceUnsure), null);
        var duration = step / speed;
        var wide = Math.Max(duration, timeline.Seconds(rows[before].At, rows[at].At)) > PointSeconds;
        if ((wide ? (0, duration) : Contact(before > 0 ? rows[before - 1] : null, rows[before], ground, touchdown.RateFpm, duration, timeline)) is not var (from, to))
            return (On(null, Reasons.PlaceUnsure), null);

        // The contact is between two points of the way, and a place is told where it is right for both of them.
        (double Along, double Across) After(double seconds)
        {
            var share = seconds * speed / step;
            return strip.Place(air.Latitude!.Value + (lat - air.Latitude!.Value) * share, air.Longitude!.Value + Geo.TurnDeg(air.Longitude!.Value, lon) * share);
        }
        var (first, last) = (After(from), After(to));
        var point = doubtful || wide ? null : Between(first.Along - displaced, last.Along - displaced, PointStepFt, AboutAlongFt);
        var across = Between(first.Across, last.Across, CentrelineStepFt, AboutAcrossFt);
        return (On(point is null && across is null ? null : new(point, across, Exact: false),
            doubtful ? Reasons.RunwayUnsure : point is null || across is null ? Reasons.PlaceUnsure : null), null);
    }

    /// <summary>
    /// The runway end a take-off roll goes from, by the way between two readings of it. Null where the list has another one beside it,
    /// or where it is farther off than a roll is from its centreline: the scenery is another one then.
    /// </summary>
    public static RunwayEnd? Rolling((double Lat, double Lon) from, (double Lat, double Lon) to, RunwayDirectory runways)
    {
        var way = From(from.Lat, from.Lon, to.Lat, to.Lon);
        var ends = runways.Near(to.Lat, to.Lon, NearNm);
        if (Length(way) < ShortestTrackFt || Fit(ends, to.Lat, to.Lon, way) is not var (end, strip) || Math.Abs(strip.Place(to.Lat, to.Lon).Across) > SceneryFt) return null;
        return ends.Count(e => Fits(new(e), to.Lat, to.Lon, Degrees(way.East, way.North))) > 1 ? null : end;
    }

    private static bool Fits(Strip strip, double lat, double lon, double track) =>
        Math.Abs(Geo.TurnDeg(strip.HeadingDeg, track)) <= MostTurnDeg && strip.Holds(lat, lon);

    /// <summary>The one end whose runway holds the place and goes the way that was gone.</summary>
    private static (RunwayEnd End, Strip Strip)? Fit(IReadOnlyList<RunwayEnd> ends, double lat, double lon, (double East, double North) way)
    {
        var track = Degrees(way.East, way.North);
        var fits = ends.Select(e => (End: e, Strip: new Strip(e)))
            .Where(r => Fits(r.Strip, lat, lon, track))
            .OrderBy(r => Math.Abs(r.Strip.Place(lat, lon).Across)).ToList();
        if (fits.Count == 0) return null;
        var (end, strip) = fits[0];
        // Two centrelines as near as the place is good for: it can be either.
        if (fits.Count > 1 && Math.Abs(fits[1].Strip.Place(lat, lon).Across) - Math.Abs(strip.Place(lat, lon).Across) < AboutAcrossFt) return null;
        // A name on the wrong end of its runway would tell the opposite one. No variation turns a runway that far.
        return Math.Abs(Geo.TurnDeg(Number(end.Name) * 10, strip.HeadingDeg)) > 90 ? null : (end, strip);
    }

    /// <summary>
    /// The place the sim holds for this contact. Until then the one of an earlier contact stands there, so it counts only when none of the
    /// samples of the last seconds before it has it: one of them alone can be a wrong reading. Of two within the time the rate is taken from, the later one counts, as for the rate.
    /// </summary>
    private static (double Lat, double Lon)? Held(IReadOnlyList<TrackRow> rows, int before, int at)
    {
        static (double Lat, double Lon)? Of(TrackRow row) => row.Sample is { TouchdownLatitude: { } lat, TouchdownLongitude: { } lon } ? (lat, lon) : null;
        if (Of(rows[before]) is null) return null;
        var old = rows.Take(at).Reverse().TakeWhile(r => (rows[before].At - r.At).TotalSeconds <= FlightFigures.TouchdownSeconds).Select(Of).ToList();
        var now = rows.Skip(at).TakeWhile(r => (r.At - rows[at].At).TotalSeconds <= FlightFigures.TouchdownSeconds).LastOrDefault(r => !r.Paused && Of(r) is { } place && !old.Contains(place));
        if (now is null || Of(now) is not { } held) return null;
        var (a, b) = (rows[before].Sample, now.Sample);
        if (b is not { Latitude: { } lat, Longitude: { } lon }) return null;
        var (way, to) = (From(a.Latitude!.Value, a.Longitude!.Value, lat, lon), From(a.Latitude!.Value, a.Longitude!.Value, held.Lat, held.Lon));
        var share = Length(way) is > 0 and var far ? Math.Clamp((to.East * way.East + to.North * way.North) / (far * far), 0, 1) : 0;
        return Length((to.East - way.East * share, to.North - way.North * share)) <= HeldOffFt ? held : null;
    }

    /// <summary>
    /// The list's length is longer than its two positions are apart by about what its thresholds are displaced: both of them, or the one of
    /// this end. Taken off once more, the displacement would tell the point too short.
    /// </summary>
    private static bool FromThresholds(RunwayEnd end, IReadOnlyList<RunwayEnd> ends, double shorterFt)
    {
        var own = end.DisplacedFt ?? 0;
        var both = own + (ends.FirstOrDefault(e => e.Airport == end.Airport && (e.Lat, e.Lon, e.FarLat, e.FarLon) == (end.FarLat, end.FarLon, end.Lat, end.Lon))?.DisplacedFt ?? 0);
        return new[] { own, both }.Any(d => d > 0 && Math.Abs(shorterFt - d) <= ThresholdFt);
    }

    /// <summary>The way on the ground after the contact, as far as the samples there carry it. Null: not far enough to have a direction.</summary>
    /// <param name="after">Seconds after the contact from which on it is looked at.</param>
    private static (double East, double North)? Rolled(IReadOnlyList<TrackRow> rows, Timeline timeline, int at, double after = 0)
    {
        var (first, last) = (rows[at], rows[at]);
        var (from, until) = (first.At.AddSeconds(after), first.At.AddSeconds(FaultSeconds));
        (double East, double North)? far = null;
        if (first.Paused || first.Sample.Slew == true) return null;
        foreach (var row in rows.Skip(at + 1))
        {
            if (row.Paused || row.Sample is not { OnGround: true, Latitude: { } lat, Longitude: { } lon } || row.Sample.Slew == true
                || row.At > until || (far is not null && row.At > first.At.AddSeconds(RollSeconds))
                || timeline.Seconds(last.At, row.At) is var seconds && seconds > StepSeconds) return far;
            var step = Length(From(last.Sample.Latitude!.Value, last.Sample.Longitude!.Value, lat, lon));
            // At a raised sim rate the aircraft goes that much farther in a second.
            if (Math.Max(last.Sample.GroundSpeedKt ?? 0, row.Sample.GroundSpeedKt ?? 0) * FeetPerSecondPerKt * seconds
                * Math.Max(1, Math.Max(last.Sample.SimRate ?? 1, row.Sample.SimRate ?? 1)) + PointStepFt < step) return far;
            if (first.At < from) { first = last = row; continue; }
            var way = From(first.Sample.Latitude!.Value, first.Sample.Longitude!.Value, lat, lon);
            if (Length(way) >= RollFt) far = way;
            last = row;
        }
        return far;
    }

    /// <summary>
    /// The earliest and the latest moment the wheels can have met the runway, in seconds after the last sample in the air. The samples
    /// themselves bound it. The height bounds it closer: it came down to the runway at a sink rate between the ones that were read, and
    /// then by what the gear gives, which can be anything from nothing to <see cref="GearGivesFt"/>.
    /// </summary>
    /// <returns>Null: the height and the sink rates do not fit together.</returns>
    private static (double From, double To)? Contact(TrackRow? earlier, TrackRow air, SimSample ground, double? rateFpm, double seconds, Timeline timeline)
    {
        if (air.Sample is not { HeightAboveGroundFt: { } high, VerticalSpeedFpm: { } vertical } || ground.HeightAboveGroundFt is not { } low
            || rateFpm is not { } rate) return (0, seconds);
        List<double> sinks = [-vertical / 60, rate / 60];
        // Over ground that rises or falls the height goes at another rate than the aircraft: the one of the second before is one more bound.
        if (earlier is { Paused: false, Sample: { OnGround: false, HeightAboveGroundFt: { } higher } }
            && timeline.Seconds(earlier.At, air.At) is > 0.5 and <= StepSeconds and var before) sinks.Add((higher - high) / before);
        var (slowest, fastest, drop) = (sinks.Min() - SinkRoomFps, sinks.Max() + SinkRoomFps, high - low);
        var from = Math.Max(0, (drop - GearGivesFt) / fastest);
        var to = slowest > 0 ? Math.Min(seconds, drop / slowest) : seconds;
        return from <= to ? (from, to) : null;
    }

    /// <summary>The step nearest to the middle of the two, if it is near enough to both.</summary>
    private static double? Between(double a, double b, double to, double about)
    {
        var said = Rounded((a + b) / 2, to);
        return Math.Max(Math.Abs(said - a), Math.Abs(said - b)) <= about ? said : null;
    }

    /// <summary>A runway end as a number: its two digits times 10, plus 1 for L, 2 for C and 3 for R. "24L" is 241, "06" is 60.</summary>
    public static int Code(string name) => Number(name) * 10 + (name.Length > 2 ? "LCR".IndexOf(name[2]) + 1 : 0);

    private static int Number(string name) => int.Parse(name.AsSpan(0, 2), System.Globalization.CultureInfo.InvariantCulture);

    // Adding zero turns a minus zero into zero.
    private static double Rounded(double feet, double to) => Math.Round(feet / to, MidpointRounding.AwayFromZero) * to + 0.0;

    /// <summary>A position in feet from another one: flat, which is right to inches over a runway.</summary>
    private static (double East, double North) From(double lat0, double lon0, double lat, double lon)
    {
        const double perDegree = 3440.065 * Math.PI / 180 * FeetPerNm;
        return (Geo.TurnDeg(lon0, lon) * Math.Cos((lat0 + lat) / 2 * Math.PI / 180) * perDegree, (lat - lat0) * perDegree);
    }

    private static double Length((double East, double North) way) => Math.Sqrt(way.East * way.East + way.North * way.North);

    private static double Degrees(double east, double north) => (Math.Atan2(east, north) * 180 / Math.PI + 360) % 360;

    /// <summary>The runway as the list has it, seen in the direction of a landing on one end.</summary>
    private sealed class Strip
    {
        private readonly RunwayEnd _end;
        private readonly (double East, double North) _way;
        private readonly double _length;

        public Strip(RunwayEnd end)
        {
            _end = end;
            var far = From(end.Lat, end.Lon, end.FarLat, end.FarLon);
            _length = Length(far);
            _way = (far.East / _length, far.North / _length);
            HeadingDeg = Degrees(far.East, far.North);
        }

        public double HeadingDeg { get; }
        /// <summary>Between the two positions, whatever length the list says.</summary>
        public double LengthFt => _length;

        /// <summary>Feet from where the runway begins, and right of its centreline.</summary>
        public (double Along, double Across) Place(double lat, double lon)
        {
            var (east, north) = From(_end.Lat, _end.Lon, lat, lon);
            return (east * _way.East + north * _way.North, east * _way.North - north * _way.East);
        }

        public bool Holds(double lat, double lon)
        {
            var (along, across) = Place(lat, lon);
            return along >= -WiderFt && along <= _length + WiderFt && Math.Abs(across) <= (_end.WidthFt ?? UsualWidthFt) / 2 + WiderFt;
        }
    }

    /// <summary>Water and grass: a landing there keeps to no threshold and no centreline.</summary>
    [GeneratedRegex(@"\b(WAT|GRS|GRAS|TURF|SOD)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Soft();
}
