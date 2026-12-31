using WayPoint.Core.Airports;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Plans;

/// <summary>The way flown in the last minutes, and where it leads other than the plan. In memory only: a restart, a pause or a gap begins it anew.</summary>
public sealed class TurnWatch
{
    /// <summary>Longer than a departure turn or the way in of a hold closes on an airport.</summary>
    public static readonly TimeSpan Steady = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan NoClimb = TimeSpan.FromMinutes(1);
    public const double AboveFt = 10_000, BelowPlannedFt = 2_000;
    /// <summary>On a usual way down an aircraft this far out is still well above the height below which nothing is asked.</summary>
    public const double NearNm = 60;
    /// <summary>Nearer than this to the airport the pilot said, no way flown takes it back.</summary>
    public const double KeptWithinNm = 30;
    /// <summary>On the way to the destination and still far from it, only one this low and this far below its level comes down for another airport.</summary>
    public const double LowOnTheWayFt = 20_000, FarBelowPlannedFt = 10_000;
    /// <summary>So near is asked for an airport on the way where nothing says how far the descent leads.</summary>
    private const double UnsureNm = 30;
    /// <summary>Of each mile flown so much has to go to a place, or away from it: within 60 degrees of it.</summary>
    private const double Share = 0.5;
    /// <summary>By the way of the last three minutes.</summary>
    private const double AboutAsAheadDeg = 15;
    private const double LevelWithinFt = 100, DescendsFt = 300;
    /// <summary>Nothing flies so far in a second: it was moved.</summary>
    private const double JumpNm = 0.4;
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(15), Gap = TimeSpan.FromSeconds(45);

    private readonly record struct Point(DateTimeOffset At, double Lat, double Lon, double Ft, double Seconds);
    private readonly List<Point> _way = [];

    public void Forget() => _way.Clear();

    /// <param name="sample">Null while nothing is read, and in a pause.</param>
    public bool Look(SimSample? sample, DateTimeOffset now)
    {
        if (sample is not { OnGround: false, Slew: not true, Latitude: { } lat, Longitude: { } lon, AltitudeFt: { } feet })
        {
            Forget();
            return false;
        }
        var flown = 0d;
        if (_way.Count > 0)
        {
            var last = _way[^1];
            var went = now - last.At;
            if (went >= TimeSpan.Zero && went < Step) return false;
            if (went < TimeSpan.Zero || went > Gap || Geo.DistanceNm(last.Lat, last.Lon, lat, lon) > JumpNm * went.TotalSeconds * Math.Max(1, sample.SimRate ?? 1)) Forget();
            else flown = last.Seconds + went.TotalSeconds * (sample.SimRate is > 0 and < 1 and var slow ? slow : 1);
        }
        _way.Add(new(now, lat, lon, feet, flown));
        _way.RemoveAll(p => flown - p.Seconds > (Steady + Gap).TotalSeconds);
        return true;
    }

    public bool Nears((double Lat, double Lon) place) => Goes(place, 1);
    public bool Leaves((double Lat, double Lon) place) => Goes(place, -1);

    private bool Goes((double Lat, double Lon) place, int way) => Last(Steady) is { } from
        && Enumerable.Range(from + 1, _way.Count - from - 1).All(i => Closed(i - 1, i, place) * way is > 0 and var nm && nm >= Share * Flown(i));

    /// <summary>The share of the miles flown that went towards it; null when they were not read.</summary>
    public double? Towards((double Lat, double Lon) place) => Last(Steady) is { } from
        && Enumerable.Range(from + 1, _way.Count - from - 1).Sum(Flown) is > 0 and var nm ? Closed(from, _way.Count - 1, place) / nm : null;

    private double Flown(int i) => Geo.DistanceNm(_way[i - 1].Lat, _way[i - 1].Lon, _way[i].Lat, _way[i].Lon);
    private double Closed(int from, int to, (double Lat, double Lon) p) => Geo.DistanceNm(_way[from].Lat, _way[from].Lon, p.Lat, p.Lon) - Geo.DistanceNm(_way[to].Lat, _way[to].Lon, p.Lat, p.Lon);

