using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

public enum NetworkStationKind { Delivery, Ground, Tower, Departure, Approach, Centre, FlightService, Atis, Supervisor, Other }

/// <summary>What a flying network says of itself once. A part it leaves out is not offered.</summary>
public sealed record FlyingNetworkFacts
{
    /// <summary>The names others know it by, such as an airline's list of events.</summary>
    public ImmutableList<string> Names { get; init; } = [];
    /// <summary>A link or a page is declared with <see cref="PluginManifest.Filing"/>; without it nothing can be filed there.</summary>
    public DoneBy Filing { get; init; } = DoneBy.None;
    /// <summary>The key under which a plan carries its filing link for this network.</summary>
    public string? FilingLinkKey { get; init; }
    /// <summary>Leaving and rejoining in a flight is allowed there. False also when it is not known to be.</summary>
    public bool StepAway { get; init; }
    /// <summary>The key of the declared site its events are read at, for the time of the next reading; null when it says none.</summary>
    public string? EventsSite { get; init; }
    /// <summary>The plugin ids of the client programs it is flown with. The client names the network too, or they are no pair.</summary>
    public ImmutableList<string> Clients { get; init; } = [];
}

/// <summary>A flight plan as the network holds it. What it does not give, or could not be read, is null.</summary>
/// <param name="Alternate">Empty when it was filed without one.</param>
/// <param name="Level">As it is written there.</param>
/// <param name="FiledAt">On a connection: when the network last heard of it, where it says no other time.</param>
public sealed record FiledPlan(string? Callsign, string? From, string? To, string? Alternate, string? Level, string? AircraftType, string? Route,
    DateTimeOffset? FiledAt)
{
    /// <summary>The off-block time it was filed with, UTC, in four digits: "1005".</summary>
    public string? OffBlock { get; init; }
}

/// <summary>The pilot's own connection.</summary>
/// <param name="Squawk">What the pilot sends.</param>
/// <param name="AssignedSquawk">As the network gives it, also when it stands for none.</param>
public sealed record OwnConnection(string Callsign, string? Squawk, string? AssignedSquawk, FiledPlan? Plan)
{
    /// <summary>
    /// When it began, by the network's own clock: the same for as long as it lasts, later for the next one. Null when the network does not tell.
    /// A plan is then looked for only once the feed can no longer show the connection before.
    /// </summary>
    public DateTimeOffset? Since { get; init; }
}

/// <param name="Airport">The airport's code its name begins with; null without one. Whether it is an airport's, the core judges.</param>
public sealed record NetworkStation(string Name, NetworkStationKind Kind, string? Airport, string Frequency)
{
    /// <summary>False for one that only listens, whatever its name says.</summary>
    public bool Controls { get; init; } = true;
}

/// <summary>Who is online, from one reading of the network's feed.</summary>
/// <param name="MadeAt">The feed's own stamp: one that stands still is old.</param>
/// <param name="Mine">Null when the pilot is not connected, or no id was given.</param>
/// <param name="FiledAhead">A plan of the pilot's that is on no connection.</param>
/// <param name="Others">The callsigns of everybody else who flies. Whose they are is never said.</param>
public sealed record NetworkLook(DateTimeOffset? MadeAt, OwnConnection? Mine, FiledPlan? FiledAhead, ImmutableList<string> Others,
    ImmutableList<NetworkStation> Stations)
{
    /// <summary>For an answer from a reading made before: the time that one was asked at. Null when it was read just now.</summary>
    public DateTimeOffset? KeptFrom { get; init; }
    /// <summary>A station may be online that is not in the list, because it could not be read. Then nobody is said to be missing anywhere.</summary>
    public bool StationsMissing { get; init; }
    /// <summary>Who flies and what is filed ahead were both read to the last entry, and neither was empty: a plan that is not told is not on the network. False where that is not known.</summary>
    public bool PlansWhole { get; init; }
}

/// <summary>Where a station is.</summary>
/// <param name="Station">Its name.</param>
/// <param name="Called">What its area is called, in plain words.</param>
/// <param name="Airport">The airport it serves; null when it serves none, or that can't be told.</param>
/// <param name="Outlines">Its area, all heights together; empty when that is not known.</param>
/// <param name="Near">Without an outline: the areas it is likely near.</param>
public sealed record StationPlace(string Station, string? Called, string? Airport, ImmutableList<Outline> Outlines, ImmutableList<Outline> Near)
{
    /// <summary>With neither outlines nor areas near: those whose names begin like its own. A hint and no more: it may be anywhere.</summary>
    public ImmutableList<Outline> Alike { get; init; } = [];
}

/// <summary>Who an ATIS is for.</summary>
public enum AtisFor { Both, Departure, Arrival }

