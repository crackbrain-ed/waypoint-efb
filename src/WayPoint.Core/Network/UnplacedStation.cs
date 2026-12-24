using WayPoint.Core.Sim;

namespace WayPoint.Core.Network;

/// <summary>A centre or approach online without an outline, and where it may be.</summary>
/// <param name="Airport">Where its airport lies; null when it has none, or that is not known. Then the station's own areas near it count.</param>
internal sealed record UnplacedStation(Station Station, (double Lat, double Lon)? Airport)
{
    /// <summary>
    /// Round its airport. Of the approaches with an outline half reach no farther than 53 nm from their airport and 99 in 100 no
    /// farther than 211 nm. One in a hundred reaches farther: one of that kind without an outline can be missed beyond this.
    /// </summary>
    public const double AirportNm = 220;

    /// <summary>Those of them that cover an area at all: a tower has its airport.</summary>
    /// <param name="airportAt">Where an airport lies, by its ICAO code.</param>
    public static List<UnplacedStation> Of(IEnumerable<Station> stations, Func<string, (double Lat, double Lon)?>? airportAt) =>
        [.. stations.Where(s => s.Kind != StationKind.Tower && s.Outlines.Count == 0)
            .Select(s => new UnplacedStation(s, s is { Kind: StationKind.Approach, Airport: { } airport } ? airportAt?.Invoke(airport) : null))];

    /// <summary>Nothing says where it is.</summary>
    public bool Nowhere => Airport is null && Station.Near.Count == 0;

    /// <summary>
    /// Whether it is told as near the aircraft. One that may be anywhere is told where its name begins like the area: told everywhere,
    /// it would be told on every flight. The route it leaves unknown all the same.
    /// </summary>
    public bool ToldAt(double lat, double lon) => Nowhere ? Station.Alike.Any(o => o.Holds(lat, lon)) : MayCover(lat, lon);

    public bool MayCover(double lat, double lon) => Airport is { } a ? Geo.DistanceNm(a.Lat, a.Lon, lat, lon) <= AirportNm : Station.Near.Any(o => o.Holds(lat, lon));
}
