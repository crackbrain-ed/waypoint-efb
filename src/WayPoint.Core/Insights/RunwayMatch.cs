using System.Text.RegularExpressions;
using WayPoint.Core.Airports;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Insights;

/// <summary>Where on a runway a landing was, as it is told.</summary>
/// <param name="PointFt">Past the threshold, the displaced one where there is one, to 100 ft. Minus is before it.</param>
/// <param name="CentrelineFt">To 10 ft. Plus is right of the centreline, seen in the landing direction.</param>
/// <param name="Exact">The sim gave the place itself. False: it is worked out from the track, so it is "about".</param>
public sealed record LandingPlace(double PointFt, double CentrelineFt, bool Exact);

/// <summary>The runway of a landing.</summary>
/// <param name="HeadingDeg">True, never magnetic, from the runway's own two ends.</param>
/// <param name="Place">Null: the runway is known, but not where on it.</param>
public sealed record LandingRunway(RunwayEnd End, int Code, double HeadingDeg, LandingPlace? Place);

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
    /// <summary>Slower over the ground at the wheel contact is a helicopter, not a landing along a runway.</summary>
    private const double SlowestKt = 40;
    private const double FaultSeconds = 10, StepSeconds = 2;
    private const double PointStepFt = 100, CentrelineStepFt = 10;
    private const double FeetPerNm = 6076.12, FeetPerSecondPerKt = FeetPerNm / 3600;

    private const int SceneryLandings = 5;
    private const double SceneryFt = 60;

    /// <summary>
    /// The scenery of a runway does not fit the list: 5 or more landings on one end, every one of them over 60 ft off to the same
    /// side. Its centreline can't be told then where flights are counted.
    /// </summary>
    /// <param name="centrelinesFt">Of all landings on that end that have one.</param>
    public static bool SceneryIsBeside(IReadOnlyCollection<double> centrelinesFt) =>
        centrelinesFt.Count >= SceneryLandings && (centrelinesFt.All(c => c > SceneryFt) || centrelinesFt.All(c => c < -SceneryFt));

    /// <returns>The runway, or the reason it can't be told.</returns>
    internal static (LandingRunway? Runway, string? Reason) Of(IReadOnlyList<TrackRow> rows, Timeline timeline, TouchdownView touchdown,
        RunwayDirectory runways)
    {
        if (timeline.Fault(touchdown.At.AddSeconds(-FaultSeconds), touchdown.At) is { } fault) return (null, fault);
        var at = -1;
        for (var i = 0; i < rows.Count && rows[i].At <= touchdown.At; i++)
            if (rows[i].At == touchdown.At && rows[i].Sample.OnGround == true) at = i;
        if (at < 0) return (null, Reasons.NotRecorded);
        var before = at - 1;
        while (before >= 0 && (rows[before].Paused || rows[before].Sample is not { OnGround: false, Latitude: not null, Longitude: not null }))
            before--;
        if (before < 0 || rows[at].Sample is not { Latitude: { } lat, Longitude: { } lon }) return (null, Reasons.NotRecorded);
        var (air, ground) = (rows[before], rows[at]);
        var seconds = timeline.Seconds(air.At, ground.At);
        if (seconds > StepSeconds) return (null, Reasons.Gap);

        var flown = From(ground.Sample.Latitude!.Value, ground.Sample.Longitude!.Value, air.Sample.Latitude!.Value, air.Sample.Longitude!.Value);
        var step = Math.Sqrt(flown.East * flown.East + flown.North * flown.North);
        var speed = (air.Sample.GroundSpeedKt ?? ground.Sample.GroundSpeedKt) * FeetPerSecondPerKt ?? (seconds > 0 ? step / seconds : 0);
        // Farther than it can have flown: the aircraft was put there.
        if (step > speed * StepSeconds + PointStepFt) return (null, Reasons.Gap);

        var ends = runways.Near(lat, lon, NearNm);
        if (ends.Count == 0) return (null, Reasons.NoRunwayData);
        if (speed < SlowestKt * FeetPerSecondPerKt || step < 1) return (null, Reasons.NoRunwayMatch);

        var track = Degrees(-flown.East, -flown.North);
        var fits = ends.Select(e => (End: e, Strip: new Strip(e)))
            .Where(r => Math.Abs(Geo.TurnDeg(r.Strip.HeadingDeg, track)) <= MostTurnDeg && r.Strip.Holds(lat, lon))
            .OrderBy(r => Math.Abs(r.Strip.Place(lat, lon).Across)).ToList();
        if (fits.Count == 0) return (null, Reasons.NoRunwayMatch);
        var (end, strip) = fits[0];
        // Two centrelines as near as the place is good for: it can be either.
        if (fits.Count > 1 && Math.Abs(fits[1].Strip.Place(lat, lon).Across) - Math.Abs(strip.Place(lat, lon).Across) < AboutAcrossFt)
            return (null, Reasons.NoRunwayMatch);
        // A name on the wrong end of its runway would tell the opposite one. No variation turns a runway that far.
        if (Soft().IsMatch(end.Surface ?? "") || Math.Abs(Geo.TurnDeg(Number(end.Name) * 10, strip.HeadingDeg)) > 90)
            return (null, Reasons.NoRunwayMatch);

        LandingPlace? place = null;
        if (AirborneFt(air.Sample, ground.Sample, touchdown.RateFpm, speed, seconds, step) is { } on)
        {
            var share = on / step;
            var contact = strip.Place(air.Sample.Latitude!.Value + (lat - air.Sample.Latitude!.Value) * share,
                air.Sample.Longitude!.Value + Geo.TurnDeg(air.Sample.Longitude!.Value, lon) * share);
            place = new(Rounded(contact.Along - (end.DisplacedFt ?? 0), PointStepFt), Rounded(contact.Across, CentrelineStepFt), Exact: false);
        }
        return (new(end, Code(end.Name), strip.HeadingDeg, place), null);
    }

    /// <summary>A runway end as a number: its two digits times 10, plus 1 for L, 2 for C and 3 for R. "24L" is 241, "06" is 60.</summary>
    public static int Code(string name) => Number(name) * 10 + (name.Length > 2 ? "LCR".IndexOf(name[2]) + 1 : 0);

    private static int Number(string name) => int.Parse(name.AsSpan(0, 2), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// How far the aircraft still flew after its last sample in the air: the time its height took to come down to the runway, at the
    /// ground speed. Without a height it is half of the way, where that is good enough; else null.
    /// </summary>
    private static double? AirborneFt(SimSample air, SimSample ground, double? rateFpm, double speed, double seconds, double step)
    {
        var drop = air.HeightAboveGroundFt - ground.HeightAboveGroundFt;
        // The sink rate falls from the one in the air to the one of the contact.
        var sink = (-air.VerticalSpeedFpm is > 0 and var fpm ? (fpm + (rateFpm ?? fpm)) / 2 : rateFpm) / 60;
        if (drop is > 0 and var feet && sink is > 0.5 and var perSecond) return Math.Min(speed * Math.Min(feet / perSecond, seconds), step);
        return step / 2 <= AboutAlongFt - PointStepFt / 2 ? step / 2 : null;
    }

    // Adding zero turns a minus zero into zero.
    private static double Rounded(double feet, double to) => Math.Round(feet / to, MidpointRounding.AwayFromZero) * to + 0.0;

    /// <summary>A position in feet from another one: flat, which is right to inches over a runway.</summary>
    private static (double East, double North) From(double lat0, double lon0, double lat, double lon)
    {
        const double perDegree = 3440.065 * Math.PI / 180 * FeetPerNm;
        return (Geo.TurnDeg(lon0, lon) * Math.Cos((lat0 + lat) / 2 * Math.PI / 180) * perDegree, (lat - lat0) * perDegree);
    }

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
            _length = Math.Sqrt(far.East * far.East + far.North * far.North);
            _way = (far.East / _length, far.North / _length);
            HeadingDeg = Degrees(far.East, far.North);
        }

        public double HeadingDeg { get; }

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
