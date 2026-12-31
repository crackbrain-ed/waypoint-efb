namespace WayPoint.Core.Tracking;

/// <summary>The times of pressing in the tracker's window.</summary>
public static class TrackerRules
{
    public static readonly TimeSpan Countdown = TimeSpan.FromSeconds(10);

    /// <summary>The most one look adds to a countdown, so a sleeping PC or a stalled loop can't skip it.</summary>
    public static readonly TimeSpan MaxStep = TimeSpan.FromSeconds(2);

    /// <summary>For the tracker to run, also after the pilot's press that starts it.</summary>
    public static readonly TimeSpan RunWait = TimeSpan.FromSeconds(60);
    /// <summary>For the window to open once the tracker runs.</summary>
    public static readonly TimeSpan WindowWait = TimeSpan.FromSeconds(30);
    /// <summary>For a refresh to show the booking.</summary>
    public static readonly TimeSpan BookingWait = TimeSpan.FromSeconds(30);
    /// <summary>For the open flight to show after a refresh.</summary>
    public static readonly TimeSpan FlightViewWait = TimeSpan.FromSeconds(20);
    /// <summary>For a start to show in the log.</summary>
    public static readonly TimeSpan TrackingWait = TimeSpan.FromSeconds(60);
    /// <summary>For the brake, the log's "Completed" and the button after On stand.</summary>
    public static readonly TimeSpan StandWait = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan SummaryWait = TimeSpan.FromSeconds(10);
    /// <summary>For the log's line and then "No Flight"; 12 s was seen.</summary>
    public static readonly TimeSpan SendWait = TimeSpan.FromSeconds(30);

    /// <summary>A silence of the sim in the air this long, or longer, leaves the report to the pilot.</summary>
    public static readonly TimeSpan FreezeLimit = TimeSpan.FromMinutes(2);

    /// <summary>In flight, a look so long after the first that missed the tracker has to miss it too: an update or a restart of it is no loss.</summary>
    public static readonly TimeSpan GoneAfter = TimeSpan.FromSeconds(30);

    /// <summary>Looks from On stand, while counting down or waiting for a result.</summary>
    public static readonly TimeSpan LiveEvery = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan QuietEvery = TimeSpan.FromSeconds(5);
}
