using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Lock;

/// <summary>How many questions wait for the pilot. What wayPoint is at itself, or waits for, is none.</summary>
public static class OpenAsks
{
    /// <summary>How many ATC messages are on the flight page. All a locked screen is told of them.</summary>
    public static int Messages(Snapshot s) => s.Flight?.Alerts?.Count(a => a.Kind == Notifications.ToastKind.AtcMessage) ?? 0;

    public static string MessagesWaiting(int count) => count == 1 ? "1 message is waiting" : $"{count} messages are waiting";

    // By the words the asks have for what they are at: these are wayPoint's own work, or a wait nobody can shorten.
    private static readonly HashSet<string> AtWork =
    [
        .. Words(BookingAt.Opening, BookingAt.Finding, BookingAt.FormOpening, BookingAt.Aircraft, BookingAt.Setting, BookingAt.Checking, BookingAt.Pressed, BookingAt.Booked, BookingAt.Limited),
        .. Words(MakingAt.Working, MakingAt.Pressed, MakingAt.Reading, MakingAt.Limited),
        .. Words(FilingAt.Checking, FilingAt.Working, FilingAt.Pressed, FilingAt.StillConnected, FilingAt.Limited),
        .. Words(ClientAt.Counting, ClientAt.Sent, ClientAt.Connected, ClientAt.Disconnected, ClientAt.SimNotReady),
        .. Words(TrackerHandling.State.Waiting, TrackerHandling.State.Counting, TrackerHandling.State.Pressed),
    ];

    /// <summary>The steps of a time away from the network that end with the pilot's answer.</summary>
    private static readonly HashSet<string> AwayAsks = new(StringComparer.OrdinalIgnoreCase)
    {
        "askLeave", "leaveByHand", "taken", "connectedAs", "coordinate", "observer", "cantTellAtc", "connectByHand",
        "planUnread", "planWaits", "planChanged", "planGone", "planByHand", "filingUnknown",
    };

    private static IEnumerable<string> Words<T>(params T[] states) where T : struct, Enum => states.Select(s => AskActivity.Of(s, null).At);

    public static int Count(Snapshot s)
    {
        if (s.Flight is not { } f) return 0;
        var jumpseat = s.Jumpseat?.At is JumpseatAt.SignedOut or JumpseatAt.ChooseAirline or JumpseatAt.RobotCheck ? 1 : 0;
        var away = AwayAsks.Contains(f.Away?.Step ?? "") ? 1 : 0;
        var asks = f.Asks.Where(a => a.State is "current" or "waiting" && !a.InRest && NeedsPilot(a));
        return jumpseat + away + f.Status switch
        {
            FlightStatus.Open => asks.Count() + (f.Start is not null && !f.Active && s.Sim.State == SimState.Off && f.Starting?.CoversSim != true ? 1 : 0),
            FlightStatus.Interrupted => f.Interruption is { ResumeWaiting: true } ? 0 : 1,
            FlightStatus.Completed when !f.Closed => asks.Count(a => AskIds.OnStand(a.Id)),
            _ => 0,
        };
    }

    private static bool NeedsPilot(AskView ask)
    {
        if (ask.Countdown is not null || ask is { Id: "connect", Anyway: false }) return false;
        if (ask.Activity?.At is not { } at) return ask.Window is null or "stopped";
        return !AtWork.Contains(at) || ask.Line.StartsWith(TrackerHandling.Needs, StringComparison.Ordinal);
    }
}
