using WayPoint.Core.Plans;

namespace WayPoint.Core.Pegasus;

public enum PegasusStep { Refresh, Start, Complete, Submit, Continue, Next }

/// <summary>What Pegasus's log has said of the flight. The counts only rise.</summary>
/// <param name="Completed">A "Completed" line was read after the flight moved, and no tracking or phase line since.</param>
public sealed record PegasusLogFacts(bool Readable, bool Completed, int Tracked, int Sent, int StartsFailed);

/// <summary>One look at the world. A fact that could not be read is null and is never taken as "no".</summary>
/// <param name="LogAtLook">The log's facts as applied before this look began.</param>
public sealed record PegasusFacts(
    bool Submits, bool Booked, bool? Running, bool? SimRunning, bool SimGone, bool Unmoved, bool OnStand,
    bool? AtOrigin, bool? AtDestination, bool? OnGround, bool? StoodStill, bool? EnginesOff, bool? BrakeSet,
    PegasusLogFacts Log, bool ScreenSeen, PegasusLook? Look, PegasusLogFacts? LogAtLook)
{
    /// <summary>The three asks that are open: a step acts only for an open one.</summary>
    public bool RefreshAsk { get; init; }
    public bool StartAsk { get; init; }
    public bool CompleteAsk { get; init; }
    /// <summary>The plan's destination, for the words.</summary>
    public string? Destination { get; init; }
}

/// <summary>What is said on the Pegasus asks while the setting is on.</summary>
/// <param name="Ask">The ask that <paramref name="Title"/> and <paramref name="Note"/> belong to.</param>
/// <param name="HoldsReport">wayPoint's own Submit is under way or unproven: the log's line alone closes nothing.</param>
public sealed record PegasusWords(bool On, AskId? Ask, string? Title, string? Note, bool HoldsReport)
{
    public const string SendTitle = "Send your report in Pegasus";

    /// <summary>Instead of the ask's own line, which would tell the pilot to press what may be pressed.</summary>
    public string? Line { get; init; }

    /// <summary>What the Refresh and Start asks say while wayPoint is to press there itself; null leaves the pilot's words.</summary>
    public PegasusOwnWords? Refresh { get; init; }
    public PegasusOwnWords? Start { get; init; }
}

/// <param name="Note">Why the press is held, beside the line.</param>
public sealed record PegasusOwnWords(string Title, string Line, string? Note = null)
{
    /// <summary>It ends without the pilot: there is nothing to press.</summary>
    public bool Works { get; init; }
}

/// <summary>Only while counting down.</summary>
/// <param name="Step">continue, refresh, next, start, complete or submit.</param>
public sealed record PegasusCountdownView(string FlightId, string Step, int Round, int SecondsLeft);

/// <summary>
/// Decides when wayPoint presses one of Pegasus's known buttons for one flight, each at most once. Any doubt ends the
/// step with one plain line, and the ask stays. Single-threaded, with no clock and no IO of its own.
/// </summary>
public sealed class PegasusHandling(string flightId, PegasusNames names, Func<PegasusStep, bool> pressed)
{
    private enum State { Waiting, Held, Counting, Pressed, Done, Stopped }

    private enum Back { No, ByGuard, ByPilot }

    private sealed class Outcome
    {
        public State State;
        public string? Why;
        /// <summary>When the press was made or answered.</summary>
        public TimeSpan PressedAt;
        /// <summary>The press is made or being made, and its answer is not applied yet.</summary>
        public bool Out;
        /// <summary>The press was made, or may have been.</summary>
        public bool Made;
        /// <summary>Who stopped the step while its press was out.</summary>
        public Back Back;
        public int Round;
        /// <summary>From when its own wait is counted.</summary>
        public TimeSpan? Since;
        public bool Open => State is State.Waiting or State.Held or State.Counting;
    }

