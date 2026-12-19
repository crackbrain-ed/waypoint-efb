using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Core.Lock;

/// <summary>
/// How many asks wait for the pilot: the core's version of the page's queue, so the lock card and the queue agree.
/// It can be 1 too high when "Not this time" was pressed on the sim ask, as only the page knows that.
/// </summary>
public static class OpenAsks
{
    /// <summary>How many ATC messages are on the flight page. All a locked screen is told of them.</summary>
    public static int Messages(Snapshot s) => s.Flight?.Alerts?.Count(a => a.Kind == Notifications.ToastKind.AtcMessage) ?? 0;

    public static string MessagesWaiting(int count) => count == 1 ? "1 message is waiting" : $"{count} messages are waiting";

    public static int Count(Snapshot s)
    {
        if (s.Flight is not { } f) return 0;
        var open = f.Asks.Where(a => a.State is "current" or "waiting" && !a.InRest);
        if (f.Status == FlightStatus.Open)
            return open.Count(a => !AskIds.OnStand(a.Id)) + (f.Start is not null && !f.Active && s.Sim.State == SimState.Off && f.Starting?.CoversSim != true ? 1 : 0);
        return f.Status == FlightStatus.Completed && !f.Closed ? open.Count(a => AskIds.OnStand(a.Id)) : 0;
    }
}
