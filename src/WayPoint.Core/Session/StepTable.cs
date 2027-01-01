using WayPoint.Core.Booking;
using WayPoint.Core.Closing;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;
using WayPoint.Core.Tracking;
using static WayPoint.Core.Session.StepAt;
using static WayPoint.Core.Session.StepOut;
using Handling = WayPoint.Core.Tracking.TrackerHandling.State;

namespace WayPoint.Core.Session;

/// <summary>What a step can be in that no machine of its own has a state for.</summary>
public enum StepCase
{
    /// <summary>Its ask stands and nobody is at it.</summary>
    NotBegun,
    Made, SeenDone, SaidDone, LeftOut,
    /// <summary>A press is out and nothing says what came of it; the second: a look read the place and found nothing.</summary>
    PressUnknown, NothingThere,
    /// <summary>The booking is made, and the airline makes the plan with it.</summary>
    PlanToCome,
    SignInExpired, SignInExpiredAgain,
    /// <summary>The programs wait for a step that the pilot left out.</summary>
    WaitsForLeftOut,
    SimStarting, WaitsForSim, SwitchedOff,
    CallsignTaken, TriesOver,
    /// <summary>The countdown to the connect was cut, and wayPoint counts anew once this is there again.</summary>
    CutBySim, CutByFiling, CutByScreen,
    /// <summary>The flight did not end as planned, so the pilot is asked before anything of its end runs.</summary>
    NotAsPlanned,
    FlightNotFinished,
    /// <summary>The tracker was waited for to run, and does not.</summary>
    NotRunning,
}

/// <param name="Limit">How long the state lasts at most. Null: until something else ends it.</param>
public sealed record StepRow(StepAt At, StepOn? On = null, StepWhy? Why = null, TimeSpan? Limit = null)
{
    /// <summary>With <see cref="TryingAgain"/>: the wait before the second try, before the third, and so on.</summary>
    public IReadOnlyList<TimeSpan> TryAfter { get; init; } = [];

    /// <summary>How many tries there are in all, the first one too.</summary>
    public int? Tries => TryAfter.Count == 0 ? null : TryAfter.Count + 1;

    /// <summary>The wait before this try; null when there is no such try.</summary>
    public TimeSpan? Before(int next) => next >= 2 && next <= Tries ? TryAfter[next - 2] : null;

    public IReadOnlyList<StepOut> Outs { get; init; } = [];
}

/// <summary>
/// Every step in every state it can be in: its limit and the ways on. A row is found by the step and the state's own value: one of a
/// machine's enum, a <see cref="StepCase"/>, or a word of the views of the programs and of closing them. A state with no row is not guessed.
/// </summary>
public static class StepTable
{
    private static readonly Dictionary<(StepId, object), StepRow> Table = [];

    /// <summary>The steps that can't be undone.</summary>
    private static readonly HashSet<StepId> OnceOnly =
        [StepId.Book, StepId.File, StepId.TrackerRefresh, StepId.TrackerStart, StepId.TrackerComplete, StepId.Report];

    /// <summary>What a program did not start for, by the word its view has for it. Null has no cause to name.</summary>
    private static readonly Dictionary<string, StepWhy> ProgramWhys = new()
    {
        ["off"] = StepWhy.SwitchedOff, ["unticked"] = StepWhy.SwitchedOff, ["noFile"] = StepWhy.NoFile, ["notSeen"] = StepWhy.NotSeen,
        ["needsAdmin"] = StepWhy.NeedsAdmin, ["refused"] = StepWhy.Refused, ["badOptions"] = StepWhy.BadOptions, ["notRecorded"] = StepWhy.NotSaved,
        ["interrupted"] = StepWhy.Interrupted, ["late"] = StepWhy.TooLate, ["old"] = StepWhy.TooLate, ["gone"] = StepWhy.Gone,
        ["changed"] = StepWhy.FileChanged, ["stopped"] = StepWhy.Restarted,
    };

    public static IReadOnlyDictionary<(StepId Step, object State), StepRow> Rows => Table;

    public static StepRow? Of(StepId step, object state) => Table.GetValueOrDefault((step, state));

    public static bool Once(StepId step) => OnceOnly.Contains(step);

    public static StepWhy? ProgramWhy(string? word) => word is not null && ProgramWhys.TryGetValue(word, out var why) ? why : null;

    static StepTable()
    {
        Looks();
        Books();
        Plans();
        Files();
        Programs();
        Tracks();
        Connects();
        Records();
        Ends();
    }