    private const string NotAsKnown = "Pegasus's window isn't as wayPoint knows it, so it pressed nothing.";
    private const string CantTellSim = "wayPoint can't tell the sim's state, so it pressed nothing.";
    private const string NoBrake = "wayPoint can't tell that the parking brake is set, so it pressed nothing.";
    private const string NotCompleted = "Pegasus's log doesn't say the flight is completed, so wayPoint pressed nothing.";
    private const string NotTold = "wayPoint can't tell that your booking shows in Pegasus, so it pressed nothing.";
    private const string Comment = "There is a comment in Pegasus, so wayPoint left Submit to you.";
    private const string Left = "You took this over. wayPoint presses nothing more.";
    private const string NotSaved = "wayPoint can't save the flight, so it pressed nothing.";
    private const string ReportUnproven = "Can't tell if the report went through. Look in Pegasus.";
    private const string ClosedSince = "wayPoint was closed after it pressed here, and it never presses twice.";
    private const string TakenBack = "wayPoint took the press back, so it pressed nothing.";
    private const string AlreadyPressed = "wayPoint had already pressed Complete Flight. It presses nothing more.";
    private const string MaybePressed = "wayPoint may already have pressed Complete Flight. It presses nothing more.";
    private const string Differs = "The booking Pegasus loaded isn't this flight's callsign and route, so wayPoint pressed nothing more.";
    private const string CantTellBooking = "wayPoint can't tell that Pegasus loaded this flight's booking, so it pressed nothing more.";
    private const string NoSim = "Pegasus hasn't found the sim, so wayPoint didn't press Start Flight.";
    private const string NoticeAgain = "Pegasus shows its notice again, and wayPoint presses Continue only once.";
    private const string StaysListed = "Your booking is listed in Pegasus but did not open. Click it there and wayPoint goes on.";
    private const string Moved = "An engine ran or the aircraft moved, so wayPoint presses nothing more in Pegasus.";
    private const string RefreshYourself = " Press refresh there yourself.";
    private const string StartYourself = " Start the flight there yourself.";
    private const string LookFirst = "Look in Pegasus before you press anything there.";

    private static readonly PegasusStep[] Prepares = [PegasusStep.Continue, PegasusStep.Refresh, PegasusStep.Next, PegasusStep.Start];

    private readonly Outcome[] _steps = Enumerable.Range(0, Enum.GetValues<PegasusStep>().Length).Select(_ => new Outcome()).ToArray();
    private TimeSpan? _gateSince;
    private int _round;
    private TimeSpan _counted;
    private TimeSpan _countedAt;
    private TimeSpan? _lastLook;
    private TimeSpan? _standAt;
    private TimeSpan? _runningSince;
    /// <summary>The window of the countdown under way, then of the press.</summary>
    private string? _window;
    /// <summary>The log's counts at the latest press.</summary>
    private PegasusLogFacts? _atPress;
    private PegasusFacts? _facts;
    private bool _holds;

    private Outcome Of(PegasusStep step) => _steps[(int)step];

    /// <summary>The control that a step presses. No step falls back to another's.</summary>
    public static PegasusControl ControlOf(PegasusStep step) => step switch
    {
        PegasusStep.Continue => PegasusControl.Continue,
        PegasusStep.Refresh => PegasusControl.Refresh,
        PegasusStep.Next => PegasusControl.Next,
        PegasusStep.Start => PegasusControl.Start,
        PegasusStep.Complete => PegasusControl.CompleteFlight,
        PegasusStep.Submit => PegasusControl.Submit,
        _ => throw new ArgumentOutOfRangeException(nameof(step)),
    };

    /// <summary>A readable open look showed Pegasus's flight view with this flight's line.</summary>
    public bool BookingShows { get; private set; }

    /// <summary>wayPoint's own Submit, proven by the log's line and then "No Flight".</summary>
    public bool ReportProven => ProvenLog is not null;

    /// <summary>The log's counts when the report was proven: a later line undoes what closing may take from it.</summary>
    public PegasusLogFacts? ProvenLog { get; private set; }

    public string FlightId => flightId;

    public bool Awaiting(PegasusStep step) => Of(step) is { State: State.Pressed, Out: true };

    public PegasusCountdownView? View
    {
        get
        {
            foreach (var step in Enum.GetValues<PegasusStep>())
                if (Of(step) is { State: State.Counting } counting)
                    return new(flightId, step.ToString().ToLowerInvariant(), counting.Round,
                        (int)Math.Ceiling((PegasusRules.Countdown - _counted).TotalSeconds));
            return null;
        }
    }

    public PegasusWords Words
    {
        get
        {
            var submit = Of(PegasusStep.Submit);
            // "Press Submit there" only while the summary was last seen open and wayPoint has not pressed it.
            var send = Of(PegasusStep.Complete).State == State.Done && !submit.Made
                && _facts is { Look: { } look } f && PegasusShapes.SummaryOpen(look)
                && (!f.Submits || submit.State == State.Stopped);
            // A press of wayPoint's that came to nothing seen.
            var unproven = new[] { Of(PegasusStep.Complete), submit }.Any(s => s is { State: State.Stopped, Made: true });
            var title = send ? PegasusWords.SendTitle : null;
            var complete = NoteOf(PegasusStep.Submit) ?? NoteOf(PegasusStep.Complete);
            var refresh = NoteOf(PegasusStep.Refresh) ?? NoteOf(PegasusStep.Continue);
            var start = NoteOf(PegasusStep.Start) ?? NoteOf(PegasusStep.Next);
            // The ask the bar shows: once off blocks the start takes it.
            var (ask, note) = _facts switch
            {
                { OnStand: true } => (AskId.CompletePegasus, complete),
                { Unmoved: false, Log.Tracked: 0 } p when p.StartAsk || p.RefreshAsk => p.StartAsk
                    ? (AskId.StartPegasus, Moved + StartYourself) : (AskId.RefreshPegasus, Moved + RefreshYourself),
                { Unmoved: false } => (AskId.StartPegasus, start),
                { RefreshAsk: true } when refresh is not null => (AskId.RefreshPegasus, refresh),
                _ => (AskId.StartPegasus, start),
            };
            var line = unproven && !send ? LookFirst : null;
            return new(true, note is null && title is null && line is null ? null : ask, title, note, _holds)
                { Line = line, Refresh = OwnWords(PegasusStep.Refresh, PegasusStep.Continue), Start = OwnWords(PegasusStep.Start, PegasusStep.Next) };
        }
    }

