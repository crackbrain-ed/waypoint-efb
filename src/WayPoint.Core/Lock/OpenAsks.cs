using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Lock;

/// <summary>What waits for the pilot, and how much of it. What wayPoint is at itself, or waits for, is none.</summary>
public static class OpenAsks
{
    /// <summary>How many messages controllers sent, and pilots while locked. All a locked screen is told of them.</summary>
    public static int Messages(Snapshot s) => s.Flight?.Alerts?.Count(a => Notifications.ToastRules.Waits(a.Kind, a.Body)) ?? 0;

    public static string MessagesWaiting(int count) => count == 1 ? "1 message is waiting" : $"{count} messages are waiting";

    // By the words the asks have for what they are at: these are wayPoint's own work, or a wait nobody can shorten.
    private static readonly HashSet<string> AtWork =
    [
        .. Words(BookingAt.Opening, BookingAt.Finding, BookingAt.FormOpening, BookingAt.Aircraft, BookingAt.Setting, BookingAt.Checking, BookingAt.Pressed, BookingAt.Booked),
        .. Words(MakingAt.Working, MakingAt.Pressed, MakingAt.Reading),
        .. Words(FilingAt.Checking, FilingAt.Working, FilingAt.Pressed, FilingAt.Unread),
        .. Words(ClientAt.Counting, ClientAt.Sent, ClientAt.Connected, ClientAt.Disconnected, ClientAt.SimNotReady),
        .. Words(TrackerHandling.State.Waiting, TrackerHandling.State.Counting, TrackerHandling.State.Pressed),
    ];

    private static readonly HashSet<string> Limited = [.. Words(BookingAt.Limited), .. Words(MakingAt.Limited), .. Words(FilingAt.Limited)];