    private static void Row(StepId step, StepRow row, params object[] states)
    {
        foreach (var state in states) Table.Add((step, state), row);
    }

    private static void Needs(StepId step, IReadOnlyList<StepOut> outs, params (object State, StepWhy Why)[] rows)
    {
        foreach (var (state, why) in rows) Row(step, new(NeedsYou, Why: why) { Outs = outs }, state);
    }

    /// <summary>The ends every step with an ask can come to.</summary>
    private static void Over(StepId step)
    {
        Row(step, new(Done), StepCase.Made);
        Row(step, new(DoneByHand), StepCase.SeenDone, StepCase.SaidDone);
        Row(step, new(Skipped, Why: StepWhy.YouLeftOut), StepCase.LeftOut);
    }

    /// <summary>After a press nobody knows the end of, nothing that presses again is offered.</summary>
    private static void PressOut(StepId step)
    {
        Needs(step, [LookAgain, DidItMyself], (StepCase.PressUnknown, StepWhy.PressUnknown));
        Needs(step, [LookAgain, DidItMyself, NotThere], (StepCase.NothingThere, StepWhy.PressUnknown));
    }

    /// <summary>Before a flight there is. It makes no try by itself, and its question is the pilot's.</summary>
    private static void Looks()
    {
        const StepId it = StepId.Look;
        StepOut[] outs = [LookAgain, GoOn], atSite = [SignIn, LookAgain, GoOn];
        Row(it, new(Working, Limit: FlightSession.LookLimit) { Outs = outs }, LookAt.Reading);
        Row(it, new(Waiting, StepOn.SignIn) { Outs = atSite }, LookAt.SignedOut);
        Row(it, new(Waiting, StepOn.AirlineChoice) { Outs = atSite }, LookAt.ChooseAirline);
        Row(it, new(Waiting, StepOn.SecurityCheck) { Outs = atSite }, LookAt.RobotCheck);
        Row(it, new(Waiting, StepOn.SiteLimit) { Outs = outs }, LookAt.Limited);
        Row(it, new(Waiting, StepOn.YourAnswer) { Outs = [LookAgain] }, LookAt.Asks);
        Needs(it, outs, (LookAt.Unread, StepWhy.ListUnread));
    }

    private static void Books()
    {
        const StepId it = StepId.Book;
        var limits = new BookingLimits();
        StepOut[] outs = [LookAgain, DidItMyself, NotThisTime], atSignIn = [SignIn, DidItMyself, NotThisTime];
        Row(it, new(Working, Limit: limits.Load), BookingAt.Opening, BookingAt.Finding, BookingAt.FormOpening);
        Row(it, new(Working, Limit: limits.Trouble), BookingAt.Aircraft, BookingAt.Setting, BookingAt.Checking);
        Row(it, new(Working, Limit: limits.Booked), BookingAt.Pressed);
        Row(it, new(Done), BookingAt.Booked, BookingAt.NoPlanYet);
        Row(it, new(Waiting, StepOn.SignIn) { Outs = atSignIn }, BookingAt.SignedOut);
        Row(it, new(Waiting, StepOn.AirlineChoice) { Outs = outs }, BookingAt.ChooseAirline);
        Row(it, new(Waiting, StepOn.SecurityCheck) { Outs = outs }, BookingAt.RobotCheck);
        Row(it, new(Waiting, StepOn.Notices) { Outs = [NotThisTime] }, BookingAt.NoticesFirst);
        Row(it, new(Waiting, StepOn.SiteLimit) { Outs = outs }, BookingAt.Limited);
        Needs(it, outs,
            (StepCase.NotBegun, StepWhy.NotBegun), (BookingAt.Yours, StepWhy.Yours), (BookingAt.BookingOpen, StepWhy.OtherBookingOpen),
            (BookingAt.AlreadyBooked, StepWhy.AlreadyBooked), (BookingAt.Elsewhere, StepWhy.OtherSite), (BookingAt.NoFlight, StepWhy.NotListed),
            (BookingAt.SeveralFlights, StepWhy.SeveralListed), (BookingAt.ListUnread, StepWhy.ListUnread), (BookingAt.NoAircraft, StepWhy.NoAircraft),
            (BookingAt.SeveralAircraft, StepWhy.SeveralAircraft), (BookingAt.NoTimeZone, StepWhy.DayUnclear), (BookingAt.DayUnclear, StepWhy.DayUnclear),
            (BookingAt.Differs, StepWhy.Differs), (BookingAt.Missing, StepWhy.FieldMissing), (BookingAt.NotReady, StepWhy.NotReady),
            (BookingAt.Refused, StepWhy.Refused), (BookingAt.NoButton, StepWhy.NoButton), (BookingAt.PageChanged, StepWhy.PageChanged),
            (BookingAt.NoAnswer, StepWhy.NoAnswer), (BookingAt.NotRecorded, StepWhy.NotSaved), (BookingAt.NotPressed, StepWhy.NotPressed),
            (BookingAt.OtherAirline, StepWhy.OtherAirline), (BookingAt.Moved, StepWhy.Moved), (BookingAt.Closed, StepWhy.WindowClosed),
            (BookingAt.NoRuntime, StepWhy.NoWindow));
        Needs(it, [LookAgain, DidItMyself], (BookingAt.CantTell, StepWhy.PressUnknown));
        PressOut(it);
        Over(it);
    }

