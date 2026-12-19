namespace WayPoint.Core.VPilot;

/// <summary>
/// Whether one flight's connection to VATSIM ended, as the plugin says or, without one, as two feeds in a row show it.
/// An end that may not be told (before off blocks, wayPoint's own disconnect) is passed over for good.
/// </summary>
public sealed class OffVatsim
{
    /// <summary>VATSIM's data still shows a pilot for a while after the connection ended.</summary>
    private static readonly TimeSpan FeedLag = TimeSpan.FromSeconds(60);

    private bool _connected, _shown;
    private DateTimeOffset? _feed, _absent;

    /// <summary>Null while connected, and while nothing is known of an end.</summary>
    public DateTimeOffset? Since { get; private set; }

    /// <summary>A plugin is attached: its word counts, not the feed's.</summary>
    public static bool Knows(VPilotState link) => link is VPilotState.Connected or VPilotState.Disconnected;

    /// <param name="may">An end now is the pilot's to be told.</param>
    public void Look(VPilotState link, string? callsign, bool may, DateTimeOffset now)
    {
        if (Knows(link)) _absent = null;
        switch (link)
        {
            // An observer connection flies nothing.
            case VPilotState.Connected { Type: not null }:
                Since = null;
                _connected = VPilotHandling.Ours(link, callsign);
                break;
            case VPilotState.Disconnected when _connected:
                _connected = false;
                if (may) End(now);
                break;
        }
    }

    /// <summary>A fresh feed, without a plugin.</summary>
    /// <param name="readAt">When it was read: the same one twice is one.</param>
    public void Feed(bool online, DateTimeOffset readAt, bool may)
    {
        if (readAt == _feed) return;
        _feed = readAt;
        if (online)
        {
            _absent = null;
            if (Since is { } since && readAt - since <= FeedLag) return;
            (Since, _connected) = (null, true);
        }
        else if (_connected)
        {
            if (_absent is not { } first)
            {
                _absent = readAt;
                return;
            }
            (_connected, _absent) = (false, null);
            if (may) End(first);
        }
    }

    private void End(DateTimeOffset at) => (Since, _shown) = (at, false);

    /// <param name="quiet">A critical phase: only what was shown before it.</param>
    public DateTimeOffset? View(bool quiet)
    {
        if (!quiet && Since is not null) _shown = true;
        return _shown ? Since : null;
    }
}
