using WayPoint.Core.Sim;

namespace WayPoint.Core.Places;

/// <summary>None is a place too: on an airport that was read, but on nothing it has.</summary>
public enum PlaceKind { None, Stand, Taxiway, Runway }

/// <summary>
/// Where the aircraft is, not what it does: rolling over a stand gives Stand and crossing a runway gives Runway.
/// Before telling "parked" the caller asks for standing, before "lined up" for the heading.
/// </summary>
/// <param name="Name">As the pilot reads it; null when the sim has no usable one.</param>
/// <param name="Airport">Null only on a runway that none of the maps has.</param>
/// <param name="RunwayHeadingDeg">True, of the end in the name.</param>
public sealed record Place(PlaceKind Kind, string? Name, string? Airport, double? RunwayHeadingDeg = null);

public static class PlaceFinder
{
    public const double ReachM = 8_000;
    private const double MetresPerDegree = 111_319.5;

    /// <summary>Null: not read, because no map reaches the aircraft, or it is not known to be on the ground, or where.</summary>
    public static Place? Find(IReadOnlyList<AirportMap> maps, SimSample sample)
    {
        if (sample is not { OnGround: true, Latitude: { } lat, Longitude: { } lon }) return null;
        AirportMap? nearest = null;
        var reach = ReachM;
        foreach (var map in maps)
            if (Reaches(map, lat, lon, out var m) && m <= reach) (nearest, reach) = (map, m);
        if (nearest is null) return null;
        return sample.OnRunway == true ? Runway(maps, lat, lon, sample.HeadingTrueDeg)
            : Stand(maps, lat, lon) ?? Taxiway(maps, lat, lon) ?? new(PlaceKind.None, null, nearest.Ident);
    }

    private static Place Runway(IReadOnlyList<AirportMap> maps, double lat, double lon, double? heading)
    {
        var place = new Place(PlaceKind.Runway, null, null);
        var least = double.MaxValue;
        foreach (var map in maps)
        {
            if (!Reaches(map, lat, lon, out _)) continue;
            foreach (var runway in map.Runways)
            {
                var (east, north) = Metres(runway.Latitude, runway.Longitude, lat, lon);
                var (sin, cos) = Math.SinCos(runway.HeadingDeg * Math.PI / 180);
                if (!(Math.Abs(east * sin + north * cos) <= runway.LengthM / 2 && Math.Abs(east * cos - north * sin) <= runway.WidthM / 2)) continue;
                var off = heading is { } h ? Math.Abs(Geo.TurnDeg(runway.HeadingDeg, h)) : (double?)null;
                // Where two runways cross, the one the aircraft is more in line with.
                var askew = off is { } o ? Math.Min(o, 180 - o) : 90;
                if (askew >= least) continue;
                least = askew;
                place = off is null ? new(PlaceKind.Runway, null, map.Ident)
                    : off <= 90 ? new(PlaceKind.Runway, PlaceName.Runway(runway.First), map.Ident, runway.HeadingDeg)
                    : new(PlaceKind.Runway, PlaceName.Runway(runway.Second), map.Ident, (runway.HeadingDeg + 180) % 360);
            }
        }
        return place;
    }

    private static Place? Stand(IReadOnlyList<AirportMap> maps, double lat, double lon)
    {
        (AirportMap Map, AirportStand Stand)? best = null;
        var least = double.MaxValue;
        foreach (var map in maps)
        {
            if (!Reaches(map, lat, lon, out _)) continue;
            var (east, north) = Metres(map.Latitude, map.Longitude, lat, lon);
            for (var i = 0; i < map.Stands.Count; i++)
            {
                var stand = map.Stands[i];
                if (stand.Type is 11 or 12 or 13) continue;
                var off = Length(east - stand.EastM, north - stand.NorthM);
                if (off <= stand.RadiusM && off < least) (best, least) = ((map, stand), off);
            }
        }
        return best is { } b ? new(PlaceKind.Stand, PlaceName.Stand(b.Stand), b.Map.Ident) : null;
    }

    private static Place? Taxiway(IReadOnlyList<AirportMap> maps, double lat, double lon)
    {
        (AirportMap Map, TaxiPath Path)? best = null;
        var least = double.MaxValue;
        foreach (var map in maps)
        {
            if (!Reaches(map, lat, lon, out _)) continue;
            var (east, north) = Metres(map.Latitude, map.Longitude, lat, lon);
            var points = map.Points;
            for (var i = 0; i < map.Paths.Count; i++)
            {
                var path = map.Paths[i];
                if (path.Type is not (1 or 4 or 5) || (uint)path.Start >= (uint)points.Count || (uint)path.End >= (uint)points.Count) continue;
                var off = OffLine(east, north, points[path.Start], points[path.End]);
                if (off <= path.WidthM / 2 && off < least) (best, least) = ((map, path), off);
            }
        }
        if (best is not { } b) return null;
        var name = (uint)b.Path.NameIndex < (uint)b.Map.Names.Count ? b.Map.Names[b.Path.NameIndex] : null;
        return new(PlaceKind.Taxiway, PlaceName.Taxiway(name), b.Map.Ident);
    }

    private static bool Reaches(AirportMap map, double lat, double lon, out double metres)
    {
        var (east, north) = Metres(map.Latitude, map.Longitude, lat, lon);
        return (metres = Length(east, north)) <= ReachM;
    }

    private static (double East, double North) Metres(double fromLat, double fromLon, double lat, double lon) =>
        (Math.IEEERemainder(lon - fromLon, 360) * MetresPerDegree * Math.Cos(fromLat * Math.PI / 180), (lat - fromLat) * MetresPerDegree);

    private static double Length(double east, double north) => Math.Sqrt(east * east + north * north);

    /// <summary>In metres, to where a take-off on this end begins.</summary>
    public static double ToEnd(AirportRunway runway, bool first, double lat, double lon)
    {
        var (sin, cos) = Math.SinCos(runway.HeadingDeg * Math.PI / 180);
        var (east, north) = Metres(runway.Latitude, runway.Longitude, lat, lon);
        var back = first ? runway.LengthM / 2 : -runway.LengthM / 2;
        return Length(east + sin * back, north + cos * back);
    }

    /// <summary>In metres, to the nearest point of its centreline.</summary>
    public static double OffRunway(AirportRunway runway, double lat, double lon)
    {
        var (sin, cos) = Math.SinCos(runway.HeadingDeg * Math.PI / 180);
        var (east, north) = Metres(runway.Latitude, runway.Longitude, lat, lon);
        return Length(Math.Max(0, Math.Abs(east * sin + north * cos) - runway.LengthM / 2), east * cos - north * sin);
    }

    /// <inheritdoc cref="OffRunway(AirportRunway, double, double)"/>
    public static double OffRunway(Airports.RunwayEnd end, double lat, double lon)
    {
        var (east, north) = Metres(end.Lat, end.Lon, lat, lon);
        var (farE, farN) = Metres(end.Lat, end.Lon, end.FarLat, end.FarLon);
        return OffLine(east, north, new(0, 0), new(farE, farN));
    }

    private static double OffLine(double east, double north, TaxiPoint a, TaxiPoint b)
    {
        double alongE = b.EastM - a.EastM, alongN = b.NorthM - a.NorthM, e = east - a.EastM, n = north - a.NorthM;
        var squared = alongE * alongE + alongN * alongN;
        var part = squared == 0 ? 0 : Math.Clamp((e * alongE + n * alongN) / squared, 0, 1);
        return Length(e - part * alongE, n - part * alongN);
    }
}