    /// <summary>The words of an ask whose press wayPoint is to make, is making or waits for; null once that is the pilot's.</summary>
    /// <param name="before">The press that may have to come first.</param>
    private PegasusOwnWords? OwnWords(PegasusStep step, PegasusStep before)
    {
        if (_facts is not { Unmoved: true, Booked: true, Log.Tracked: 0 } f || !Asked(step, f) || !names.Proven(ControlOf(step))
            || Of(step).State is State.Done or State.Stopped || Of(before).State == State.Stopped) return null;
        // Without the refresh nothing shows the booking, and Start has nothing to press: the pilot goes on there.
        if (step == PegasusStep.Start && !BookingShows && (!f.RefreshAsk || Of(PegasusStep.Refresh).State == State.Stopped
            || Of(PegasusStep.Continue).State == State.Stopped)) return null;
        var refresh = step == PegasusStep.Refresh;
        var title = refresh ? "wayPoint refreshes Pegasus" : "wayPoint starts the flight in Pegasus";
        if (NoteOf(Of(step).State == State.Waiting ? before : step) is { } at)
            return Of(step).State == State.Held || Of(before).State == State.Held
                ? new(title, refresh ? "wayPoint presses refresh in Pegasus for you." : "wayPoint starts the flight in Pegasus for you.", at)
                : new(title, at + " Nothing to press.") { Works = true };
        var (wait, byItself) = Waits(step, f);
        return new(title, wait is not null
            ? $"{wait} Then wayPoint {(refresh ? "presses refresh" : "starts the flight")} in Pegasus.{(byItself ? " Nothing to press." : "")}"
            : refresh ? "wayPoint presses refresh in Pegasus for you. Nothing to press."
            : BookingShows ? "wayPoint starts the flight in Pegasus for you. Nothing to press."
            : "wayPoint starts the flight in Pegasus once your booking shows there. Nothing to press.") { Works = byItself };
    }

    /// <summary>What a press is waiting for, told from the facts of now, and whether that ends without the pilot.</summary>
    private static (string? Line, bool ByItself) Waits(PegasusStep step, PegasusFacts f)
    {
        if (f.SimGone) return ("Waiting for MSFS to run.", true);
        // Nothing has been looked at yet.
        if (f is { Running: null, Look: null }) return (null, true);
        if (f.Running == false || f.Look?.Reach == WindowReach.NotRunning) return ("Waiting for Pegasus to run.", false);
        if (f.Running is null || f.Look?.Reach == WindowReach.TrayOnly) return ("Waiting for Pegasus's window to open.", true);
        if (step != PegasusStep.Start) return (null, true);
        if (f.SimRunning == false) return ("Waiting for the sim to be unpaused.", false);
        if (f.SimRunning is null) return ("Waiting for data from MSFS.", true);
        if (!ReadyToStart(f)) return ("Waiting for the aircraft to stand at its departure airport.", false);
        return f.Look?.Control(PegasusControl.Start) == ControlState.Disabled ? ("Waiting for Pegasus to find the sim.", true) : (null, true);
    }

    private string? NoteOf(PegasusStep step) => Of(step) switch
    {
        { State: State.Stopped } s => s.Why,
        { State: State.Held } => "wayPoint waits for an open, unlocked screen before it presses.",
        { State: State.Pressed } => step switch
        {
            PegasusStep.Continue => "wayPoint pressed Continue and waits for Pegasus's main page.",
            PegasusStep.Next => "wayPoint pressed Next and waits for the booking page.",
            PegasusStep.Refresh => "wayPoint pressed refresh and waits for your booking to show.",
            PegasusStep.Start => "wayPoint pressed start and waits for tracking.",
            _ => "wayPoint waits for Pegasus to finish the flight.",
        },
        _ => null,
    };

