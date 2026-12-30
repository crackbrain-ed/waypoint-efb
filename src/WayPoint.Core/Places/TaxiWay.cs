using WayPoint.Core.Airports;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Places;

/// <summary>How much of the way to where the take-off begins is behind the taxi. It only grows: what wavers, leads away or is not read holds it.</summary>
/// <param name="FarM">The farthest since this runway is the one.</param>
/// <param name="From">What was behind when this runway became the one.</param>
/// <param name="Share">From 0 to 1, where the runway begins.</param>
public sealed record TaxiWay(string Runway, double FarM, double From, double Share)
{
    /// <summary>The page gets it in steps of this size.</summary>
    private const int Steps = 50;
    /// <summary>A few metres are no large part of a taxi: one that begins beside the runway's beginning would be at its end at once.</summary>
    private const double ShortestM = 500;

    /// <summary>Always down, so that the aircraft is never shown ahead of its place.</summary>
    public double Shown => Math.Round(Math.Floor(Share * Steps + 1e-9) / Steps, 2);

    /// <param name="metres">To the beginning of the runway in use; null while that is not known.</param>
    /// <returns>Null outside of the taxi to the runway, and after a rejected take-off.</returns>
    public static TaxiWay? Next(TaxiWay? was, GroundState? ground, string? runway, double? metres)
    {
        if (ground is not { Stage: FlightStage.TaxiOut, Rejected: null }) return null;
        if (ground.Now?.Part != GroundPart.TaxiOut || runway is null || metres is not { } left || !double.IsFinite(left)) return was;
        var way = was is not null && was.Runway == runway ? was : new(runway, left, was?.Share ?? 0, was?.Share ?? 0);
        var far = Math.Max(way.FarM, left);
        return way with { FarM = far, Share = Math.Max(way.Share, way.From + (1 - way.From) * (far - left) / Math.Max(far, ShortestM)) };
    }

    /// <summary>In metres, from the airport's map, else from the app's own list. Null where neither has the runway, and at another airport.</summary>
    /// <param name="now">The place read now, where one is.</param>
    public static double? Left(IReadOnlyList<AirportMap> maps, RunwayDirectory runways, string? airport, string? runway, SimSample sample, Place? now = null)
    {
        if (airport is null || runway is null || sample is not { OnGround: true, Slew: not true, Latitude: { } lat, Longitude: { } lon }) return null;
        static string Bare(string name) => name.StartsWith('0') ? name[1..] : name;
        var name = Bare(runway);
        bool Is(RunwayName end) => PlaceName.Runway(end) is { } full && Bare(full["Runway ".Length..]) == name;
        var map = maps.FirstOrDefault(m => m.Ident == airport);
        double? left = map?.Runways.FirstOrDefault(r => Is(r.First) || Is(r.Second)) is { } read ? PlaceFinder.ToEnd(read, Is(read.First), lat, lon)
            : runways.Ends(airport).FirstOrDefault(e => Bare(e.Name) == name) is { } listed ? Geo.DistanceNm(listed.Lat, listed.Lon, lat, lon) * MetresPerNm : null;
        if (!(left <= PlaceFinder.ReachM)) return null;
        var at = now is { Kind: not PlaceKind.None, Airport: { } named } ? named : Nearest(maps, map is null ? runways : RunwayDirectory.Empty, lat, lon);
        return at == airport ? left : null;
    }

    private const double MetresPerNm = 1852;

    /// <summary>The airport of the nearest runway. One that neither the maps nor the list hold can't be seen: the nearest known one counts then.</summary>
    private static string? Nearest(IReadOnlyList<AirportMap> maps, RunwayDirectory runways, double lat, double lon) => maps
        .SelectMany(m => m.Runways.Select(r => (Airport: m.Ident, Off: PlaceFinder.OffRunway(r, lat, lon))))
        // The list is asked by the runways' ends, and a long runway is beside the aircraft with both far away.
        .Concat(runways.Near(lat, lon, 2 * PlaceFinder.ReachM / MetresPerNm).Select(e => (e.Airport, Off: PlaceFinder.OffRunway(e, lat, lon))))
        .OrderBy(r => r.Off).Select(r => r.Airport).FirstOrDefault();
}
