using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

public enum NetworkStationKind { Delivery, Ground, Tower, Departure, Approach, Centre, FlightService, Atis, Supervisor, Other }

/// <summary>What a flying network says of itself once. A part it leaves out is not offered.</summary>
public sealed record FlyingNetworkFacts
{
    /// <summary>The names others know it by, such as an airline's list of events.</summary>
    public ImmutableList<string> Names { get; init; } = [];
    public DoneBy Filing { get; init; } = DoneBy.None;
    /// <summary>The key under which a plan carries its filing link for this network.</summary>
    public string? FilingLinkKey { get; init; }
    /// <summary>Null: leaving and rejoining in a flight is not allowed there, or it is not known to be.</summary>
    public StepAway? StepAway { get; init; }
    /// <summary>The plugin ids of the client programs it is flown with. The client names the network too, or they are no pair.</summary>
    public ImmutableList<string> Clients { get; init; } = [];
}

/// <param name="Longest">How long a flight may be away; null when the network sets no limit.</param>
public sealed record StepAway(TimeSpan? Longest);

/// <summary>One aircraft connected to the network. It never carries whose it is.</summary>
public sealed record NetworkConnection(string Callsign, double? Lat, double? Lon, double? LevelFt, DateTimeOffset? Since);

/// <summary>A flight plan as the network holds it. A field it does not give is null.</summary>
/// <param name="Connected">Whether it is on a connection; null when the network does not tell.</param>
public sealed record FiledPlan(string? Callsign, string? From, string? To, string? Alternate, string? Level, string? Route, string? AircraftType,
    string? Remarks, bool? Connected);

/// <param name="Airport">The airport it serves; null when that can't be told, or it serves none.</param>
public sealed record NetworkStation(string Name, NetworkStationKind Kind, string? Airport, string? Frequency);

public sealed record MapPoint(double Lat, double Lon);

/// <param name="Rings">Each a closed line round an area.</param>
public sealed record StationOutline(string Station, ImmutableList<ImmutableList<MapPoint>> Rings);

public sealed record NetworkFlight(string? Callsign, string? From, string? To, DateTimeOffset? StartedAt, DateTimeOffset? EndedAt);

/// <summary>
/// The network a flight is flown on. Every part but <see cref="Facts"/> is optional. How often its feed may be read is
/// declared with its site; the pilot's id there is one of its settings.
/// </summary>
public interface IFlyingNetwork : IRole
{
    FlyingNetworkFacts Facts { get; }

    Task<Answer<ImmutableList<NetworkConnection>>> OnlineAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<NetworkConnection>>();

    /// <summary>The pilot's own connections; empty when there are none.</summary>
    /// <param name="memberId">The flight's network id.</param>
    Task<Answer<ImmutableList<NetworkConnection>>> MineAsync(string memberId, CancellationToken ct) =>
        Answer.NoneAsync<ImmutableList<NetworkConnection>>();

    /// <summary>The pilot's own plans; empty when none is filed.</summary>
    Task<Answer<ImmutableList<FiledPlan>>> FiledAsync(string memberId, CancellationToken ct) => Answer.NoneAsync<ImmutableList<FiledPlan>>();

    Task<Answer<ImmutableList<NetworkStation>>> StationsAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<NetworkStation>>();

    /// <summary>The kind of a station by its name alone, as a message's sender. One it can't place is <see cref="NetworkStationKind.Other"/>.</summary>
    Answer<NetworkStationKind> KindOf(string station) => Answer.NotGiven<NetworkStationKind>();

    Task<Answer<ImmutableList<StationOutline>>> OutlinesAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<StationOutline>>();

    /// <summary>The ATIS texts of an airport; empty when none is on.</summary>
    Task<Answer<ImmutableList<string>>> AtisAsync(string airport, CancellationToken ct) => Answer.NoneAsync<ImmutableList<string>>();

    Task<Answer<ImmutableList<NetworkFlight>>> HistoryAsync(string memberId, CancellationToken ct) => Answer.NoneAsync<ImmutableList<NetworkFlight>>();

    Task<Answer<ImmutableList<ServiceEvent>>> EventsAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<ServiceEvent>>();

    /// <summary>The pilot's flight on a map. Text from outside: opened only on one of the plugin's declared hosts.</summary>
    Answer<string> MapLink(string callsign) => Answer.NotGiven<string>();
}

/// <summary><c>action.file</c>, by the flying network.</summary>
public interface IFilesPlans : IAct
{
    Task<Answer<ActState>> FileAsync(FilingHandOver plan, CancellationToken ct);
}