    private static void Plans()
    {
        const StepId it = StepId.Plan;
        var limits = new PlanStepLimits();
        StepOut[] outs = [MakeAgain, ReadAgain, DidItMyself, NotThisTime];
        Row(it, new(Working, Limit: limits.Load), MakingAt.Working);
        Row(it, new(Working, Limit: limits.Briefing), MakingAt.Pressed);
        Row(it, new(Waiting, StepOn.Plan) { Outs = [ReadAgain, DidItMyself, NotThisTime] }, MakingAt.Reading, StepCase.PlanToCome);
        Row(it, new(Waiting, StepOn.SignIn) { Outs = [SignIn, DidItMyself, NotThisTime] }, MakingAt.SignedOut);
        Row(it, new(Waiting, StepOn.SecurityCheck) { Outs = outs }, MakingAt.RobotCheck);
        Row(it, new(Waiting, StepOn.SiteLimit) { Outs = outs }, MakingAt.Limited);
        Needs(it, outs,
            (StepCase.NotBegun, StepWhy.NotBegun), (MakingAt.Yours, StepWhy.Yours), (MakingAt.InBrowser, StepWhy.Yours), (MakingAt.Differs, StepWhy.Differs),
            (MakingAt.Missing, StepWhy.FieldMissing), (MakingAt.NoButton, StepWhy.NoButton), (MakingAt.PageChanged, StepWhy.PageChanged),
            (MakingAt.NoRuntime, StepWhy.NoWindow), (MakingAt.NoAnswer, StepWhy.NoAnswer), (MakingAt.Closed, StepWhy.WindowClosed),
            (MakingAt.NotRecorded, StepWhy.NotSaved), (MakingAt.NotFound, StepWhy.NotFound), (MakingAt.Changed, StepWhy.FlightChanged));
        Over(it);
    }

    private static void Files()
    {
        const StepId it = StepId.File;
        var limits = new FilingLimits();
        StepOut[] outs = [LookAgain, DidItMyself, FileMyself, SkipFiling], atSignIn = [SignIn, DidItMyself, FileMyself, SkipFiling];
        Row(it, new(Working, Limit: FlightSession.FeedWait), FilingAt.Checking);
        Row(it, new(Working, Limit: limits.Load), FilingAt.Working);
        Row(it, new(Working, Limit: limits.Confirm), FilingAt.Pressed);
        Row(it, new(Waiting, StepOn.SignIn) { Outs = atSignIn }, FilingAt.SignedOut);
        Row(it, new(Waiting, StepOn.SecurityCheck) { Outs = outs }, FilingAt.RobotCheck);
        Row(it, new(Waiting, StepOn.Feed) { Outs = outs }, FilingAt.Unread);
        Row(it, new(Waiting, StepOn.Disconnect) { Outs = outs }, FilingAt.StillConnected);
        Row(it, new(Waiting, StepOn.SiteLimit) { Outs = outs }, FilingAt.Limited);
        Row(it, new(TryingAgain, Why: StepWhy.SignInExpired) { Outs = atSignIn, TryAfter = [TimeSpan.Zero] }, StepCase.SignInExpired);
        Needs(it, atSignIn, (StepCase.SignInExpiredAgain, StepWhy.SignInExpired));
        Needs(it, outs,
            (StepCase.NotBegun, StepWhy.NotBegun), (FilingAt.OtherFiling, StepWhy.OtherFiling), (FilingAt.ChecksDiffer, StepWhy.Differs),
            (FilingAt.NoText, StepWhy.NoFilingText), (FilingAt.TextDiffers, StepWhy.Differs), (FilingAt.Differs, StepWhy.Differs),
            (FilingAt.Missing, StepWhy.FieldMissing), (FilingAt.PageError, StepWhy.PageError), (FilingAt.NoButton, StepWhy.NoButton),
            (FilingAt.ButtonOff, StepWhy.ButtonOff), (FilingAt.PageChanged, StepWhy.PageChanged), (FilingAt.NoAnswer, StepWhy.NoAnswer),
            (FilingAt.NoLongerFits, StepWhy.PlanChanged), (FilingAt.Moved, StepWhy.Moved), (FilingAt.NotRecorded, StepWhy.NotSaved),
            (FilingAt.Closed, StepWhy.WindowClosed), (FilingAt.NoRuntime, StepWhy.NoWindow));
        Needs(it, [LookAgain, DidItMyself], (FilingAt.CantTell, StepWhy.PressUnknown));
        PressOut(it);
        Over(it);
    }

