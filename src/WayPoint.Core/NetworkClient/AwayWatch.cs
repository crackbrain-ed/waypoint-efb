using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;

namespace WayPoint.Core.NetworkClient;

/// <summary>Calls the pilot back while they are away. In memory only; loud, because nobody is flying.</summary>
/// <param name="network">What sentences call the network the pilot left.</param>
/// <param name="restarted">Taken up from the file: what is true already was told before.</param>
public sealed class AwayWatch(FlightAlerts alerts, DateTimeOffset leftAt, bool restarted, string network)
{
    private string Off => $"You are away and off {network}.";
    private readonly HashSet<string> _told = [];
    private readonly HashSet<string> _stations = [];
    private bool _looked, _atcLooked, _todLooked, _placed;
    private DateTimeOffset? _upSince;
    /// <summary>An aircraft that sways about the limit is not called for each time.</summary>
    private static readonly TimeSpan LevelAgain = TimeSpan.FromMinutes(2);

    /// <param name="placed">The aircraft's position is known.</param>
    public void Look(bool placed, double? topOfDescentMinutes, AtcAheadView? atc, FlightStage? stage, DateTimeOffset now)
    {
        if (topOfDescentMinutes is { } tod)
        {
            if (tod <= AtcWatch.AheadMinutes)
                Tell("tod", $"Top of descent in about {Minutes(tod)} min", $"{Off} Press I'm back in wayPoint when you return.", restarted && !_todLooked);
            _todLooked = true;
        }
        if (atc is { HereKnown: true })
        {
            foreach (var next in atc.Next.Where(n => n.Minutes <= AtcWatch.AheadMinutes))
                Tell(Station("ahead", next), $"ATC ahead in about {Minutes(next.Minutes!.Value)} min", Where(next), restarted && !_atcLooked);
            // Who was there at the press is known: the bar asked about them.
            foreach (var here in atc.Here)
                Tell(Station("here", here), "ATC is online where you are", Where(here), !_looked || restarted && !_atcLooked);
            // Gone, or the aircraft is past it.
            foreach (var what in _stations.Except([.. atc.Next.Select(n => Station("ahead", n)), .. atc.Here.Select(h => Station("here", h))]).ToList())
            {
                _stations.Remove(what);
                alerts.Drop(Id(what));
            }
            _atcLooked = true;
        }
        if (placed && stage is FlightStage.Descent or FlightStage.Approach)
        {
            _upSince = null;
            alerts.Drop(Id("tod"));
            Tell("down", "Your aircraft has started down", Off, restarted && !_placed);
        }
        // It was a change of level: the real descent calls again.
        else if (placed && stage is FlightStage.Cruise or FlightStage.Climb && _told.Contains("down") && now - (_upSince ??= now) >= LevelAgain)
        {
            _upSince = null;
            _told.Remove("down");
            alerts.Drop(Id("down"));
        }
        _placed |= placed;
        _looked = true;

        static string Station(string where, AtcRow row) => $"{where}:{row.Callsign}";
        static string Minutes(double minutes) => $"{Math.Max(1, Math.Round(minutes)):0}";

        void Tell(string what, string title, string body, bool known)
        {
            if (!_told.Add(what) || known) return;
            alerts.Raise(new(Id(what), ToastKind.Away, title, body, now, Loud: true));
            if (what.Contains(':')) _stations.Add(what);
        }
    }

    /// <summary>A second time away tells its own.</summary>
    private string Id(string what) => $"away:{leftAt.ToUnixTimeSeconds()}:{what}";

    private string Where(AtcRow row) => $"{row.Callsign} · {row.Frequency}. {Off}";
}
