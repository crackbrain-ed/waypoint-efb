using WayPoint.Core.Notifications;
using WayPoint.Core.Session;

namespace WayPoint.Core.Network;

/// <summary>Tells what changes between two looks at the ATC of one flight. In memory only: a restart tells nothing old.</summary>
public sealed class AtcWatch(FlightAlerts alerts)
{
    // Placeholder values, to be tuned after the first flights.
    public const double AheadMinutes = 10;
    public static readonly TimeSpan GoneAfter = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan NotAgainFor = TimeSpan.FromMinutes(10);

    private sealed class Known(Station station)
    {
        public Station Station = station;
        public DateTimeOffset? GoneAt, ToldAt;
        /// <summary>What the pilot was told last, or could have known from the start.</summary>
        public bool ToldOnline;
        /// <summary>The alert held for it.</summary>
        public string? Alert;
    }

    private readonly Dictionary<string, Known> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _aheadTold = [], _leftTold = [], _inside = [];
    private DateTimeOffset? _feedAt;

    /// <summary>With every fresh feed, and between feeds as the aircraft moves on.</summary>
    /// <param name="moves">In the air, or moved on this flight: an aircraft loaded elsewhere has left nothing.</param>
    /// <param name="freshFor">How long a feed of the network says something.</param>
    /// <param name="quiet">A critical phase: the ATC ahead waits, and then says the minutes that are left. An airspace left meanwhile is no news then.</param>
    public void Look(AtcAhead ahead, bool moves, DateTimeOffset feedAt, DateTimeOffset now, TimeSpan freshFor, bool quiet = false)
    {
        // The first feed, and the first after a gap, is what the next ones are compared with.
        var first = _feedAt is not { } before || feedAt - before > freshFor;
        if (first)
        {
            _known.Clear();
            _inside.Clear();
            foreach (var station in ahead.Stations) _known[station.Callsign] = new(station) { ToldOnline = true };
        }
        else if (feedAt != _feedAt) Compare(ahead, feedAt, now, quiet);
        _feedAt = feedAt;
        Near(ahead.View, ahead.Stations, first, moves, quiet, now);
    }

    /// <summary>The alerts of stations at neither the destination nor the alternate. A gap of the feed forgets the stations, and not these.</summary>
    private readonly HashSet<string> _onTheWay = [];
    private bool _landed;
    /// <summary>News of the way there and of the departure is over then: they go, and none is told any more.</summary>
    public bool Landed
    {
        set
        {
            if (_landed == value) return;
            _landed = value;
            if (!value) return;
            _inside.Clear();
            foreach (var ahead in _aheadTold) alerts.Drop(Id("ahead", ahead));
            foreach (var left in _leftTold) alerts.Drop(Id("left", left));
            foreach (var id in _onTheWay) alerts.Drop(id);
            _onTheWay.Clear();
        }
    }

    private static string Id(string what, string callsign) => $"atc:{what}:{callsign}";

    private void Near(AtcAheadView view, IReadOnlyList<Station> online, bool first, bool moves, bool quiet, DateTimeOffset now)
    {
        if (!view.HereKnown || _landed) return;
        if (!moves) _inside.Clear();
        foreach (var gone in _aheadTold.Where(c => view.Next.All(n => n.Callsign != c))) alerts.Drop(Id("ahead", gone));
        foreach (var next in view.Next)
            if (next.Minutes <= AheadMinutes && (first || (moves && !quiet)) && _aheadTold.Add(next.Callsign) && !first)
                alerts.Raise(new(Id("ahead", next.Callsign), ToastKind.AtcAhead, $"ATC ahead in about {Math.Max(1, Math.Round(next.Minutes.Value)):0} min",
                    AheadBody(next), now));
        foreach (var was in _inside.Where(c => view.Here.All(h => h.Callsign != c)).ToList())
        {
            _inside.Remove(was);
            if (!quiet && online.Any(s => s.Callsign == was) && _leftTold.Add(was))
                alerts.Raise(new(Id("left", was), ToastKind.AtcAhead, $"Leaving {was}", "You have likely left its airspace.", now));
        }
        foreach (var here in view.Here)
            if (_inside.Add(here.Callsign)) alerts.Drop(Id("left", here.Callsign));
    }

    /// <summary>Without the outline's name where it would push out that it is only likely.</summary>
    private static string AheadBody(AtcRow next)
    {
        string Body(string name) => $"{next.Callsign}{name} · {next.Frequency}. Likely: sector levels aren't known.";
        var full = Body($" · {next.Name}");
        return full.Length <= ToastRules.BodyLength ? full : Body("");
    }

    private void Compare(AtcAhead ahead, DateTimeOffset feedAt, DateTimeOffset now, bool quiet)
    {
        var online = ahead.Stations.DistinctBy(s => s.Callsign, StringComparer.OrdinalIgnoreCase).ToDictionary(s => s.Callsign, StringComparer.OrdinalIgnoreCase);
        foreach (var (callsign, station) in online)
        {
            if (!_known.TryGetValue(callsign, out var known)) _known[callsign] = known = new(station);
            (known.Station, known.GoneAt) = (station, null);
        }
        foreach (var (callsign, known) in _known.ToList())
        {
            if (!online.ContainsKey(callsign)) known.GoneAt ??= feedAt;
            // Gone for a moment is neither gone nor back.
            if (known.GoneAt is { } gone && feedAt - gone < GoneAfter) continue;
            var isOnline = known.GoneAt is null;
            if (isOnline == known.ToldOnline) continue;
            // What was told last is no longer true, also while the next word has to wait.
            if (known.Alert is { } was) alerts.Drop(was);
            if (ahead.Concerns(known.Station) is not { } concerns || (_landed && !concerns.There)) known.ToldOnline = isOnline;
            else if (known.ToldAt is not { } told || feedAt - told >= NotAgainFor)
            {
                (known.ToldOnline, known.ToldAt) = (isOnline, feedAt);
                // Told again later in the flight, it is another alert.
                known.Alert = Id(isOnline ? "on" : "off", $"{callsign}:{feedAt.ToUnixTimeSeconds()}");
                if (!concerns.There) _onTheWay.Add(known.Alert);
                alerts.Raise(isOnline
                    ? new(known.Alert, ToastKind.AtcOnline, $"{callsign} is online",
                        $"{known.Station.Frequency} · {concerns.Place}{(concerns.When is { } when && !quiet ? $", {when}" : "")}", now)
                    : new(known.Alert, ToastKind.AtcOnline, $"{callsign} went offline", $"It was {concerns.Place}.", now));
            }
        }
    }
}