    private static void Programs()
    {
        const StepId held = StepId.AppsHeld, one = StepId.Program, sim = StepId.SimReady;
        Row(held, new(Waiting, StepOn.Booking) { Outs = [StartWithout] }, "booking");
        Row(held, new(Waiting, StepOn.Plan) { Outs = [StartWithout] }, "plan");
        Row(held, new(Waiting, StepOn.Filing) { Outs = [StartWithout] }, "filing");
        Needs(held, [StartWithout, NotThisTime], (StepCase.WaitsForLeftOut, StepWhy.StepLeftOut));

        StepOut[] outs = [StartNow, StartedIt, NotThisTime];
        Row(one, new(Waiting, StepOn.EarlierProgram) { Outs = outs }, "waiting");
        Row(one, new(Waiting, StepOn.Sim) { Outs = outs }, "withSim", StepCase.WaitsForSim);
        Row(one, new(Working, Limit: StartingRules.Wait(null)), "starting");
        Row(one, new(Working, Limit: StartingRules.Wait(ProgramList.Sim)), StepCase.SimStarting);
        Row(one, new(Done), "running");
        Row(one, new(DoneByHand), "wasRunning");
        Needs(one, outs, ("didntStart", StepWhy.NotSeen), ("cantTell", StepWhy.CantSee), ("left", StepWhy.Interrupted));
        Row(one, new(Skipped, Why: StepWhy.SwitchedOff), StepCase.SwitchedOff);
        Over(one);

        StepOut[] ready = [StartAppsNow, KeepWaiting];
        Row(sim, new(Waiting, StepOn.Sim, Limit: StartingRules.SimReady) { Outs = ready }, "waiting");
        Needs(sim, ready, ("notReady", StepWhy.SimNotReady), ("closed", StepWhy.SimClosed));
    }

    private static void Tracks()
    {
        StepOut[] before = [OpenTracker, LookAgain, DidItMyself, GoOnWithoutTracker], after = [LookAgain, ItsSent, OpenTracker, NoReport];
        foreach (var (step, wait, outs) in new[]
        {
            (StepId.TrackerRefresh, TrackerRules.FlightViewWait, before), (StepId.TrackerStart, TrackerRules.TrackingWait, before),
            (StepId.TrackerComplete, TrackerRules.SummaryWait, after), (StepId.Report, TrackerRules.SendWait, after),
        })
        {
            Row(step, new(Waiting, StepOn.Tracker) { Outs = outs }, Handling.Waiting);
            Row(step, new(Waiting, StepOn.Screen) { Outs = outs }, Handling.Held);
            Row(step, new(Working, Limit: TrackerRules.Countdown), Handling.Counting);
            Row(step, new(Working, Limit: wait), Handling.Pressed);
            // Refreshed, and its ask still stands: the booking has not shown yet.
            Row(step, step == StepId.TrackerRefresh ? new(Waiting, StepOn.TrackerBooking) { Outs = outs } : new(Done), Handling.Done);
            Needs(step, outs, (Handling.Stopped, StepWhy.TrackerStopped), (StepCase.NotBegun, StepWhy.NotBegun));
            if (outs == before)
            {
                PressOut(step);
                Needs(step, [StartNow, StartMyself, GoOnWithoutTracker], (StepCase.NotRunning, StepWhy.NotSeen));
            }
            else Needs(step, [LookAgain, ItsSent], (StepCase.PressUnknown, StepWhy.PressUnknown));
            Over(step);
        }
    }

