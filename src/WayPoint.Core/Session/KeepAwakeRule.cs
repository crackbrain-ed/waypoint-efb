using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>When the PC may not fall asleep by itself: from Dispatch until shortly after the aircraft is parked, and while the time to the disconnect runs.</summary>
public static class KeepAwakeRule
{
    /// <summary>How long a dispatched flight that never moves holds. A placeholder.</summary>
    public static readonly TimeSpan NeverMoved = TimeSpan.FromHours(2);
    /// <summary>How long it holds after on blocks. A placeholder.</summary>
    public static readonly TimeSpan AfterBlocks = TimeSpan.FromMinutes(30);

    public static bool Wanted(Snapshot s, bool on, DateTimeOffset now) => on && (s.DisconnectComes || s.Flight is { Closed: false } f && f.Status switch
    {
        FlightStatus.Open when f.StaysOpen is null => f.Active || (f.Start is { } start && now - start.At < NeverMoved),
        FlightStatus.Open or FlightStatus.Completed => (f.Figures.OnBlocksAt ?? f.EndedAt) is { } parked && now - parked < AfterBlocks,
        _ => false,
    });
}
