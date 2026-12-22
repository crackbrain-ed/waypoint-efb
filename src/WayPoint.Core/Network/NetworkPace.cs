using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Network;

/// <summary>
/// How often one flying network is read. It is the program's, not a flight's: Done followed by Start
/// can't read sooner. Pure: the time is passed in.
/// </summary>
/// <param name="every">The network's own round, of <see cref="Of"/>.</param>
public sealed class NetworkPace(TimeSpan? every = null)
{
    /// <summary>The feed and the ATIS list go in one round. No network is read more often than this.</summary>
    public static readonly TimeSpan Round = TimeSpan.FromSeconds(15);

    /// <summary>The round of the network with this manifest: as long as the longest gap of what it reads again.</summary>
    public static TimeSpan Of(PluginManifest? network) => (network?.Sites ?? []).Where(s => s is { Use: SiteUse.Calls, ReadsAgain: true }).Select(s => s.Gap)
        .Append(Round).Max();

    private readonly TimeSpan _every = every is { } own && own > Round ? own : Round;
    public static readonly TimeSpan Filings = TimeSpan.FromSeconds(30);
    /// <summary>Between two reads of the history by press.</summary>
    public static readonly TimeSpan History = TimeSpan.FromSeconds(30);
    /// <summary>After a refusal; it doubles up to <see cref="LongestWait"/>. Placeholder values.</summary>
    public static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    private DateTimeOffset? _round, _filings, _history, _waitUntil;
    private bool _roundRunning, _filingsRunning, _historyRunning;
    private TimeSpan _wait;

    private static bool Due(DateTimeOffset? last, TimeSpan every, DateTimeOffset now) => last is not { } at || now - at >= every;

    private bool Blocked(DateTimeOffset now) => _waitUntil is { } until && now < until;

    /// <summary>True when a round may start now; it then counts as started.</summary>
    public bool StartRound(DateTimeOffset now)
    {
        if (_roundRunning || Blocked(now) || !Due(_round, _every, now)) return false;
        (_round, _roundRunning) = (now, true);
        return true;
    }

    public bool StartFilings(DateTimeOffset now)
    {
        if (_filingsRunning || Blocked(now) || !Due(_filings, Filings, now)) return false;
        (_filings, _filingsRunning) = (now, true);
        return true;
    }

    public bool StartHistory(DateTimeOffset now)
    {
        if (_historyRunning || Blocked(now) || !Due(_history, History, now)) return false;
        (_history, _historyRunning) = (now, true);
        return true;
    }

    public void HistoryDone(DateTimeOffset now, bool refused)
    {
        _historyRunning = false;
        Heard(now, refused);
    }

    public void HistoryGivenUp() => _historyRunning = false;

    public void RoundDone(DateTimeOffset now, bool refused)
    {
        _roundRunning = false;
        Heard(now, refused);
    }

    public void FilingsDone(DateTimeOffset now, bool refused)
    {
        _filingsRunning = false;
        Heard(now, refused);
    }

    /// <summary>A round that was given up: it says nothing, so a wait after a refusal goes on as it was.</summary>
    public void RoundGivenUp() => _roundRunning = false;

    public void FilingsGivenUp() => _filingsRunning = false;

    private void Heard(DateTimeOffset now, bool refused)
    {
        if (!refused)
        {
            // An answer to another read doesn't end a wait that is still running.
            if (!Blocked(now)) _wait = TimeSpan.Zero;
            return;
        }
        _wait = _wait == TimeSpan.Zero ? FirstWait : _wait * 2 > LongestWait ? LongestWait : _wait * 2;
        _waitUntil = now + _wait;
    }
}
