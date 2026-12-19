using WayPoint.Core.Events;
using WayPoint.Core.Network;

namespace WayPoint.App;

/// <summary>
/// Events for Fly: VATSIM's public events feed (at most once an hour, with a stored copy), ATC from VATSIM's data
/// feed (at most every 2 minutes), and the airline's own events, read by the worker after the airline's flights. Read only.
/// </summary>
/// <param name="now">The flight's own time, which a replay has apart from the PC's clock.</param>
public sealed class EventsService(NetworkEventsCache network, IVatsimSource? feed, AirportPlaces places, SessionWorker worker,
    Func<DateTimeOffset> now, TimeProvider system, Action<string> log)
{
    public static readonly TimeSpan AtcEvery = TimeSpan.FromMinutes(2);

    private readonly SemaphoreSlim _one = new(1, 1);
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? _atc;
    private DateTimeOffset? _atcTried, _atcRead;

    public async Task<EventsView> ViewAsync(CancellationToken ct)
    {
        var (at, read) = await network.GetAsync(ct);
        var atc = await Atc(ct);
        var airline = worker.EventsView ?? new AirlineEventsView(EventsAt.None, null, []);
        return EventsView.Make(now(), airline, at, read, atc, places);
    }

    private async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?> Atc(CancellationToken ct)
    {
        if (feed is null) return null;
        await _one.WaitAsync(ct);
        try
        {
            var time = system.GetUtcNow();
            if (_atcTried is { } tried && time - tried < AtcEvery) return Fresh(time);
            _atcTried = time;
            if (await feed.ReadFeedAsync(ct) is VatsimRead<NetworkFeed>.Got got)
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
