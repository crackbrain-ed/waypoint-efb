namespace WayPoint.Core.Events;

/// <summary>
/// What Fly is told about events: the airline's own first, then the network's that count now (on, or starting within 2 h),
/// ATC on at each airport, and where the airports lie. Which of them matter to the pilot's airline is decided on the
/// page, against the flights it holds.
/// </summary>
/// <param name="Atc">Null: the network's data could not be read, so ATC can't be told.</param>
/// <param name="Places">[lat, lon] of the airports named, where known; an airport without one gets no dot.</param>
public sealed record EventsView(
    DateTimeOffset Now, AirlineEventsView Airline, EventsAt NetworkAt, DateTimeOffset? NetworkReadAt, IReadOnlyList<NetworkEvent> Network,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Atc, IReadOnlyDictionary<string, double[]> Places)
{
    public static EventsView Make(DateTimeOffset now, AirlineEventsView airline, EventsAt networkAt, NetworkEventsRead? network,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? atc, AirportPlaces places)
    {
        var relevant = (network?.Events ?? []).Where(e => EventRules.Relevant(e, now)).OrderBy(e => e.Start).ToList();
        var named = airline.Events.SelectMany(e => e.Airports.Concat(e.Connected))
            .Concat(relevant.SelectMany(e => e.Airports.Concat(e.Routes.SelectMany(r => new[] { r.From, r.To })))).Distinct();
        var placed = new Dictionary<string, double[]>();
        foreach (var icao in named)
            if (places.Of(icao) is { } at) placed[icao] = [at.Lat, at.Lon];
        return new(now, airline, networkAt, network?.ReadAt, relevant, atc, placed);
    }
}