/// <param name="Station">Its name.</param>
/// <param name="Airport">The airport's code.</param>
public sealed record NetworkAtis(string Station, string Airport, AtisFor For, string? Letter, string Text);

/// <summary>One of the pilot's past connections. What could not be read is null.</summary>
/// <param name="Id">The network's own name for it.</param>
/// <param name="Controlled">It was a controller's, not a flight.</param>
public sealed record NetworkFlight(string? Id, string? Callsign, DateTimeOffset? StartedAt, DateTimeOffset? EndedAt, bool Controlled = false);

/// <param name="Rows">Flights as received, also those that can't be read: the next page begins after them.</param>
/// <param name="Total">All there are, by the network; null when it does not say.</param>
/// <param name="Size">Characters of the answer.</param>
public sealed record NetworkFlights(ImmutableList<NetworkFlight> Flights, int Rows, int? Total, int Size);

/// <param name="FlightId">The connection it was flown on; null when the network does not tell.</param>
public sealed record PastFiling(string? FlightId, string? Callsign, string? From, string? To, DateTimeOffset? FiledAt);

/// <param name="Size">Characters of the answer.</param>
public sealed record PastFilings(ImmutableList<PastFiling> Filings, int Size);

/// <param name="Hours">Flown there in all; null when it can't be told.</param>
/// <param name="Size">Characters of the answer.</param>
public sealed record PilotTime(double? Hours, int Size);

/// <summary>
/// The network a flight is flown on. Every part but <see cref="Facts"/> is optional. How often its feed may be read is
/// declared with its site; the pilot's id there is one of its settings. The core gives that id to no other plugin.
/// </summary>
public interface IFlyingNetwork : IRole
{
    /// <summary>The answers from outside one call waits for at the most, one after another.</summary>
    const int MostCalls = 2;

    FlyingNetworkFacts Facts { get; }

    /// <summary>Asked again before the feed is made anew, it answers from the one it read, and says from when it is.</summary>
    /// <param name="memberId">The flight's network id; null asks who is online and nothing of the pilot.</param>
    Task<Answer<NetworkLook>> LookAsync(string? memberId, DateTimeOffset now, CancellationToken ct) => Answer.NoneAsync<NetworkLook>();

    /// <summary>The pilot's own filed plans; empty when there are none.</summary>
    Task<Answer<ImmutableList<FiledPlan>>> FiledAsync(string memberId, CancellationToken ct) => Answer.NoneAsync<ImmutableList<FiledPlan>>();

    /// <summary>The kind of a station by its name alone, as a message's sender. One it can't place is <see cref="NetworkStationKind.Other"/>.</summary>
    Answer<NetworkStationKind> KindOf(string station) => Answer.NotGiven<NetworkStationKind>();

    /// <summary>Where these stations are. Nothing is asked outside for it. One it says nothing of has no place that is known.</summary>
    Task<Answer<ImmutableList<StationPlace>>> PlacesAsync(ImmutableList<NetworkStation> stations, CancellationToken ct) =>
        Answer.NoneAsync<ImmutableList<StationPlace>>();

    /// <summary>
    /// The areas of all its centres, online or not. Nothing is asked outside for it. Only in one of them can it be told that nobody
    /// is online; without them that is never said.
    /// </summary>
    Task<Answer<ImmutableList<Outline>>> AreasAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<Outline>>();

    /// <summary>Every ATIS that is on.</summary>
    Task<Answer<ImmutableList<NetworkAtis>>> AtisAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<NetworkAtis>>();

    /// <summary>The pilot's past connections, newest first.</summary>
    Task<Answer<NetworkFlights>> HistoryAsync(string memberId, int offset, int count, CancellationToken ct) => Answer.NoneAsync<NetworkFlights>();

    Task<Answer<PastFilings>> PastFilingsAsync(string memberId, CancellationToken ct) => Answer.NoneAsync<PastFilings>();

    Task<Answer<PilotTime>> HoursAsync(string memberId, CancellationToken ct) => Answer.NoneAsync<PilotTime>();

    Task<Answer<ImmutableList<ServiceEvent>>> EventsAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<ServiceEvent>>();
}

/// <summary><c>action.file</c>, by a flying network whose <see cref="FlyingNetworkFacts.Filing"/> is <see cref="DoneBy.Page"/>.</summary>
public interface IFilesPlans : IAct
{
    /// <summary>Presses the button that files, on a form that holds the plan. The core allowed this one press and calls it once.</summary>
    /// <returns>Done when the page said that it was pressed. Whether it was filed, only the network's feed tells.</returns>
    Task<Answer<ActState>> FileAsync(FilingHandOver plan, IOpenForm form, CancellationToken ct);
}