    /// <summary>Where the last so many minutes begin; null when the way is shorter.</summary>
    private int? Last(TimeSpan time) => _way.FindLastIndex(p => _way[^1].Seconds - p.Seconds >= time.TotalSeconds) is >= 0 and var i ? i : null;

    /// <summary>High enough to be asked anything. The field's height not known, the height above the ground decides.</summary>
    public static bool High(SimSample? sample, double? fieldFt) => sample is { AltitudeFt: >= AboveFt and var feet }
        && (fieldFt is { } field ? feet - field : sample.HeightAboveGroundFt) >= AboveFt;

    /// <summary>The airport it goes to instead of the destination. Null: it can't be told, or it goes there.</summary>
    public (bool Back, string Icao)? Instead(PlanSummary plan, SimSample sample, FlightStage? stage, Func<double, IEnumerable<Airport>> near, Func<string, (double Lat, double Lon)?> placeOf)
    {
        if (stage is not (FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach)
            || plan is not { Origin: { Lat: { } fromLat, Lon: { } fromLon }, Destination: { Lat: { } toLat, Lon: { } toLon } }) return null;
        var whole = HeadingWatch.WholeNm(plan);
        // Back to where it began, or next to it, is no other airport.
        if (whole < HeadingWatch.NearNm || _way.Count == 0 || Geo.DistanceNm(_way[^1].Lat, _way[^1].Lon, toLat, toLon) <= HeadingWatch.FarFrom(whole)
            || Towards((toLat, toLon)) is not { } share || Last(NoClimb) is not { } from) return null;
        var (feet, minute) = (_way[^1].Ft, _way.Skip(from).ToList());
        var level = sample.PressureAltitudeFt ?? feet;
        var comesDown = minute[0].Ft - feet >= DescendsFt;
        if (share < Share && Nears((fromLat, fromLon)) && feet - minute.Min(p => p.Ft) <= LevelWithinFt
            && (comesDown || level < plan.InitialAltitudeFt - BelowPlannedFt)) return (true, plan.Origin.Icao);
        var onTheWay = share >= Share;
        // Low for the whole minute: one that levels off soon after is still on its way.
        if (onTheWay && !(comesDown && level + minute[0].Ft - feet < LowOnTheWayFt && level < plan.InitialAltitudeFt - FarBelowPlannedFt)) return null;
        // Nothing says how high the field is: over the ground is never higher.
        if (stage is not (FlightStage.Descent or FlightStage.Approach) || sample.HeightAboveGroundFt < AboveFt) return null;
        var there = Geo.DistanceNm(_way[^1].Lat, _way[^1].Lon, toLat, toLon);
        var down = Enumerable.Range(from + 1, _way.Count - from - 1).Sum(Flown) is > 0 and var miles && plan.Destination.ElevationFt is { } field
            ? (feet - field) * miles / (minute[0].Ft - feet) : (double?)null;
        var ahead = near(NearNm).Where(a => a.Icao != plan.Origin.Icao && a.Icao != plan.Destination.Icao && (a.Size <= 1 || a.Icao == plan.Alternate))
            .Select(a => (Airport: a, Place: placeOf(a.Icao))).Where(a => a.Place is { } p && Nears(p) && (!onTheWay || ComesDownAt(p)))
            .Select(a => (a.Airport, Off: Math.Acos(Math.Clamp(Towards(a.Place!.Value) ?? 0, -1, 1)) * 180 / Math.PI)).OrderBy(a => a.Off).ToList();
        // The direction comes first: only among those about as straight ahead as the straightest do the alternate and the size count.
        return ahead.Where(a => a.Off - ahead[0].Off <= AboutAsAheadDeg)
            .OrderByDescending(a => a.Airport.Icao == plan.Alternate).ThenBy(a => a.Airport.Size)
            .Select(a => ((bool, string)?)(false, a.Airport.Icao)).FirstOrDefault();

        // Both lie ahead: up to the middle between them the descent ends nearer to the first.
        bool ComesDownAt((double Lat, double Lon) p) => Geo.DistanceNm(_way[^1].Lat, _way[^1].Lon, p.Lat, p.Lon) is var nm && (down is { } end ? end < (nm + there) / 2 : nm <= UnsureNm);
    }
}
