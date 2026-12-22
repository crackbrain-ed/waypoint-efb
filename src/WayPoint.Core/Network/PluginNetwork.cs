using System.Collections.Immutable;
using WayPoint.Core.Events;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>
/// A flying network's public data, asked of its plugin and held to <see cref="NetworkLimits"/>. Whatever the plugin does,
/// there is an answer or a reason. The pilot's id goes to this plugin and nowhere else.
/// </summary>
public sealed class PluginNetwork(Filled<IFlyingNetwork> network, TimeProvider clock) : INetworkSource, INetworkHistorySource, INetworkEventsSource
{
    public TimeSpan ReadEvery { get; } = NetworkPace.Of(network.Plugin.Manifest);

    /// <summary>The flying networks in use.</summary>
    /// <returns>The one with this id; null when there is none.</returns>
    public static Func<string, PluginNetwork?> Of(PluginRegistry plugins, TimeProvider clock)
    {
        var all = plugins.Filling<IFlyingNetwork>().ToDictionary(n => n.Plugin.Id, n => new PluginNetwork(n, clock), StringComparer.Ordinal);
        return id => all.GetValueOrDefault(id);
    }

    public async Task<NetworkRead<NetworkFeed>> ReadFeedAsync(MemberId? id, CancellationToken ct)
    {
        var read = await Ask((n, stop) => n.LookAsync(id?.Value, clock.GetUtcNow(), stop), look => look is { Others: { Count: <= NetworkLimits.MostOnline } others, Stations: { Count: <= NetworkLimits.MostStations } stations }
            ? new NetworkFeed(look.MadeAt,
                [.. Own(id, look.Mine), .. others.Where(IsName).Select(c => new NetworkPilot("", c, null, null, null))],
                [.. stations.Where(IsStation)],
                id is not null && look.Prefiled is { } prefiled ? [new(id.Value, FilingOf(prefiled))] : [])
            : null, ct, IFlyingNetwork.MostCalls);
        return id is not null && read is NetworkRead<NetworkFeed>.Got { Value: var feed } got ? got with { Value = await PlacedAsync(feed, ct) } : read;
    }

    private static IEnumerable<NetworkPilot> Own(MemberId? id, OwnConnection? mine) => id is not null && mine is not null && IsName(mine.Callsign)
        ? [new(id.Value, mine.Callsign, Text(mine.Squawk, NetworkLimits.LongestCode), Text(mine.AssignedSquawk, NetworkLimits.LongestCode), mine.Plan is { } plan ? FilingOf(plan) : null)] : [];

    /// <summary>Off the session's thread: the outlines take a moment the first time.</summary>
    private async Task<NetworkFeed> PlacedAsync(NetworkFeed feed, CancellationToken ct)
    {
        ImmutableList<NetworkStation> asked = [.. feed.Controllers];
        var answer = await network.AskAsync((n, stop) => n.PlacesAsync(asked, stop), ct);
        var told = answer.Is(out var places) && places.Count <= NetworkLimits.MostStations ? PlacesTold.Known : answer.Given ? PlacesTold.CantTell : PlacesTold.NotGiven;
        var by = (told == PlacesTold.Known ? places! : []).Where(IsPlace).DistinctBy(p => p.Station).ToDictionary(p => p.Station);
        return feed with { Places = told, Atc = [.. asked.Select(s => Station.Of(s, by.GetValueOrDefault(s.Name), told != PlacesTold.NotGiven)).OfType<Station>()] };
    }

    public Task<NetworkRead<AtisList>> ReadAtisAsync(CancellationToken ct) => Ask((n, stop) => n.AtisAsync(stop), all => all.Count > NetworkLimits.MostAtis ? null
        : new AtisList([.. all.Where(a => a is { Text.Length: <= NetworkLimits.LongestAtis } && IsName(a.Station) && IsName(a.Airport) && Enum.IsDefined(a.For))]), ct);

    public Task<NetworkRead<FilingList>> ReadFilingsAsync(MemberId id, CancellationToken ct) => Ask((n, stop) => n.FiledAsync(id.Value, stop),
        all => all.Count > NetworkLimits.MostFilings ? null : new FilingList([.. all.OfType<FiledPlan>().Select(FilingOf)]), ct);

    public Task<NetworkRead<HistoryPage>> ReadHistoryAsync(MemberId id, int offset, int limit, CancellationToken ct) => Ask(
        (n, stop) => n.HistoryAsync(id.Value, offset, limit, stop),
        page => page is { Flights: { Count: <= NetworkLimits.MostFlights } flights, Size: >= 0 } && page.Rows >= flights.Count && !(page.Total < 0)
            ? new HistoryPage([.. flights.OfType<NetworkFlight>().Select(f =>
                new HistoryEntry(Text(f.Id, NetworkLimits.LongestName), Text(f.Callsign, NetworkLimits.LongestName), f.StartedAt, f.EndedAt, f.Controlled))], page.Rows, page.Total, page.Size)
            : null, ct);

