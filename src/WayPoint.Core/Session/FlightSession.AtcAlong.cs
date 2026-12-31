using WayPoint.Core.Network;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>The ATC online where the aircraft was, kept with a flight on the network.</summary>
public sealed partial class FlightSession
{
    /// <summary>The last look kept, and of which flight.</summary>
    private (string Id, DateTimeOffset At)? _atcKept;

    private DateTimeOffset? AtcKeptAt(StoredFlight flight) => _atcKept is { } last && last.Id == flight.Id ? last.At : null;

    /// <summary>With each look, from off blocks on.</summary>
    private void KeepAtc(StoredFlight flight, NetworkFlow network, DateTimeOffset now)
    {
        var sample = LoadedSample(now);
        if (flight.Atc.Count == 0 && FlightFigures.Times(flight.Stages).OffBlocks is null && !(sample is not null && FlightPresence.InAir(sample))) return;
        (double Lat, double Lon)? at = sample is { Latitude: { } lat, Longitude: { } lon } ? (lat, lon) : null;
        var low = sample is not { OnGround: false, HeightAboveGroundFt: >= AtcAlong.LowFt };
        var around = at is { } b ? CodesAround(flight, b) : [];
        var online = network.Fresh(now) ? network.Atc.Select(s => Named(s, around)).ToList() : null;
        var seen = AtcAlong.Seen(online, network.Places == PlacesTold.Known ? network.Areas : [],
            at, low, at is { } a ? NearAirports(flight, a, sample?.OnGround == true) : [], around, AirportAt, now);
        SetAtc(flight, AtcAlong.Look(flight.Atc, seen, now, AtcKeptAt(flight)));
        _atcKept = (flight.Id, now);
    }

    /// <summary>
    /// The departure and the destination, by the plan, else as the flight was started. After a landing also the airport it stands on,
    /// when no other is near: then that is where it landed. Without a place nothing is near it.
    /// </summary>
    private List<string> NearAirports(StoredFlight flight, (double Lat, double Lon) at, bool onGround)
    {
        var plan = Plan?.Picked;
        List<string> near = [];
        void Add(string? icao, double? lat, double? lon)
        {
            if (icao is not { Length: > 0 }) return;
            var place = lat is { } y && lon is { } x ? (y, x) : AirportAt(icao);
            if (place is { } p && Geo.DistanceNm(p.Item1, p.Item2, at.Lat, at.Lon) <= AtcSpans.AtAirportNm) near.Add(icao);
        }
        Add(plan?.Origin.Icao ?? flight.Start?.From, plan?.Origin.Lat, plan?.Origin.Lon);
        Add(plan?.Destination.Icao ?? flight.Start?.To, plan?.Destination.Lat, plan?.Destination.Lon);
        if (flight.State.Going?.To is { } to && !near.Contains(to.Airport)) Add(to.Airport, null, null);
        if (onGround && HasLanded(flight) && Directory?.Near(at.Lat, at.Lon, AtcSpans.AtAirportNm).Take(2).ToList() is [var landed]) near.Add(landed);
        return near;
    }

    /// <summary>Of the airports around the aircraft; where the file has none, of the departure and the destination.</summary>
    private IReadOnlyList<string> CodesAround(StoredFlight flight, (double Lat, double Lon) at) =>
        Directory?.Near(at.Lat, at.Lon, AtcAlong.RegionNm).ToList() is { Count: > 0 } around ? around
            : [.. new[] { Plan?.Picked?.Origin.Icao ?? flight.Start?.From, Plan?.Picked?.Destination.Icao ?? flight.Start?.To }.OfType<string>()];

    /// <summary>A tower the network's plugin finds no airport for, named by the three letters of one in the file.</summary>
    private Station Named(Station s, IReadOnlyList<string> around) =>
        s is { Kind: StationKind.Tower, Airport: null, Prefix: { Length: 3 } code } && Directory?.ByThreeLetters(code, around) is { } icao ? s with { Airport = icao } : s;

    private void SetAtc(StoredFlight flight, IReadOnlyList<AtcSpanRow> rows)
    {
        if (ReferenceEquals(rows, flight.Atc)) return;
        flight.Atc = rows;
        _recorder.Touch();
    }
}