    /// <summary>Whether a look is due. False ends the turn with no process, log or window call.</summary>
    public bool Wants(PegasusFacts facts, TimeSpan at)
    {
        // The words follow the facts also when no look is due.
        _facts = facts with { Look = _facts?.Look, Running = _facts?.Running, ScreenSeen = _facts?.ScreenSeen ?? false };
        var busy = _steps.Any(s => s.State is State.Counting or State.Pressed);
        if (!busy && !LeftToDo(facts)) return false;
        var every = busy || facts.OnStand ? PegasusRules.LiveEvery : PegasusRules.QuietEvery;
        if (_lastLook is { } last && at - last < every - TimeSpan.FromMilliseconds(500)) return false;
        _lastLook = at;
        return true;
    }

    private bool LeftToDo(PegasusFacts facts)
    {
        if (facts.OnStand)
            return facts.CompleteAsk && (Of(PegasusStep.Complete).Open
                || (Of(PegasusStep.Complete).State == State.Done && Of(PegasusStep.Submit).Open && facts.Submits));
        if (!facts.Unmoved || !facts.Booked || facts.Log.Tracked > 0) return false;
        // Read while either ask is open, whatever became of the step: the pilot's own refresh shows the booking.
        return (facts.RefreshAsk && Of(PegasusStep.Refresh).State != State.Done)
            || (facts.StartAsk && Of(PegasusStep.Start).State != State.Done);
    }

    /// <summary>Takes one look and gives at most one press.</summary>
    public (PegasusStep Step, PegasusLook Seen)? Step(PegasusFacts facts, TimeSpan at)
    {
        _facts = facts;
        if (facts.OnStand) _standAt ??= at;
        if (facts.Running == true) _runningSince ??= at;
        Booking(facts);
        Recorded();
        Results(facts, at);
        if (facts.OnStand)
        {
            if (Of(PegasusStep.Complete).Open) return Complete(facts, at);
            return Of(PegasusStep.Complete).State == State.Done && Of(PegasusStep.Submit).Open ? Submit(facts, at) : null;
        }
        if (!facts.Unmoved)
        {
            // What was still waited for in Prepare is over.
            foreach (var step in Prepares)
                if (Of(step).Open) Stop(step);
            return null;
        }
        if (!facts.Booked) return null;
        return Prepare(facts, at);
    }

    private void Booking(PegasusFacts facts)
    {
        if (facts is not { Booked: true, Look: { Reach: WindowReach.Open } look }) return;
        if (PegasusShapes.FlightShown(look) && look.UserLine == BookingMatch.Same) BookingShows = true;
    }

    /// <summary>A press in the file that this run did not make: never again.</summary>
    private void Recorded()
    {
        foreach (var step in Enum.GetValues<PegasusStep>())
            if (Of(step).Open && pressed(step)) Stop(step, ClosedSince);
    }

    private void Stop(PegasusStep step, string? why)
    {
        var s = Of(step);
        if (s.State is State.Done or State.Stopped) return;
        (s.State, s.Why) = (State.Stopped, why);
    }

    private void Finish(PegasusStep step) => (Of(step).State, Of(step).Why) = (State.Done, null);

    /// <summary>What the presses came to.</summary>
    private void Results(PegasusFacts facts, TimeSpan at)
    {
        var look0 = facts.Look is { Reach: WindowReach.Open } open ? open : null;
        var cont = Of(PegasusStep.Continue);
        if (cont.State is State.Counting or State.Pressed)
        {
            if (look0 is { View: not (PegasusView.Notice or PegasusView.None) }) Finish(PegasusStep.Continue);
            else if (cont.State == State.Pressed && at - cont.PressedAt >= PegasusRules.WindowWait)
                Stop(PegasusStep.Continue, "wayPoint pressed Continue, but Pegasus's notice stayed.");
        }

        var refresh = Of(PegasusStep.Refresh);
        if (refresh.State != State.Done && (BookingShows || facts.Log.Tracked > 0)) Finish(PegasusStep.Refresh);
        else if (refresh.State == State.Pressed && look0?.UserLine != BookingMatch.Differs
            && at - refresh.PressedAt >= PegasusRules.FlightViewWait)
            Stop(PegasusStep.Refresh, look0 is not null && PegasusShapes.FlightShown(look0)
                ? CantTellBooking
                : look0 is not null && PegasusShapes.SelectListedPage(look0) ? StaysListed
                : "wayPoint pressed refresh, but Pegasus opened no booking.");

        var next = Of(PegasusStep.Next);
        if (next.State is State.Waiting or State.Held or State.Counting or State.Pressed)
        {
            if (look0 is { View: PegasusView.Booking } || facts.Log.Tracked > 0) Finish(PegasusStep.Next);
            else if (next.State == State.Pressed && at - next.PressedAt >= PegasusRules.BookingWait)
                Stop(PegasusStep.Next, "wayPoint pressed Next, but saw no booking page.");
        }

        var start = Of(PegasusStep.Start);
        if (start.State == State.Pressed)
        {
            if (facts.Log.Tracked > _atPress!.Tracked) Finish(PegasusStep.Start);
            else if (facts.Log.StartsFailed > _atPress.StartsFailed) Stop(PegasusStep.Start, "Pegasus says the flight could not be started.");
            else if (at - start.PressedAt >= PegasusRules.TrackingWait) Stop(PegasusStep.Start, "wayPoint pressed start, but saw no tracking.");
        }
        else if (start.State != State.Done && facts.Log.Tracked > 0) Finish(PegasusStep.Start);

        var complete = Of(PegasusStep.Complete);
        if (complete.State == State.Pressed)
        {
            if (facts.Look is { } look && look.Window == _window && PegasusShapes.SummaryOpen(look)) Finish(PegasusStep.Complete);
            else if (at - complete.PressedAt >= PegasusRules.SummaryWait)
                Stop(PegasusStep.Complete, "wayPoint pressed Complete Flight, but saw no summary.");
        }

        var submit = Of(PegasusStep.Submit);
        if (submit.State == State.Pressed)
        {
            // The look must have begun after the line was applied.
            if (facts.Look is { } look && look.Window == _window && facts.LogAtLook?.Sent > _atPress!.Sent && PegasusShapes.EmptyPage(look))
            {
                Finish(PegasusStep.Submit);
                (ProvenLog, _holds) = (facts.Log, false);
            }
            else if (at - submit.PressedAt >= PegasusRules.SendWait) Stop(PegasusStep.Submit, ReportUnproven);
        }
    }

