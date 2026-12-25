using WayPoint.Core.Events;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Outside;

namespace WayPoint.App;

/// <summary>
/// Events for Fly: the network's public events (at most once an hour, with a stored copy), ATC from the network's data
/// feed (at most every 2 minutes), and the airline's own events, which the worker reads. Read only. A page that asks for the
/// view starts no reading of its own: what is due is decided here, however often it asks, and a page that goes away ends none.
/// </summary>
/// <param name="name">The network's.</param>
/// <param name="site">Where its events are counted; null when it says no place of its own.</param>
/// <param name="now">The flight's own time, which a replay has apart from the PC's clock.</param>
public sealed class EventsService(NetworkEventsCache network, INetworkSource? feed, AirportPlaces places, SessionWorker worker,
    Func<DateTimeOffset> now, TimeProvider system, Action<string> log, OutsideCalls? outside = null, string name = "The network", string? site = null)
{
    internal string NotRead => $"{ClientNames.First(name)}'s events could not be read.";

    public static readonly TimeSpan AtcEvery = TimeSpan.FromMinutes(2);

    private readonly SemaphoreSlim _one = new(1, 1);
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? _atc;
    private DateTimeOffset? _atcTried, _atcRead;

    public async Task<EventsView> ViewAsync()
    {
        // Switched off, none of the network is asked for, and none of what was read before is shown.
        if (worker.NetworkOff) return EventsView.Make(now(), worker.EventsView ?? new AirlineEventsView(EventsAt.None, null, []), EventsAt.NotInUse, null, null, places);
        var (at, read) = await network.GetAsync(CancellationToken.None);
        var atc = await Atc();
        var airline = worker.EventsView ?? new AirlineEventsView(EventsAt.None, null, []);
        return EventsView.Make(now(), airline, at, read, atc, places);
    }

    /// <summary>The pilot's press: the network's events now, as far as wayPoint's own limit lets it.</summary>
    /// <returns>Whether they were read, and why they can't be read before a time.</returns>
    public async Task<(bool Read, OutsideHold? Held)> ReadNetworkAsync()
    {
        if (worker.NetworkOff) return (false, OutsideHold.NotDeclared(system.GetUtcNow()));
        if (site is not null && outside?.Until(site, pressed: true) is { } held) return (false, held);
        return await network.ReadAsync(CancellationToken.None) ? (true, null) : (false, site is null ? null : outside?.Until(site));
    }

    private async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?> Atc()
    {
        if (feed is null) return null;
        await _one.WaitAsync();
        try
        {
            var time = system.GetUtcNow();
            if (_atcTried is { } tried && time - tried < AtcEvery) return Fresh(time);
            _atcTried = time;
            if (await feed.ReadFeedAsync(null, CancellationToken.None) is NetworkRead<NetworkFeed>.Got got)
                (_atc, _atcRead) = (EventRules.AtcOnline(got.Value.Controllers), time);
            else log($"{name} data: no answer for ATC");
            return Fresh(time);
        }
        finally { _one.Release(); }
    }

    /// <summary>ATC read more than 10 minutes ago says nothing of now.</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? Fresh(DateTimeOffset time) =>
        _atcRead is { } read && time - read < TimeSpan.FromMinutes(10) ? _atc : null;
}
