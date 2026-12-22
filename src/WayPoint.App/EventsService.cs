using WayPoint.Core.Events;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;

namespace WayPoint.App;

/// <summary>
/// Events for Fly: VATSIM's public events feed (at most once an hour, with a stored copy), ATC from VATSIM's data
/// feed (at most every 2 minutes), and the airline's own events, which the worker reads. Read only. A page that asks for the
/// view starts no reading of its own: what is due is decided here, however often it asks, and a page that goes away ends none.
/// </summary>
/// <param name="now">The flight's own time, which a replay has apart from the PC's clock.</param>
public sealed class EventsService(NetworkEventsCache network, IVatsimSource? feed, AirportPlaces places, SessionWorker worker,
    Func<DateTimeOffset> now, TimeProvider system, Action<string> log, OutsideCalls? outside = null)
{
    internal const string NotRead = "VATSIM's events could not be read.";

    public static readonly TimeSpan AtcEvery = TimeSpan.FromMinutes(2);

    private readonly SemaphoreSlim _one = new(1, 1);
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? _atc;
    private DateTimeOffset? _atcTried, _atcRead;

    public async Task<EventsView> ViewAsync()
    {
        var (at, read) = await network.GetAsync(CancellationToken.None);
        var atc = await Atc();
        var airline = worker.EventsView ?? new AirlineEventsView(EventsAt.None, null, []);
        return EventsView.Make(now(), airline, at, read, atc, places);
    }

    /// <summary>The pilot's press: VATSIM's events now, as far as wayPoint's own limit lets it.</summary>
    /// <returns>Whether they were read, and why they can't be read before a time.</returns>
    public async Task<(bool Read, OutsideHold? Held)> ReadNetworkAsync()
    {
        if (outside?.Until(FilingAddress.EventsSite, pressed: true) is { } held) return (false, held);
        return await network.ReadAsync(CancellationToken.None) ? (true, null) : (false, outside?.Until(FilingAddress.EventsSite));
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
            if (await feed.ReadFeedAsync(CancellationToken.None) is VatsimRead<NetworkFeed>.Got got)
                (_atc, _atcRead) = (EventRules.AtcOnline(got.Value.Controllers), time);
            else log("VATSIM data: no answer for ATC");
            return Fresh(time);
        }
        finally { _one.Release(); }
    }

    /// <summary>ATC read more than 10 minutes ago says nothing of now.</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? Fresh(DateTimeOffset time) =>
        _atcRead is { } read && time - read < TimeSpan.FromMinutes(10) ? _atc : null;
}