    private static string? Unreached(WindowReach reach) => reach switch
    {
        WindowReach.Open => null,
        WindowReach.TrayOnly or WindowReach.NotRunning => "Pegasus has no open window, so wayPoint pressed nothing.",
        WindowReach.Elevated => "Pegasus runs as administrator, so wayPoint pressed nothing.",
        WindowReach.OtherPlace => "Pegasus runs from another folder, so wayPoint pressed nothing.",
        WindowReach.NoPath => "wayPoint can't tell where Pegasus is installed, so it pressed nothing.",
        WindowReach.SeveralPrograms => "More than one Pegasus is open, so wayPoint pressed nothing.",
        _ => "wayPoint can't read Pegasus's window, so it pressed nothing.",
    };

    private static string Unknown(PegasusStep step) => step switch
    {
        PegasusStep.Continue => "wayPoint doesn't know Pegasus's Continue button yet, so it pressed nothing.",
        PegasusStep.Next => "wayPoint doesn't know Pegasus's Next button yet, so it pressed nothing.",
        PegasusStep.Refresh => "wayPoint doesn't know Pegasus's refresh button yet, so it pressed nothing.",
        PegasusStep.Start => "wayPoint doesn't know Pegasus's start button yet, so it pressed nothing.",
        _ => NotAsKnown,
    };

    private (PegasusStep, PegasusLook)? Press(PegasusStep step, PegasusLook look, PegasusFacts facts, TimeSpan at)
    {
        var s = Of(step);
        (s.State, s.PressedAt, s.Out, s.Made) = (State.Pressed, at, true, true);
        (_window, _atPress) = (look.Window, facts.Log);
        if (step == PegasusStep.Submit) _holds = true;
        return (step, look);
    }

    private static bool Asked(PegasusStep step, PegasusFacts f) => step switch
    {
        PegasusStep.Continue => f.RefreshAsk || f.StartAsk,
        PegasusStep.Refresh => f.RefreshAsk,
        PegasusStep.Next or PegasusStep.Start => f.StartAsk,
        _ => false,
    };

    private void StopAll(IEnumerable<PegasusStep> steps, string? why)
    {
        foreach (var step in steps.ToList()) Stop(step, why);
    }

