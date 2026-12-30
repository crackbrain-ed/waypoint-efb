using WayPoint.Core.Airports;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Places;

/// <summary>
/// How much of the way to the line of the departure runway the taxi has behind it. It is measured from the farthest point of this taxi and only
/// grows: a wavering reading, a taxiway that leads away and a second without a reading hold it.
/// </summary>
/// <param name="FarM">The farthest since this runway is the one.</param>
/// <param name="From">What was behind when this runway became the one.</param>
/// <param name="Share">From 0 to 1, on the runway's line.</param>
public sealed record TaxiWay(string Runway, double FarM, double From, double Share)
{
    /// <summary>The page gets it in steps of this size.</summary>
    private const int Steps = 50;

    /// <summary>Always down, so that the aircraft is never shown ahead of its place.</summary>
    public double Shown => Math.Round(Math.Floor(Share * Steps + 1e-9) / Steps, 2);

    /// <param name="metres">To the nearest point of the runway's line; null while that is not known.</param>
    /// <returns>Null outside of the taxi to the runway, and after a rejected take-off.</returns>
    public static TaxiWay? Next(TaxiWay? was, GroundState? ground, string? runway, double? metres)
    {
        if (ground is not { Stage: FlightStage.TaxiOut, Rejected: null }) return null;
        if (ground.Now?.Part != GroundPart.TaxiOut || runway is null || metres is not { } left || !double.IsFinite(left)) return was;
        var way = was is not null && was.Runway == runway ? was : new(runway, left, was?.Share ?? 0, was?.Share ?? 0);
        var far = Math.Max(way.FarM, left);
        return way with { FarM = far, Share = far > 0 ? Math.Max(way.Share, way.From + (1 - way.From) * (1 - left / far)) : way.Share };
    }

    /// <summary>From the airport's map, else from the app's own list. Null: the airport or the runway is in neither, or the aircraft is not at that airport.</summary>
    public static double? Left(IReadOnlyList<AirportMap> maps, RunwayDirectory runways, string? airport, string? runway, SimSample sample)
    {
        if (airport is null || runway is null || sample is not { OnGround: true, Slew: not true, Latitude: { } lat, Longitude: { } lon }) return null;
        static string Bare(string name) => name.StartsWith('0') ? name[1..] : name;
        var name = Bare(runway);
        bool Is(RunwayName end) => PlaceName.Runway(end) is { } full && Bare(full["Runway ".Length..]) == name;
        double? left = maps.FirstOrDefault(m => m.Ident == airport)?.Runways.FirstOrDefault(r => Is(r.First) || Is(r.Second)) is { } read ? PlaceFinder.OffRunway(read, lat, lon)
            : runways.Ends(airport).FirstOrDefault(e => Bare(e.Name) == name) is { } listed ? PlaceFinder.OffStrip(lat, lon, (listed.Lat, listed.Lon), (listed.FarLat, listed.FarLon)) : null;
        return left <= PlaceFinder.ReachM ? left : null;
    }
}