    private static void Connects()
    {
        const StepId on = StepId.Connect, off = StepId.Disconnect;
        StepOut[] connect = [ConnectNow, Connected, FlyOffline], disconnect = [DoIt, LeaveIt];
        foreach (var (step, outs) in new[] { (on, connect), (off, disconnect) })
        {
            Row(step, new(Working, Limit: ClientHandling.Countdown), ClientAt.Counting);
            Row(step, new(Working, Limit: ClientHandling.EventLimit), ClientAt.Sent);
            Needs(step, outs,
                (StepCase.NotBegun, StepWhy.NotBegun), (ClientAt.Stopped, StepWhy.YouStopped), (ClientAt.Failed, StepWhy.Refused),
                (ClientAt.NoAnswer, StepWhy.NoAnswer), (ClientAt.NoEvent, StepWhy.NotConfirmed), (ClientAt.NoFeed, StepWhy.NotConfirmed),
                (ClientAt.NotRecorded, StepWhy.NotSaved), (ClientAt.AlreadyConnected, StepWhy.ConnectedAlready));
            Over(step);
        }
        Row(on, new(Waiting, StepOn.Feed, Limit: ClientHandling.FeedLimit) { Outs = connect }, ClientAt.Connected);
        Row(on, new(TryingAgain, Why: StepWhy.SimNotReady)
            { Outs = connect, TryAfter = [.. Enumerable.Repeat(ClientHandling.RetryAfter, ClientHandling.MaxAsks - 1)] }, ClientAt.SimNotReady);
        Row(on, new(Waiting, StepOn.Sim) { Outs = connect }, StepCase.CutBySim);
        Row(on, new(Waiting, StepOn.Filing) { Outs = connect }, StepCase.CutByFiling);
        Row(on, new(Waiting, StepOn.Screen) { Outs = connect }, StepCase.CutByScreen);
        Needs(on, connect, (StepCase.TriesOver, StepWhy.SimNotReady), (StepCase.CallsignTaken, StepWhy.CallsignTaken), (ClientAt.Disconnected, StepWhy.NotConnected));
        Row(off, new(Done), ClientAt.Disconnected);
        Needs(off, disconnect, (ClientAt.Connected, StepWhy.StillConnected), (ClientAt.SimNotReady, StepWhy.Refused));
    }

    private static void Records()
    {
        const StepId it = StepId.Recording;
        Row(it, new(Done), RecorderState.Idle);
        Row(it, new(Waiting, StepOn.FlightEnd) { Outs = [EndFlight] }, RecorderState.Recording);
        Row(it, new(Waiting, StepOn.Sim) { Outs = [KeepWaiting, Crashed, EndFlight] }, RecorderState.Waiting);
        Needs(it, [KeepWaiting, EndFlight], (RecorderState.Failed, StepWhy.NotSaved));
        Needs(it, [Resume, EndFlight], (InterruptionCause.SimClosed, StepWhy.SimClosed), (InterruptionCause.FlightReplaced, StepWhy.FlightReplaced),
            (InterruptionCause.CoreRestart, StepWhy.Restarted));
    }

    private static void Ends()
    {
        const StepId close = StepId.ClosePrograms;
        StepOut[] outs = [DoIt, LeaveIt];
        Row(StepId.EndQuestion, new(Waiting, StepOn.YourAnswer, StepWhy.NotAsPlanned) { Outs = [SendAsItIs, NoReport, Later] }, StepCase.NotAsPlanned);
        Row(close, new(Working, Limit: ClosingRules.Gone), "countdown");
        Row(close, new(Waiting, StepOn.SimGone) { Outs = outs }, "held");
        Row(close, new(Waiting, StepOn.YourAnswer) { Outs = outs }, "asks");
        Row(close, new(Working, Limit: ClosingRules.AnswerWait), "closing");
        Row(close, new(Waiting, StepOn.Report, Limit: ClosingRules.ReportWait) { Outs = outs }, "waiting");
        Needs(close, outs, ("leftOpen", StepWhy.LeftOpen), ("left", StepWhy.LeftOpen), ("flightCantTell", StepWhy.FlightUnknown));
        Row(close, new(Skipped, Why: StepWhy.FlightNotFinished), StepCase.FlightNotFinished);
        Over(close);
    }
}