    /// <summary>Pegasus's window is judged page by page: only the step whose page shows may act, one press per look.</summary>
    private (PegasusStep, PegasusLook)? Prepare(PegasusFacts facts, TimeSpan at)
    {
        var look = facts.Look;
        if (look is { UserLine: BookingMatch.Differs } or { BookingFields: BookingMatch.Differs })
        {
            // A booking that is not this flight's: nothing more is pressed, a press that is out included.
            StopAll(Prepares.Where(step => Of(step) is { State: not (State.Done or State.Stopped) }), Differs);
            return null;
        }
        // A countdown whose ask closed meanwhile: the pilot got there first.
        foreach (var step in Prepares)
            if (Of(step).State == State.Counting && !Asked(step, facts)) Stop(step, null);
        var open = Prepares.Where(step => Of(step).Open && Asked(step, facts)).ToList();
        foreach (var step in open.Where(step => !names.Proven(ControlOf(step))).ToList())
        {
            Stop(step, Unknown(step));
            open.Remove(step);
        }
        if (open.Count == 0) return null;
        if (Gate(facts, at, open) is not { } seen) return null;

        PegasusStep? target = null;
        bool Open(PegasusStep step) => open.Contains(step);
        PegasusStep? Main() => Open(PegasusStep.Refresh) ? PegasusStep.Refresh : Open(PegasusStep.Start) ? PegasusStep.Start : null;
        void StopMain(string why)
        {
            if (Main() is { } main) Stop(main, why);
        }
        var awaiting = Prepares.Any(step => Of(step).State == State.Pressed);
        // A press that is out is waited for: its own result decides, and no other step acts or stops meanwhile.
        if (awaiting) return null;
        if (PegasusShapes.NoticePage(seen))
        {
            var cont = Of(PegasusStep.Continue);
            if (Open(PegasusStep.Continue)) target = PegasusStep.Continue;
            else if (cont.State is State.Done or State.Stopped) StopMain(cont.Made ? NoticeAgain : cont.Why ?? Left);
        }
        else if (PegasusShapes.SelectEmptyPage(seen) || PegasusShapes.SelectListedPage(seen))
        {
            if (Open(PegasusStep.Refresh)) target = PegasusStep.Refresh;
        }
        else if (seen.View == PegasusView.Select && !(seen.NoFlight && seen.NoBookings))
        {
            if (Open(PegasusStep.Refresh)) Stop(PegasusStep.Refresh, NotTold);
        }
        else if (PegasusShapes.PilotPage(seen))
        {
            if (Open(PegasusStep.Refresh)) Stop(PegasusStep.Refresh, CantTellBooking);
            else if (Open(PegasusStep.Next)) target = PegasusStep.Next;
        }
        else if (PegasusShapes.StartPage(seen))
        {
            if (Open(PegasusStep.Refresh)) Stop(PegasusStep.Refresh, CantTellBooking);
            else if (Open(PegasusStep.Start)) target = PegasusStep.Start;
        }
        else
            StopMain(NotAsKnown);

        foreach (var step in Prepares)
            if (Of(step).State == State.Counting && step != target) Stop(step, NotAsKnown);
        return target is { } acts ? Act(acts, seen, facts, at) : null;
    }

    /// <summary>The conditions that hold for every step; the look when they do, else null.</summary>
    private PegasusLook? Gate(PegasusFacts facts, TimeSpan at, List<PegasusStep> open)
    {
        // A sim that is not there, or Pegasus not running, is waited for: it may be started yet.
        if (facts.SimGone || facts.Running == false || facts.Look is not { } look || look.Reach == WindowReach.NotRunning)
        {
            Again(open);
            return null;
        }
        if (facts.Running is null || look.Reach == WindowReach.TrayOnly)
        {
            _gateSince ??= _runningSince ?? at;
            if (at - _gateSince >= PegasusRules.WindowWait) StopAll(open, Unreached(facts.Running is null ? WindowReach.CantRead : look.Reach));
            else Again(open);
            return null;
        }
        _gateSince = null;
        if (Unreached(look.Reach) is { } why)
        {
            StopAll(open, why);
            return null;
        }
        if (look.Question)
        {
            StopAll(open, NotAsKnown);
            return null;
        }
        return look;
    }

    /// <summary>What a countdown needs can't be told just now, on an aircraft that has not moved: it starts again in full.</summary>
    private void Again(PegasusStep step)
    {
        var s = Of(step);
        s.Since = null;
        // Held too: what it waits for now is another thing than the screen.
        if (s.State is State.Counting or State.Held) s.State = State.Waiting;
    }

    private void Again(IEnumerable<PegasusStep> steps)
    {
        foreach (var step in steps) Again(step);
    }

    /// <summary>One step's own guards, then its countdown.</summary>
    private (PegasusStep, PegasusLook)? Act(PegasusStep step, PegasusLook look, PegasusFacts facts, TimeSpan at)
    {
        var s = Of(step);
        var control = look.Control(ControlOf(step));
        if (s.State == State.Counting && look.Window != _window)
        {
            Stop(step, NotAsKnown);
            return null;
        }
        switch (step)
        {
            case PegasusStep.Refresh or PegasusStep.Next when control == ControlState.Disabled:
                s.Since ??= at;
                if (s.State == State.Counting || at - s.Since >= PegasusRules.WindowWait) Stop(step, NotAsKnown);
                return null;
            case PegasusStep.Next when look.UserLine != BookingMatch.Same:
                Stop(step, CantTellBooking);
                return null;
            case PegasusStep.Start:
                if (look.BookingFields != BookingMatch.Same)
                {
                    Stop(step, CantTellBooking);
                    return null;
                }
                if (!BookingShows)
                {
                    Stop(step, NotTold);
                    return null;
                }
                // The sim's conditions are waited for until the flight moves. Read not to hold, they end a countdown.
                if (!ReadyToStart(facts))
                {
                    if (s.State == State.Counting && (facts.OnGround == false || facts.StoodStill == false || facts.AtOrigin == false)) Stop(step, CantTellSim);
                    else Again(step);
                    return null;
                }
                if (control == ControlState.Disabled)
                {
                    if (s.State == State.Counting) Again(step);
                    s.Since ??= at;
                    if (at - s.Since >= PegasusRules.TrackingWait) Stop(step, NoSim);
                    return null;
                }
                s.Since = null;
                break;
        }
        return Count(step, look, facts, at);
    }

