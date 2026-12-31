using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.NetworkClient;

/// <summary>
/// Whether one flight's connection to the network ended, as the plugin says or, without one, as two feeds in a row show it.
/// An end that may not be told (parked after landing, wayPoint's own disconnect) is passed over for good.
/// </summary>
public sealed class OffNetwork
{
    /// <summary>The network's data still shows a pilot for a while after the connection ended.</summary>
    private static readonly TimeSpan FeedLag = TimeSpan.FromSeconds(60);

    private bool _connected, _shown, _absentMay;
    private DateTimeOffset? _feed, _absent;
    /// <summary>The last end, told or passed over.</summary>
    private DateTimeOffset? _ended;

    /// <summary>Null while connected, and while nothing is known of an end.</summary>
    public DateTimeOffset? Since { get; private set; }

    /// <summary>The connection is known from the file only: when it ended can't be told.</summary>
    public bool Assumed { get; private set; }

    /// <summary>After a restart or an interruption: the file says the flight was connected.</summary>
    public void Assume() => (_connected, Assumed) = (true, true);

    /// <summary>A plugin is attached: its word counts, not the feed's.</summary>
    public static bool Knows(ClientState link) => link is ClientState.Connected or ClientState.Disconnected;

    /// <param name="may">An end now is the pilot's to be told.</param>
    public void Look(ClientState link, string? callsign, bool may, DateTimeOffset now)
    {
        if (Knows(link)) _absent = null;
        switch (link)
        {
            // An observer connection flies nothing.
            case ClientState.Connected { Type: not null }:
                (Since, _ended, Assumed) = (null, null, false);
                _connected = ClientHandling.Ours(link, callsign);
                break;
            case ClientState.Disconnected when _connected:
                _connected = false;
                End(now, may);
                break;
        }
    }

    /// <summary>A fresh feed, without a plugin.</summary>
    /// <param name="readAt">When it was read: the same one twice is one.</param>
    /// <param name="newer">The entry's logon is later than that of the connection before.</param>
    public void Feed(bool online, DateTimeOffset readAt, bool may, bool newer)
    {
        if (readAt == _feed) return;
        _feed = readAt;
        if (online)
        {
            _absent = null;
            if (!newer && _ended is { } ended && readAt - ended <= FeedLag) return;
            (Since, _ended, _connected, Assumed) = (null, null, true, false);
        }
        else if (_connected)
        {
            if (_absent is not { } first)
            {
                (_absent, _absentMay) = (readAt, may);
                return;
            }
            (_connected, _absent) = (false, null);
            // It ended at the first: what is allowed by the second does not count.
            End(first, may && _absentMay);
        }
    }

    private void End(DateTimeOffset at, bool may)
    {
        _ended = at;
        if (may) (Since, _shown) = (at, false);
    }

    /// <param name="quiet">A critical phase: only what was shown before it.</param>
    public DateTimeOffset? View(bool quiet)
    {
        if (!quiet && Since is not null) _shown = true;
        return _shown ? Since : null;
    }
}
