using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Network;

public enum StationKind { Centre, Approach, Tower }

/// <summary>One ATC position online, and where it is. Without an outline that can't be told, except a tower's, by its airport.</summary>
/// <param name="Airport">The airport it serves, if it is one's.</param>
/// <param name="Prefix">The code its name begins with.</param>
public sealed record Station(
    string Callsign, string Frequency, StationKind Kind, string? Name, string? Airport, IReadOnlyList<Outline> Outlines, string? Prefix, IReadOnlyList<Outline> Near)
{
    /// <summary>With no place at all: the areas whose names begin like its own. Only a hint.</summary>
    public IReadOnlyList<Outline> Alike { get; init; } = [];

    public bool Holds(double lat, double lon) => Outlines.Any(o => o.Holds(lat, lon));

    /// <summary>Null for what is not ATC: an observer, a supervisor, an ATIS, and any station of a kind the network can't tell.</summary>
    /// <param name="place">Null when nothing is known of it.</param>
    /// <param name="given">Whether the network gives places at all. If not, the airport is the one the name says.</param>
    public static Station? Of(NetworkStation s, StationPlace? place, bool given)
    {
        StationKind? kind = s.Kind switch
        {
            NetworkStationKind.Delivery or NetworkStationKind.Ground or NetworkStationKind.Tower => StationKind.Tower,
            NetworkStationKind.Departure or NetworkStationKind.Approach => StationKind.Approach,
            NetworkStationKind.Centre or NetworkStationKind.FlightService => StationKind.Centre,
            _ => null,
        };
        if (kind is not { } atc || !s.Controls) return null;
        var airport = atc == StationKind.Centre ? null : given ? place?.Airport : Events.EventsDocument.IsIcao(s.Airport) ? s.Airport : null;
        return new(s.Name, s.Frequency, atc, place?.Called, airport, place?.Outlines ?? [], s.Airport, place?.Near ?? []) { Alike = place?.Alike ?? [] };
    }
}