    private static bool ReadyToStart(PegasusFacts f) =>
        f is { SimRunning: true, SimGone: false, OnGround: true, StoodStill: true, AtOrigin: true };

    /// <summary>Why the sim and the aircraft don't allow a press on stand, whatever time passes; null when they do.</summary>
    private static string? Unfit(PegasusFacts f)
    {
        if (f.SimGone || f.SimRunning is null || f is not { OnGround: true, StoodStill: true, EnginesOff: true }) return CantTellSim;
        if (f.AtDestination == false) return $"You are not at {f.Destination}, so wayPoint pressed nothing.";
        return f.AtDestination is null ? CantTellSim : null;
    }

    /// <summary>What may only not be met yet.</summary>
    private static string? NotYet(PegasusFacts f) =>
        f.SimRunning == false ? CantTellSim
        : f.BrakeSet != true ? NoBrake
        : f.Log is not { Readable: true, Completed: true } ? NotCompleted : null;

    private (PegasusStep, PegasusLook)? Complete(PegasusFacts facts, TimeSpan at)
    {
        var s = Of(PegasusStep.Complete);
        if (!facts.CompleteAsk)
        {
            // Closed under a countdown: the pilot got there first.
            if (s.State != State.Waiting) Stop(PegasusStep.Complete, null);
            return null;
        }
        if (!names.Proven(PegasusControl.CompleteFlight))
        {
            Stop(PegasusStep.Complete, Unknown(PegasusStep.Complete));
            return null;
        }
        if (Unfit(facts) is { } unfit)
        {
            Stop(PegasusStep.Complete, unfit);
            return null;
        }
        if (facts.Look is not { } look) return null;
        var control = look.Control(PegasusControl.CompleteFlight);
        // A button that is only disabled leaves the page known.
        var known = PegasusShapes.CompletePage(control == ControlState.Disabled
            ? look with { Controls = new Dictionary<PegasusControl, ControlState>(look.Controls) { [PegasusControl.CompleteFlight] = ControlState.Enabled } }
            : look);
        var shape = Unreached(look.Reach) ?? (known && (s.State != State.Counting || look.Window == _window) ? null : NotAsKnown);
        if (shape is not null)
        {
            Stop(PegasusStep.Complete, shape);
            return null;
        }
        var wait = NotYet(facts) ?? (control == ControlState.Disabled ? NotAsKnown : null);
        if (wait is not null)
        {
            if (s.State == State.Counting || at - _standAt >= PegasusRules.StandWait) Stop(PegasusStep.Complete, wait);
            else s.State = State.Waiting;
            return null;
        }
        return Count(PegasusStep.Complete, look, facts, at);
    }

    private (PegasusStep, PegasusLook)? Submit(PegasusFacts facts, TimeSpan at)
    {
        var s = Of(PegasusStep.Submit);
        if (!facts.CompleteAsk || !facts.Submits)
        {
            // Switched off under a countdown: it is over, and the pilot sends the report.
            if (s.State != State.Waiting) Stop(PegasusStep.Submit, null);
            return null;
        }
        if (!names.Proven(PegasusControl.Submit))
        {
            Stop(PegasusStep.Submit, Unknown(PegasusStep.Submit));
            return null;
        }
        if (facts.Look is not { } look) return null;
        var why = Unfit(facts) ?? NotYet(facts) ?? Unreached(look.Reach)
            // Only emptiness is read; a comment half written must not be sent.
            ?? (look.Control(PegasusControl.Submit) != ControlState.Missing && look.FieldEmpty != true && look.TextFields == 1 ? Comment : null)
            ?? (PegasusShapes.SummaryPage(look) && look.Window == _window ? null : NotAsKnown);
        if (why is not null)
        {
            Stop(PegasusStep.Submit, why);
            return null;
        }
        return Count(PegasusStep.Submit, look, facts, at);
    }

    private (PegasusStep, PegasusLook)? Count(PegasusStep step, PegasusLook look, PegasusFacts facts, TimeSpan at)
    {
        var s = Of(step);
        if (!facts.ScreenSeen)
        {
            // Nobody could stop it.
            s.State = State.Held;
            return null;
        }
        if (s.State != State.Counting)
        {
            (s.State, s.Round) = (State.Counting, ++_round);
            (_counted, _countedAt, _window) = (TimeSpan.Zero, at, look.Window);
            return null;
        }
        var passed = at - _countedAt;
        _counted += passed < PegasusRules.MaxStep ? passed : PegasusRules.MaxStep;
        _countedAt = at;
        return _counted < PegasusRules.Countdown ? null : Press(step, look, facts, at);
    }

