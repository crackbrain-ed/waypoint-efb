namespace WayPoint.Core.NetworkClient;

/// <summary>
/// The logon of the connection the pilot has now, as the network's data shows it. The entry of the connection before is still
/// listed for a while: its logon is not taken for this one's.
/// </summary>
public sealed class OwnLogon
{
    private bool _ours;
    private DateTimeOffset? _before, _began;

    /// <summary>Null until it is certain. Kept after the connection ended, until the next one begins.</summary>
    public DateTimeOffset? Now { get; private set; }

    /// <param name="ours">The client says that it is connected as this flight.</param>
    public void Look(bool ours, DateTimeOffset now)
    {
        if (ours && !_ours) (_before, _began, Now) = (Now, now, null);
        _ours = ours;
    }

    /// <summary>The flight's own entry, in a feed read at that time.</summary>
    public void Read(DateTimeOffset? logon, DateTimeOffset readAt)
    {
        if (readAt - _began < AwayRule.FeedLag && !AwayRule.IsNewer(logon, _before)) return;
        if (!(logon <= Now)) Now = logon;
    }
}