    public Task<NetworkRead<HistoryFilings>> ReadHistoryFilingsAsync(MemberId id, CancellationToken ct) => Ask((n, stop) => n.PastFilingsAsync(id.Value, stop),
        past => past is { Filings: { Count: <= NetworkLimits.MostFilings } filings, Size: >= 0 }
            ? new HistoryFilings([.. filings.OfType<PastFiling>().Select(f => new HistoryFiling(Text(f.FlightId, NetworkLimits.LongestName), Text(f.Callsign, NetworkLimits.LongestName),
                Text(f.From, NetworkLimits.LongestCode), Text(f.To, NetworkLimits.LongestCode), f.FiledAt))], past.Size)
            : null, ct);

    public Task<NetworkRead<MemberStats>> ReadStatsAsync(MemberId id, CancellationToken ct) => Ask((n, stop) => n.HoursAsync(id.Value, stop),
        time => time.Size < 0 ? null : new MemberStats(time.Hours is { } hours && NetworkLimits.In(hours, 0, NetworkLimits.MostHours) ? hours : null, time.Size), ct);

    public Task<NetworkRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct) => Ask((n, stop) => n.EventsAsync(stop),
        events => new NetworkEventsRead([.. events.Take(NetworkLimits.MostEvents).Select(EventOf).OfType<NetworkEvent>()], clock.GetUtcNow()), ct);

    /// <param name="hold">Holds the answer to its limits; null for one that is none.</param>
    private async Task<NetworkRead<TRead>> Ask<TValue, TRead>(Func<IFlyingNetwork, CancellationToken, Task<Answer<TValue>>> call, Func<TValue, TRead?> hold,
        CancellationToken ct, int calls = 1) where TValue : notnull where TRead : class
    {
        var answer = await network.AskAsync(call, ct, outsideCalls: calls);
        if (answer.Is(out var value))
            return hold(value) is { } held ? new NetworkRead<TRead>.Got(held, clock.GetUtcNow()) : new NetworkRead<TRead>.NoAnswer(NoAnswerReason.BadAnswer);
        return new NetworkRead<TRead>.NoAnswer(answer.Miss?.Why ?? (answer.Given ? NoAnswerReason.Failed : NoAnswerReason.NotGiven), answer.Miss?.Held);
    }

    private static bool IsName(string? text) => text is { Length: > 0 and <= NetworkLimits.LongestName };

    private static bool IsStation(NetworkStation? s) => s is { Frequency.Length: > 0 and <= NetworkLimits.LongestCode } && IsName(s.Name) && Enum.IsDefined(s.Kind)
        && s.Airport is null or { Length: <= NetworkLimits.LongestName };

    private static bool IsPlace(StationPlace? p) => p is { Outlines.Count: <= NetworkLimits.MostOutlines, Near.Count: <= NetworkLimits.MostOutlines, Called: null or { Length: <= NetworkLimits.LongestEventName } }
        && IsName(p.Station) && p.Airport is null or { Length: <= NetworkLimits.LongestName };

    /// <summary>A longer one is no value: cut, it would say something else.</summary>
    private static string? Text(string? text, int longest) => text?.Length <= longest ? text : null;

    private static Filing FilingOf(FiledPlan p) => new(Text(p.Callsign, NetworkLimits.LongestName), Text(p.From, NetworkLimits.LongestCode), Text(p.To, NetworkLimits.LongestCode),
        Text(p.Alternate, NetworkLimits.LongestCode), Text(p.Level, NetworkLimits.LongestCode), Text(p.AircraftType, NetworkLimits.LongestName), Text(p.Route, NetworkLimits.LongestRoute), p.FiledAt);

    /// <summary>An event counts by its times and its airports, so one without a time is left out.</summary>
    private static NetworkEvent? EventOf(ServiceEvent? e)
    {
        if (e is not { Id: { } id, Name.Length: > 0, StartsAt: { } start, EndsAt: { } end, Airports: { } airports, Routes: { } routes }) return null;
        var link = e.Link is { Length: <= NetworkLimits.LongestLink } l && Uri.TryCreate(l, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.UserInfo == "" ? l : null;
        return new(id, Text(e.Type, NetworkLimits.LongestName), Cut(e.Name, NetworkLimits.LongestEventName), link,
            [.. airports.Where(EventsDocument.IsIcao).Take(NetworkLimits.MostPlacesOfAnEvent)],
            [.. routes.Where(r => r is not null && EventsDocument.IsIcao(r.From) && EventsDocument.IsIcao(r.To)).Take(NetworkLimits.MostPlacesOfAnEvent).Select(r => new EventRoute(r.From, r.To))],
            start, end, e.Description is { Length: > 0 } text ? Cut(text, NetworkLimits.LongestEventText) : null);
    }

    private static string Cut(string text, int most) => text.Length <= most ? text : text[..most];
}