    /// <summary>The steps of a time away from the network that end with the pilot's answer.</summary>
    private static readonly HashSet<string> AwayAsks = new(new[]
    {
        AwayStep.AskLeave, AwayStep.LeaveByHand, AwayStep.Taken, AwayStep.ConnectedAs, AwayStep.Coordinate, AwayStep.Observer, AwayStep.CantTellAtc, AwayStep.PlanNotFiled, AwayStep.ConnectByHand,
        AwayStep.PlanUnread, AwayStep.PlanWaits, AwayStep.PlanChanged, AwayStep.PlanGone, AwayStep.PlanByHand, AwayStep.FilingUnknown,
    }.Select(step => step.ToString()), StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> Words<T>(params T[] states) where T : struct, Enum => states.Select(s => AskActivity.Of(s, null).At);

    public static int Count(Snapshot s) => Found(s) + OfFlight(s);

    /// <summary>What was found before a flight asks one question, or the look waits for the pilot at the airline. What the list shows without a press asks nothing.</summary>
    private static int Found(Snapshot s) => s.Found is { Places.Count: > 0 } found && (found.Rows.Count > 0 || found is { Since: not null, Until: null }) && !EndIsAsked(s, found) ? 1 : 0;

    /// <summary>The flight that is not over is one question with its own ask.</summary>
    private static bool EndIsAsked(Snapshot s, FoundView found) => found.Rows is [{ Case: FoundCase.EndNotOver }, ..] && s.Flight is { Closed: false } f
        && f.Asks.Any(a => a.Id == AskIds.Shown(AskId.TrackerComplete) && a is { State: "current" or "waiting", InRest: false });

    private static int OfFlight(Snapshot s)
    {
        if (s.Flight is not { } f) return 0;
        var jumpseat = s.Jumpseat?.At is JumpseatAt.SignedOut or JumpseatAt.ChooseAirline or JumpseatAt.RobotCheck or JumpseatAt.NoticesFirst ? 1 : 0;
        var away = AwayAsks.Contains(f.Away?.Step ?? "") ? 1 : 0;
        return jumpseat + away + f.Status switch
        {
            FlightStatus.Open => ForPilot(s).Count() + (f.Start is not null && !f.Active && s.Sim.State == SimState.Off && f.Starting?.CoversSim != true ? 1 : 0)
                // Parked elsewhere, it waits for "End this flight".
                + (f.StaysOpen is not null ? 1 : 0) + (f.HungAsk is not null ? 1 : 0) + (f.TrackerGone is not null ? 1 : 0),
            FlightStatus.Interrupted => f.Interruption is { ResumeWaiting: true } or { HeldUntil: not null } ? 0 : 1,
            _ when f.OnStand => ForPilot(s).Count(),
            _ => 0,
        };
    }

    /// <summary>The flight's asks that go on with a press of the pilot, and only so.</summary>
    public static IEnumerable<AskView> ForPilot(Snapshot s) => s.Flight is not { } f || !(f.Status == FlightStatus.Open || f.OnStand) ? []
        : f.Asks.Where(a => a.State is "current" or "waiting" && !a.InRest && (f.Status == FlightStatus.Open || AskIds.OnStand(a.Id)) && NeedsPilot(s, a));

    private static bool NeedsPilot(Snapshot s, AskView ask)
    {
        if (ask.Countdown is not null || ask is { Id: "connect", Anyway: false }) return false;
        if (ask.LeftTo == LeftTo.WayPoint) return false;
        var (step, pilots) = (StepOf(s, ask), ask.LeftTo == LeftTo.Pilot);
        if (ask.Activity?.At is not { } at) return (pilots || ask.Window is null or "stopped") && !Begins(s, ask, step);
        // The same word stands for a wait at one step and for the end of it at another.
        if (pilots || step?.State == StepAt.NeedsYou) return true;
        // With no end wayPoint does not go on by itself: the line asks for a press.
        if (Limited.Contains(at)) return !(ask.Until > s.Now);
        return !AtWork.Contains(at);
    }

    /// <summary>After a restart nothing is pressed for half a minute: so long a step may stand before wayPoint begins it.</summary>
    private static readonly TimeSpan BeginsWithin = TimeSpan.FromMinutes(1);

    private static bool Begins(Snapshot s, AskView ask, StepState? step) => step is { State: StepAt.NeedsYou, Why: StepWhy.NotBegun } && s.Now - step.Since < BeginsWithin
        && ask is { Window: null, Stalled: false, Anyway: null } && s.Flight?.PlanRead?.State != "failed" && step.Step switch
        {
            StepId.Book => s.Setup.BookForMe, StepId.Plan => s.Setup.MakePlan, StepId.File => s.Setup.FileForMe, StepId.Connect or StepId.Disconnect => s.Setup.ConnectForMe,
            StepId.TrackerRefresh or StepId.TrackerStart or StepId.TrackerComplete or StepId.Report => s.Setup.HandleTracker, _ => false,
        };

    private static readonly Dictionary<string, StepId[]> StepsOf = new()
    {
        [AskIds.Shown(AskId.MakePlan)] = [StepId.Book, StepId.Plan], [AskIds.Shown(AskId.SubmitFiling)] = [StepId.File], [AskIds.Shown(AskId.Connect)] = [StepId.Connect],
        [AskIds.Shown(AskId.TrackerRefresh)] = [StepId.TrackerRefresh], [AskIds.Shown(AskId.TrackerStart)] = [StepId.TrackerStart],
        [AskIds.Shown(AskId.TrackerComplete)] = [StepId.TrackerComplete, StepId.Report], [AskIds.Shown(AskId.Disconnect)] = [StepId.Disconnect],
    };

    /// <summary>The step an ask is at now: the first of its steps that is not over.</summary>
    private static StepState? StepOf(Snapshot s, AskView ask) => !StepsOf.TryGetValue(ask.Id, out var its) ? null
        : s.Steps?.FirstOrDefault(x => its.Contains(x.Step) && x.State is not (StepAt.Done or StepAt.DoneByHand or StepAt.Skipped));
}
