namespace WayPoint.Core.NetworkClient;

/// <summary>
/// The logon of the connection the pilot has now, as the network's data shows it. The entry of the connection before is still
/// listed for a while: its logon is not taken for this one's.
/// </summary>
public sealed class OwnLogon
{
    private bool _ours;
    private DateTimeOffset? _before, _began, _ended;

    /// <summary>Null until it is certain. Kept after the connection ended, until the next one begins.</summary>
    public DateTimeOffset? Now { get; private set; }

    /// <param name="ours">The client says that it is connected as this flight.</param>
    public void Look(bool ours, DateTimeOffset now)
    {
        if (ours && !_ours) (_before, _began, Now) = (Now ?? _before, now, null);
        if (!ours && _ours) (_before, _ended) = (Now ?? _before, now);
        _ours = ours;
    }

    /// <summary>The flight's own entry, in a feed read at that time.</summary>
    public void Read(DateTimeOffset? logon, DateTimeOffset readAt)
    {
        if (readAt - _began < AwayRule.FeedLag && !AwayRule.IsNewer(logon, _before)) return;
        if (!(logon <= Now)) Now = logon;
    }

    /// <summary>The entry is the connection's before the client's present word: its logon is no later, and the time it may still be listed is not over.</summary>
    public bool IsOfBefore(DateTimeOffset? logon, DateTimeOffset? readAt) =>
        logon <= _before && (_ours ? Now is null : readAt - _ended < AwayRule.FeedLag);
}