    /// <summary>
    /// A press that is out is judged again on the facts of now, as it can't be undone. A guard that fails ends the step.
    /// </summary>
    public bool StillFits(PegasusStep step, PegasusFacts facts)
    {
        if (!Awaiting(step)) return false;
        var (fits, why) = step switch
        {
            PegasusStep.Continue => (facts is { Unmoved: true, SimGone: false, Log.Tracked: 0 } && (facts.RefreshAsk || facts.StartAsk),
                facts.SimGone ? CantTellSim : null),
            PegasusStep.Next => (facts is { StartAsk: true, Unmoved: true, Booked: true } && facts.Log.Tracked == _atPress!.Tracked, null),
            PegasusStep.Refresh => (facts is { RefreshAsk: true, Unmoved: true, SimGone: false, Log.Tracked: 0 },
                facts is { RefreshAsk: true, SimGone: true } ? CantTellSim : null),
            PegasusStep.Start => (facts is { StartAsk: true, Unmoved: true, Booked: true } && facts.Log.Tracked == _atPress!.Tracked
                    && ReadyToStart(facts),
                facts is { StartAsk: true, Unmoved: true } && !ReadyToStart(facts) ? CantTellSim : null),
            PegasusStep.Complete or PegasusStep.Submit => OnStandStillFits(step, facts),
            _ => throw new ArgumentOutOfRangeException(nameof(step)),
        };
        if (!fits) TakeBack(step, why, Back.ByGuard);
        return fits;
    }

    private static (bool, string?) OnStandStillFits(PegasusStep step, PegasusFacts facts)
    {
        if (!facts.CompleteAsk || (step == PegasusStep.Submit && !facts.Submits)) return (false, null);
        var why = Unfit(facts) ?? NotYet(facts);
        return (facts.OnStand && why is null, why);
    }

    private void TakeBack(PegasusStep step, string? why, Back by)
    {
        Of(step).Back = by;
        Stop(step, why);
    }

    public void Answered(PegasusStep step, PressAnswer answer, TimeSpan at)
    {
        var s = Of(step);
        if (!s.Out) return;
        (s.Out, s.PressedAt) = (false, at);
        if (answer.Result == PressResult.NotPressed)
        {
            s.Made = false;
            // A step already stopped keeps the words of what stopped it.
            Stop(step, answer.Why is "may" or "given up" ? TakenBack : NotAsKnown);
            if (step == PegasusStep.Submit) _holds = false;
            return;
        }
        // It was pressed after all. What a guard stopped goes on to what the press comes to; the pilot's stop stays.
        if (s.Back == Back.ByGuard) (s.State, s.Why) = (State.Pressed, null);
        else if (s.Back == Back.ByPilot)
            s.Why = step == PegasusStep.Submit ? ReportUnproven
                : answer.Result == PressResult.Pressed ? AlreadyPressed : MaybePressed;
    }

    /// <summary>The press could not be written down, so it is not made.</summary>
    public void NotRecorded(PegasusStep step)
    {
        (Of(step).Out, Of(step).Made) = (false, false);
        Stop(step, NotSaved);
        if (step == PegasusStep.Submit) _holds = false;
    }

    /// <summary>"Leave it to me" for the countdown the page showed, also while its press has not been made.</summary>
    public bool Leave(int round)
    {
        foreach (var step in Enum.GetValues<PegasusStep>())
        {
            var s = Of(step);
            // Open: the countdown may have been cut in the same moment, and would start again.
            if (round == 0 || s.Round != round || !(s.Open || Awaiting(step))) continue;
            // A Submit that is out keeps its hold until the answer says it was not made.
            TakeBack(step, Left, s.Out ? Back.ByPilot : Back.No);
            return true;
        }
        return false;
    }

    /// <summary>That step's ask was answered by the pilot.</summary>
    public void Stop(PegasusStep step)
    {
        Stop(step, null);
        // The ask is answered: nothing more is said on it.
        (Of(step).Why, Of(step).Back) = (null, Back.No);
        if (step == PegasusStep.Submit) _holds = false;
    }

    /// <summary>
    /// An interrupted flight or the sim gone: the countdown is over, made or not. Other steps go on. For a flight that has
    /// not moved a countdown starts again in full instead, and a press that is out is judged by <see cref="StillFits"/>.
    /// </summary>
    public void StopCountdown(bool unflown = false)
    {
        if (unflown)
        {
            Again(Prepares);
            return;
        }
        foreach (var step in Enum.GetValues<PegasusStep>())
            if (Of(step).State == State.Counting) Stop(step, CantTellSim);
            else if (Awaiting(step)) TakeBack(step, CantTellSim, Back.ByGuard);
    }
}
