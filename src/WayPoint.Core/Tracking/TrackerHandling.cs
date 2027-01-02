using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Tracking;

public enum PressResult { Pressed, NotPressed, CantTell }

/// <param name="Why">A fixed word, never a text of the window.</param>
public sealed record PressAnswer(PressResult Result, string? Why = null);

/// <summary>What the tracker's log has said of the flight. The counts only rise.</summary>
/// <param name="Completed">A "Completed" line was read after the flight moved, and no tracking or phase line since.</param>
public sealed record TrackerLogFacts(bool Readable, bool Completed, int Tracked, int Sent, int StartsFailed);

/// <summary>Why a report is the pilot's to send although the aircraft is parked at the destination.</summary>
public enum ReportYours { LandingUnseen, TrackedBefore, SlewedDown, LeftElsewhere, LandedElsewhereFirst, Interrupted, Froze, TrackedLate, Slewed, TrackerGone }

/// <summary>One look at the world. A fact that could not be read is null and is never taken as "no".</summary>
/// <param name="AtDestination">Where the aircraft stands now; another may have been loaded since the flight ended.</param>
/// <param name="LogAtLook">The log's facts as applied before this look began.</param>
public sealed record TrackerFacts(
    bool Submits, bool Booked, bool? Running, bool? SimRunning, bool SimGone, bool Unmoved, bool OnStand,
    bool? AtOrigin, bool? AtDestination, bool? OnGround, bool? StoodStill, bool? EnginesOff, bool? BrakeSet,
    TrackerLogFacts Log, bool ScreenSeen, TrackerLook? Look, TrackerLogFacts? LogAtLook)
{
    /// <summary>The three asks that are open: a step acts only for an open one.</summary>
    public bool RefreshAsk { get; init; }
    public bool StartAsk { get; init; }
    public bool CompleteAsk { get; init; }

    /// <summary>The pilot is asked about the booking, or it is made again: no step on the way to the start goes on.</summary>
    public bool BookingAsked { get; init; }

    /// <summary>A start that a restored backup lost, or that another wayPoint made, would not surely show yet: the window is looked at a while longer before it is pressed.</summary>
    public bool StartMayBeOut { get; init; }

    /// <summary>By the flight's own recording. Nothing of the report is pressed unless this is true; null can't be told.</summary>
    public bool? EndedAsPlanned { get; init; }
    /// <summary>Why that can't be told, where it is known.</summary>
    public ReportYours? Yours { get; init; }
    /// <summary>The ask is closed or was never there, and the log has its line of a report, whoever sent it.</summary>
    public bool ReportSent { get; init; }
    /// <summary>Parked, and not finished: the report is the pilot's, and the window is only looked at for what becomes of it.</summary>
    public bool ParkedElsewhere { get; init; }

    /// <summary>The start is of before wayPoint was closed: whether the tracker still records this flight is looked at anew.</summary>
    public bool LooksAgain { get; init; }
    /// <summary>The log has said since then that a flight is tracked. It does not say which.</summary>
    public bool LogTracks { get; init; }

    /// <summary>A window may come up beside the sim: the aircraft is known to stand off every runway, or MSFS is not flying yet.</summary>
    public bool MayShow { get; init; }

    /// <summary>The start of the flight's programs still brings the tracker, or asks about it.</summary>
    public bool ComesWithApps { get; init; }
    /// <summary>The pilot went on without the tracker, whatever its log said later.</summary>
    public bool LeftOut { get; init; }
}

/// <summary>What the tracker is seen to do with a flight started in it before wayPoint was closed.</summary>
public enum StillTracks { CantTell, Yes, Nothing, OtherFlight, Asks, NotRunning }

/// <summary>What is said on the tracker's asks while the setting is on.</summary>
/// <param name="HoldsReport">wayPoint's own Submit is under way or unproven: the log's line alone closes nothing.</param>
public sealed record TrackerWords(bool On, bool HoldsReport)
{
    /// <summary>What each ask says instead of its own words; null leaves those.</summary>
    public TrackerOwnWords? Refresh { get; init; }
    public TrackerOwnWords? Start { get; init; }
    public TrackerOwnWords? Complete { get; init; }

    /// <summary>Of the look after a restart; null when none is taken.</summary>
    public StillTracks? Still { get; init; }
    /// <summary>Said on the page once that look has not told for a while.</summary>
    public string? Unsure { get; init; }

    public TrackerOwnWords? Of(AskId id) => AskIds.TrackerAsk(id) switch
    {
        TrackerStep.Refresh => Refresh, TrackerStep.Start => Start, TrackerStep.Complete => Complete, _ => null,
    };

    /// <summary>Where the step of each ask stands; null before the first look.</summary>
    public TrackerStands? RefreshStands { get; init; }
    public TrackerStands? StartStands { get; init; }
    public TrackerStands? CompleteStands { get; init; }

    public TrackerStands? StandsAt(AskId id) => AskIds.TrackerAsk(id) switch
    {
        TrackerStep.Refresh => RefreshStands, TrackerStep.Start => StartStands, TrackerStep.Complete => CompleteStands, _ => null,
    };
}

/// <param name="Longest">How long a press is waited on; null where nothing is waited for, and for the countdown, which says its seconds itself.</param>
public sealed record TrackerStands(TrackerHandling.State At, TimeSpan? Longest)
{
    public bool NotRunning { get; init; }
}

/// <param name="Title">Null leaves the ask's own.</param>
/// <param name="Line">Empty where the title says all.</param>
/// <param name="LeftTo">Never left out: it decides whether the pilot is told.</param>
public sealed record TrackerOwnWords(string? Title, string Line, LeftTo LeftTo)
{
    /// <summary>It ends without the pilot: there is nothing to press.</summary>
    public bool Works { get; init; }
    /// <summary>A press may be made already, or another flight is loaded: nothing else may be said over it.</summary>
    public bool LookFirst { get; init; }
    /// <summary>The tracker runs with its window hidden: the ask offers to open it. wayPoint could not show it, or may not.</summary>
    public bool Hidden { get; init; }
    /// <summary>The wait for the tracker to run is over, and it does not run.</summary>
    public bool NotRunning { get; init; }
}

/// <summary>Only while counting down.</summary>
/// <param name="Step">continue, refresh, next, start, forward, complete or submit.</param>
public sealed record TrackerCountdownView(string FlightId, string Step, int Round, int SecondsLeft);

/// <summary>
/// Decides when wayPoint presses one of the tracker's known buttons for one flight, each at most once. Before the flight moves
/// a window in doubt is waited out; on stand it ends the step. Single-threaded, with no clock and no IO of its own.
/// </summary>
/// <param name="name">What sentences call the tracker.</param>
/// <param name="known">The steps whose button the plugin has declared. Another is the pilot's to press.</param>
/// <param name="afterRestart">
/// The flight was finished before this run: the tracker is only looked at until the pilot presses "Send it", and pressed only
/// while its window names this flight.
/// </param>
public sealed class TrackerHandling(string flightId, string name, IReadOnlySet<TrackerStep> known, Func<TrackerStep, bool> pressed, bool afterRestart = false)
{
    public enum State { Waiting, Held, Counting, Pressed, Done, Stopped }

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
        /// <summary>The press was answered as made.</summary>
        public bool Known;
        /// <summary>Who stopped the step while its press was out.</summary>
        public Back Back;
        public int Round;
        public bool Open => State is State.Waiting or State.Held or State.Counting;
    }

    // For the log only: fixed words, never a text of the window.
    private const string NotAsKnown = "page not known";
    private const string Asks = "question or second window";
    private const string StepOver = "the button of this page is the pilot's to press";
    private const string Disabled = "button disabled";
    private const string Changed = "the window changed";
    private const string CantTellSim = "wayPoint doesn't know the sim's state, or it doesn't allow a press";
    private const string EndedElsewhere = "the flight did not end at its planned airport";
    private const string NotAsPlanned = "the report is the pilot's to send";
    private const string EndUnknown = "wayPoint doesn't know where the flight ended";
    private const string NoBrake = "parking brake not seen set";
    private const string NotCompleted = "the log doesn't say completed";
    private const string NotTold = "wayPoint doesn't know if the booking is this flight's";
    private const string Comment = "a comment in the report";
    private const string Left = "the pilot took over";
    private const string NotSaved = "the flight can't be saved";
    private const string ReportUnproven = "the report is not proven sent";
    private const string ClosedSince = "pressed before wayPoint was closed";
    private const string NothingOpened = "no booking opened after refresh";
    private const string TakenBack = "press taken back";
    private const string Differs = "another flight's booking";
    private readonly string NoSim = $"{name} hasn't found the sim";

    /// <summary>Its line begins so where the pilot is waited for, while its state says no more than that it waits.</summary>
    internal const string Needs = "wayPoint needs you: ";
    private readonly string UnknownPage = $"wayPoint doesn't know this page of {name}. ";
    private readonly string AsksLine = $"{name} asks you something. Answer it there: wayPoint presses nothing until then.";
    private readonly string HiddenLine = $"{name} is running, but its window is hidden.";
    private const string NoWindow = "no open window";

    internal static readonly TrackerStep[] Prepares = [TrackerStep.Continue, TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start, TrackerStep.Forward];

    /// <summary>The most extra pages one flight's start may pass, one press each.</summary>
    public const int MaxForwards = 3;
    private int _forwards;
    /// <summary>The shape of the page the last forward press was made on.</summary>
    private string? _forwardShape;
    /// <summary>Every page shape a forward press was made on this flight: none is pressed twice.</summary>
    private readonly HashSet<string> _forwardShapes = [];
    /// <summary>The page shape the forward countdown under way began on.</summary>
    private string? _forwardCounted;

    private readonly Outcome[] _steps = Enumerable.Range(0, Enum.GetValues<TrackerStep>().Length).Select(_ => new Outcome()).ToArray();
    /// <summary>From when nothing could be gone on with; a press ends it, a countdown alone does not.</summary>
    private TimeSpan? _waitSince;
    private TimeSpan _at;
    /// <summary>From when the tracker was waited for to run, or was started by the pilot's press.</summary>
    private TimeSpan? _awaySince;
    private TimeSpan? _startedAt;
    /// <summary>The pilot starts the flight there: its program is not asked for again.</summary>
    private bool _pilotStarts;
    private string? _why;
    private int _round;
    private TimeSpan _counted;
    private TimeSpan _countedAt;
    private TimeSpan? _lastLook;
    private TimeSpan? _standAt;
    /// <summary>The window of the countdown under way, then of the press.</summary>
    private string? _window;
    /// <summary>The log's counts at the latest press.</summary>
    private TrackerLogFacts? _atPress;
    private TrackerFacts? _facts;
    private bool _holds;
    /// <summary>wayPoint's own Submit is not proven yet: the line alone answers nothing.</summary>
    public bool HoldsReport => _holds;
    /// <summary>The pilot has not pressed "Send it" yet, for a flight finished before this run.</summary>
    private bool AwaitsSend => afterRestart && !_sendPressed;
    private bool _sendPressed;
    /// <summary>It flies again: how it ends is seen after all.</summary>
    public void GoesOn() => afterRestart = false;

    private Outcome Of(TrackerStep step) => _steps[(int)step];

    /// <summary>What the looks after a restart came to.</summary>
    public StillTracks Still { get; private set; }
    private StillTracks _seenStill;
    private TimeSpan? _unsureSince;

    /// <summary>The window showed this flight under way. Once it is cancelled there, only the pilot starts it again.</summary>
    private bool _runs;
    public bool Runs => _runs;

    /// <summary>A readable open look showed the open flight with this flight's line.</summary>
    public bool BookingShows { get; private set; }

    /// <summary>wayPoint's start is counted down or pressed.</summary>
    internal bool Starts => Of(TrackerStep.Start).State is State.Counting or State.Pressed;
    /// <summary>wayPoint refreshed, its wait is over, and the open window still lists no booking.</summary>
    internal bool RefreshedEmpty => Of(TrackerStep.Refresh) is { Made: true, State: State.Stopped } && _facts?.Look is { SignedOut: false } look && NothingLeft(look);

    /// <summary>wayPoint's own Submit, proven by the log's line and then "No Flight".</summary>
    public bool ReportProven => ProvenLog is not null;

    /// <summary>The log's counts when the report was proven: a later line undoes what closing may take from it.</summary>
    public TrackerLogFacts? ProvenLog { get; private set; }

    public string FlightId => flightId;

    /// <summary>The last look taken, for the log's shape line; null before the first.</summary>
    public TrackerLook? LastLook => _facts?.Look;

    /// <summary>What held or ended a step at the last turn, in fixed words for the log.</summary>
    public string? Why => _why;

    public bool IsDone(TrackerStep step) => Of(step).State == State.Done;

    /// <summary>The step ended with a press that was made, or may have been, and nothing says what came of it.</summary>
    public bool MayBeMade(TrackerStep step) => Of(step) is { State: State.Stopped, Made: true };

    /// <summary>Submit is pressed, and its time to show in the log and the window is not over.</summary>
    public bool Sends => Of(TrackerStep.Submit).State == State.Pressed;

    /// <summary>Complete or Submit is under way: its countdown, its press or the look that follows. Each has a limit of its own.</summary>
    public bool SendsReport => new[] { TrackerStep.Complete, TrackerStep.Submit }.Any(s => Of(s).State is State.Counting or State.Pressed);

    /// <summary>A press was made and what came of it is still to show. Bounded by itself, as no look comes while the tracker is switched off.</summary>
    public bool AwaitsResult(TimeSpan at) => _steps.Any(s => s.State == State.Pressed && at - s.PressedAt < TrackerRules.TrackingWait);

    public bool Awaiting(TrackerStep step) => Of(step) is { State: State.Pressed, Out: true };

    public TrackerCountdownView? View
    {
        get
        {
            foreach (var step in Enum.GetValues<TrackerStep>())
                if (Of(step) is { State: State.Counting } counting)
                    return new(flightId, step.ToString().ToLowerInvariant(), counting.Round,
                        (int)Math.Ceiling((TrackerRules.Countdown - _counted).TotalSeconds));
            return null;
        }
    }

    /// <summary>The step whose press needs the hidden window now: it is brought back before the next look. Null after every look that asks for nothing.</summary>
    public TrackerStep? Shows { get; private set; }
    private int _decided;
    /// <summary>What the window was brought back for: the step, and how many presses were decided before. Once for each.</summary>
    private readonly HashSet<(TrackerStep Step, int Decided)> _shown = [];
    /// <summary>When the window was last seen hidden with only Submit left.</summary>
    private TimeSpan? _reportHidden;

    private bool Tried(TrackerStep step) => _shown.Contains((step, _decided));

    private static bool Hides(TrackerFacts f) => f.Look is { Reach: WindowReach.TrayOnly };

    /// <summary>Asks once for the window. False when that was done for this press already, or may not be now.</summary>
    private bool Show(TrackerStep step, TrackerFacts f)
    {
        if (!f.MayShow || !f.ScreenSeen || !_shown.Add((step, _decided))) return false;
        // The next look is due at once: whatever follows is judged on that one.
        (Shows, _lastLook) = (step, null);
        return true;
    }

    /// <summary>The press before the flight that is wayPoint's and comes next, as far as that is known without the window; null when it is the pilot's.</summary>
    private TrackerStep? NextPress(TrackerFacts f)
    {
        bool Ours(TrackerStep s) => known.Contains(s) && Of(s).Open && Asked(s, f);
        if (!f.Booked || f.BookingAsked || f.LooksAgain || !f.Unmoved || _runs || Of(TrackerStep.Start).Made) return null;
        if (Ours(TrackerStep.Refresh)) return TrackerStep.Refresh;
        // A refresh that ended with the pilot: nothing goes on before they have opened the booking.
        if (Ours(TrackerStep.Next)) return f.RefreshAsk && Of(TrackerStep.Refresh).State == State.Stopped ? null : TrackerStep.Next;
        return Ours(TrackerStep.Start) && Of(TrackerStep.Next).State == State.Done ? TrackerStep.Start : null;
    }

    /// <summary>Only Start Flight is left, and the sim is not ready for it: the window is not needed yet.</summary>
    private bool SimFirst(TrackerFacts f) => Hides(f) && !Tried(TrackerStep.Start) && NextPress(f) == TrackerStep.Start && !ReadyToStart(f);

    /// <summary>The press on stand that is wayPoint's and could be made now, but for the window; null without one.</summary>
    private TrackerStep? StandPress(TrackerFacts f)
    {
        if (f is not { OnStand: true, CompleteAsk: true, LeftOut: false } || AwaitsSend || Unfit(f) is not null || NotYet(f) is not null) return null;
        var step = Of(TrackerStep.Complete).State == State.Done ? TrackerStep.Submit : TrackerStep.Complete;
        return Of(step).Open && known.Contains(step) && (step == TrackerStep.Complete || f.Submits) ? step : null;
    }

    private TrackerOwnWords HiddenWords(bool goesOn, string? title = null) => Shows is { } step
        ? new(null, $"Waiting for {name}'s window to open. Then wayPoint {ActOf(step)}.", LeftTo.WayPoint) { Works = true }
        : new(title, goesOn ? $"{HiddenLine} Once it is open, wayPoint goes on by itself." : HiddenLine, LeftTo.Pilot) { Hidden = true };

    private string ActOf(TrackerStep step) => step switch
    {
        TrackerStep.Refresh => $"refreshes {name}", TrackerStep.Complete => $"completes the flight in {name}", TrackerStep.Submit => "sends your report",
        _ => $"starts the flight in {name}",
    };

    /// <summary>The window was hidden until just now: its page may still be on its way.</summary>
    private bool ReportComes(TimeSpan at) => Of(TrackerStep.Submit).State is State.Waiting or State.Held && at - _reportHidden < TrackerRules.StandWait;

    private bool WaitsToRun(TrackerFacts f) => !_pilotStarts && f.Booked && (f.Running == false || f.Look?.Reach == WindowReach.NotRunning)
        && (f.LooksAgain ? f.StartAsk && Still == StillTracks.NotRunning
            : f is { ComesWithApps: false, Unmoved: true, SimGone: false, Log.Tracked: 0 } && !_runs && Prepares.All(s => Of(s).State != State.Pressed) && Prepares.Any(s => Of(s).Open && Asked(s, f)));

    private bool NotRunning => _facts is { } f && WaitsToRun(f) && _at - _awaySince >= TrackerRules.RunWait;

    private void WaitToRun(TrackerFacts facts, TimeSpan at)
    {
        if (WaitsToRun(facts)) _awaySince ??= at;
        // One look that could not tell ends no wait, and lets no second start through.
        else if (facts.Running is not null) (_awaySince, _startedAt) = (null, null);
    }

    /// <summary>The pilot's press is about to start the tracker. False while an earlier press may still be bringing it.</summary>
    public bool MayStartProgram()
    {
        if (_startedAt is { } before && _at - before < TrackerRules.RunWait) return false;
        if (_awaySince is not null) _awaySince = _startedAt = _at;
        return true;
    }

    /// <summary>That start failed: the question is back at once.</summary>
    public void ProgramNotStarted()
    {
        if (_startedAt is not null) (_awaySince, _startedAt) = (_at - TrackerRules.RunWait, null);
    }

    /// <summary>"Start the flight myself", while the tracker does not run: wayPoint presses nothing more on the way there.</summary>
    public bool PilotStarts()
    {
        if (!NotRunning) return false;
        _pilotStarts = true;
        StopAll(Prepares.Where(step => Of(step).Open), Left);
        return true;
    }

    public TrackerWords Words
    {
        get
        {
            var refreshes = _facts is { RefreshAsk: true } && Of(TrackerStep.Refresh).State != State.Done;
            var (refresh, start) = (refreshes ? PrepareWords(TrackerStep.Refresh, true) : null, PrepareWords(TrackerStep.Start, !refreshes));
            return new(true, _holds)
            {
                Refresh = refresh, Start = start, Complete = CompleteWords(),
                RefreshStands = Stands(TrackerStep.Refresh, refreshes) is { } first ? first with { NotRunning = refresh is { NotRunning: true } } : null,
                StartStands = Stands(TrackerStep.Start, !refreshes) is { } then ? then with { NotRunning = start is { NotRunning: true } } : null,
                // The report is sent by two presses: once the first is through, the ask stands where the second does.
                CompleteStands = Stands(Of(TrackerStep.Complete).State == State.Done ? TrackerStep.Submit : TrackerStep.Complete, false),
                Still = _facts is { LooksAgain: true } ? Still : null,
                Unsure = Still == StillTracks.CantTell && _at - _unsureSince >= TrackerRules.WindowWait
                    ? Of(TrackerStep.Start).Made ? MayBeStarted : LookThere : null,
            };
        }
    }

    /// <summary>Where a step stands. A press on the way to it, for the first open ask, stands for it while wayPoint is at that one.</summary>
    private TrackerStands? Stands(TrackerStep step, bool first)
    {
        if (_facts is null) return null;
        // One that is held counts only while its page still shows: the pilot may have gone on from there.
        bool Acts(TrackerStep s) => Of(s).State is State.Counting or State.Pressed || (Of(s).State == State.Held && _facts.Look?.Step == s);
        if (first && !Acts(step))
            foreach (var on in (TrackerStep[])[TrackerStep.Continue, TrackerStep.Next, TrackerStep.Forward])
                if (Acts(on)) step = on;
        var at = Of(step).State;
        return new(at, at != State.Pressed ? null : step switch
        {
            TrackerStep.Refresh => TrackerRules.FlightViewWait,
            TrackerStep.Next => TrackerRules.BookingWait,
            TrackerStep.Start => TrackerRules.TrackingWait,
            TrackerStep.Complete => TrackerRules.SummaryWait,
            TrackerStep.Submit => TrackerRules.SendWait,
            _ => TrackerRules.WindowWait,
        });
    }

    private TrackerOwnWords? StillWords()
    {
        var made = Of(TrackerStep.Start).Made;
        return Still switch
        {
            StillTracks.Nothing => made ? new(null, NoTracking, LeftTo.Pilot) { LookFirst = true } : new(null, $"{Needs}start the flight in {name}.", LeftTo.Pilot),
            StillTracks.OtherFlight => new(null, OtherFlight + LoadIt, LeftTo.Pilot) { LookFirst = true },
            StillTracks.Asks => new(null, AsksLine, LeftTo.Pilot),
            // wayPoint may have started the flight before, so it does nothing more here.
            StillTracks.NotRunning when NotRunning => DoesNotRun,
            StillTracks.NotRunning when _pilotStarts => made ? new(null, MayBeStarted, LeftTo.Pilot) { LookFirst = true } : new(null, $"{Needs}start the flight in {name}.", LeftTo.Pilot),
            StillTracks.NotRunning => new(null, $"Waiting for {name} to run.", LeftTo.Pilot),
            _ => new(null, made ? MayBeStarted : LookThere, LeftTo.Pilot) { LookFirst = true },
        };
    }

    /// <param name="first">The first open ask: only that one speaks of the page that shows.</param>
    private TrackerOwnWords? PrepareWords(TrackerStep step, bool first)
    {
        if (_facts is { Booked: true, LooksAgain: true }) return StillWords();
        if (_facts is not { Booked: true, Log.Tracked: 0 } f || !Asked(step, f)) return null;
        // Before all else, and on both asks: nothing may send the pilot to a second start.
        if (LookFirst(f) is { } warns) return new(null, warns, LeftTo.Pilot) { LookFirst = true };
        if (!f.Unmoved || _runs) return null;
        if (first && f.Look is { AsksPilot: true }) return new(null, AsksLine, LeftTo.Pilot);
        if (NotRunning && !Over(step)) return DoesNotRun;
        var refresh = step == TrackerStep.Refresh;
        var title = refresh ? $"wayPoint refreshes {name}" : $"wayPoint starts the flight in {name}";
        var needs = PressedNote(Prepares) is null ? NeedsYou(first ? step : TrackerStep.Refresh, f) : null;
        if (first && PressedNote(Prepares) is { } at) return new(title, at, LeftTo.WayPoint) { Works = true };
        // Said at once: nothing can be pressed in a window that is hidden.
        if (first && Hides(f) && !SimFirst(f)) return HiddenWords(NextPress(f) is not null);
        if (first && needs is not null) return new(null, needs, LeftTo.Pilot);
        if (Over(step)) return null;
        var (wait, byItself) = Waits(step, f);
        if (wait is null && !refresh && WaitsForSim(f))
            return new(title, $"Waiting for {name} to find the sim. Then wayPoint starts the flight in {name}.", LeftTo.WayPoint) { Works = !Overdue };
        byItself &= needs is null;
        return new(title, (wait is not null ? $"{wait} Then wayPoint {(refresh ? "refreshes" : "starts the flight in")} {name}."
            : refresh || BookingShows ? ""
            : $"wayPoint starts the flight in {name} once your booking shows there."), LeftTo.WayPoint) { Works = byItself };
    }

    private bool Over(TrackerStep step) => Of(step).State is State.Done or State.Stopped;

    private bool Overdue => _at - _waitSince >= TrackerRules.WindowWait;

    /// <summary>This flight's booking page stands, and only its disabled button is waited for.</summary>
    private bool WaitsForSim(TrackerFacts f) => BookingShows && f.Look is { Booking: FlightMatch.Same, Step: TrackerStep.Start } look
        && look.Button(TrackerStep.Start) == ControlState.Disabled;

    private readonly TrackerOwnWords DoesNotRun = new(null, $"{name} is not running.", LeftTo.Pilot) { NotRunning = true };

    private readonly string OtherFlight = $"{name} has another flight loaded, not this one. wayPoint presses nothing there.";

    /// <summary>
    /// What to do about another flight before this one moved. After a start that may be made nothing sends the pilot to a second one.
    /// That wayPoint goes on is said only while Next and Start Flight are both still its own: else the start is the pilot's to finish.
    /// </summary>
    private string LoadIt => Of(TrackerStep.Start).Made ? ""
        : StillOurs(TrackerStep.Next) && StillOurs(TrackerStep.Start) ? $" Load this flight in {name}: wayPoint goes on by itself." : $" Load this flight in {name}.";

    /// <summary>Not pressed yet, and nothing but another flight's booking stopped it.</summary>
    private bool StillOurs(TrackerStep step) => known.Contains(step) && Of(step) is { Made: false } s && (s.Open || s is { State: State.Stopped, Why: Differs });

    /// <summary>A flight is open, the page it is started from or another.</summary>
    internal static bool FlightShown(TrackerLook look) => look is { Reach: WindowReach.Open, Page: TrackerPage.Opened or TrackerPage.Start };

    /// <summary>No flight is open and there is none to open: the last report is gone.</summary>
    internal static bool NothingLeft(TrackerLook look) => look is { Reach: WindowReach.Open, Question: false, NoFlight: true, NoneListed: true };

    /// <summary>A flight is open with this flight's line.</summary>
    private static bool ThisFlightShows(TrackerLook? look) => look is { } l && FlightShown(l) && l.Line == FlightMatch.Same
        && l.Booking != FlightMatch.Differs;

    private static bool OtherBooking(TrackerLook? look) => look is { Line: FlightMatch.Differs } or { Booking: FlightMatch.Differs };

    /// <summary>What has to be looked at before anything is pressed: another flight's booking, or a start that may be made.</summary>
    private string? LookFirst(TrackerFacts f)
    {
        // Not final: once this flight shows again, what it stopped goes on.
        if (f.Unmoved && (OtherBooking(f.Look) || (Prepares.Any(s => Of(s).Why == Differs) && !ThisFlightShows(f.Look))))
            return OtherFlight + LoadIt;
        var start = Of(TrackerStep.Start);
        // Once the flight moved the tracking should have been there.
        if (!start.Made || (f.Unmoved && start.State != State.Stopped)) return null;
        return start.Known ? NoTracking : MayBeStarted;
    }

    private readonly string NoTracking = $"wayPoint pressed Start Flight but sees no tracking. Look in {name} first.";
    private readonly string LookThere = $"Look in {name} first. It may already be tracking.";
    private readonly string MayBeStarted = $"The flight may already be started. Look in {name} first.";

    /// <summary>The one thing the pilot has to do before the flight moves; null while wayPoint goes on by itself.</summary>
    private string? NeedsYou(TrackerStep step, TrackerFacts f)
    {
        if (Prepares.Any(s => Of(s).State == State.Counting)) return null;
        var page = f.Look?.Step;
        if (page is { } held && Of(held).State == State.Held) return HeldWords(held);
        if (!Over(step) && !(page is { } its && Over(its)) && !(Overdue && !WaitsForSim(f))) return null;
        var refresh = Of(TrackerStep.Refresh);
        // A flight view whose page is not known: the booking is open, so nothing is said of refreshing.
        if (page is null && f.Look is { } shown && FlightShown(shown))
            return shown.Page == TrackerPage.Start ? UnknownPage + "Press Start Flight there." : UnknownPage + "Press Next, then Start Flight there.";
        return Needs + (f.Look switch
        {
            { Reach: WindowReach.TrayOnly } => $"open {name}'s window.",
            // wayPoint's refresh did not open it, or it is not known as this flight's: an empty list has nothing to open.
            { Reach: WindowReach.Open, Page: TrackerPage.Flights, NoneListed: false, Question: false } when page is null || refresh.Made || refresh.State == State.Done
                => $"open this flight's booking in {name}.",
            { SignedOut: true } l when page is null && l.Button(TrackerStep.Continue) == ControlState.Missing
                => $"sign in to {name} (this signs out your other PCs).",
            _ => page switch
            {
                TrackerStep.Next => $"press Next, then Start Flight in {name}.",
                { } at => $"press {ButtonOf(at)} in {name}.",
                null => step == TrackerStep.Refresh ? $"refresh {name} so your booking shows." : $"start the flight in {name}.",
            },
        });
    }

    /// <summary>What is said on stand, where the pilot must not press what may be pressed already.</summary>
    private TrackerOwnWords? CompleteWords()
    {
        if (_facts is not { OnStand: true } f) return null;
        var (complete, submit) = (Of(TrackerStep.Complete), Of(TrackerStep.Submit));
        if (submit is { State: State.Stopped, Made: true })
            return Sent;
        if (f.Look is { AsksPilot: true }) return new(null, AsksLine, LeftTo.Pilot);
        if (PressedNote([TrackerStep.Complete, TrackerStep.Submit]) is { } at) return new(null, at, LeftTo.WayPoint) { Works = true };
        if (AwaitsSend && complete.Open)
            return f.Look is { Line: FlightMatch.Differs } ? new(null, OtherFlight, LeftTo.Pilot) { LookFirst = true }
                : ShowsThisFlight ? new(null, HeldFor(f) ?? PressComplete, LeftTo.Pilot) : Sent;
        if ((!complete.Made || complete.State == State.Done) && f.Look is not { Line: FlightMatch.Differs } && HeldFor(f) is { } held)
            return ReportMayBeSent ? Sent : new(null, held, LeftTo.Pilot);
        // The pilot opened the summary.
        if (complete is { State: State.Waiting or State.Held or State.Stopped, Made: false } && f.Look is { ReportOpen: true })
            return new(null, PressSubmit, LeftTo.Pilot);
        if (complete.State == State.Held) return new(null, HeldWords(TrackerStep.Complete), LeftTo.Pilot);
        if (!complete.Made && (complete.Why == Differs || (complete.State != State.Done && f.Look is { Line: FlightMatch.Differs })))
            return new(null, OtherFlight, LeftTo.Pilot) { LookFirst = true };
        if (complete is { State: State.Stopped, Made: false }) return new(null, PressComplete, LeftTo.Pilot);
        if (Hides(f) && StandPress(f) is { } hidden)
            return Shows is null && !Tried(hidden) && !f.ScreenSeen ? new(null, HeldWords(hidden), LeftTo.Pilot) : HiddenWords(true, "Report not sent yet");
        if (complete.State == State.Done)
        {
            if (submit.State == State.Held) return new(null, HeldWords(TrackerStep.Submit), LeftTo.Pilot);
            if (f.Submits && ReportComes(_at)) return new(null, $"Waiting for {name}'s report page. Then wayPoint sends your report.", LeftTo.WayPoint) { Works = true };
            // Only while the summary was last seen open, and wayPoint does not send it.
            if (f.Look is { ReportOpen: true } && (!f.Submits || submit.State == State.Stopped))
                return new(null, submit.Why == Comment ? $"{Needs}finish your comment, then press Submit in {name}." : PressSubmit, LeftTo.Pilot);
        }
        // Submit is not wayPoint's, and the summary does not show: nothing comes of waiting.
        return complete.State == State.Stopped || submit.State == State.Stopped || (complete.State == State.Done && !f.Submits)
            ? complete.State == State.Done ? new("Report not confirmed", complete.Made ? CompletePressed : Completed, LeftTo.Pilot) : new("Flight end not confirmed", complete.Known ? CompletePressed : MayBeCompleted, LeftTo.Pilot) : null;
    }

    /// <summary>The ask's own title tells the pilot to complete the flight, which is wrong over a report that may be out.</summary>
    private readonly TrackerOwnWords Sent = new("Report not confirmed", $"Your report may already be sent. Look in {name} before you press anything.", LeftTo.Pilot);
    private readonly string CompletePressed = $"wayPoint pressed Complete Flight in {name}. Look there before you press anything.";
    private readonly string Completed = $"The flight is completed in {name}. Look there before you press anything.";
    private readonly string MayBeCompleted = $"The flight may already be completed in {name}. Look there before you press anything.";
    private readonly string PressComplete = $"{Needs}press Complete Flight, then Submit in {name}.";
    private readonly string PressSubmit = $"{Needs}press Submit in {name}.";
    private readonly string LandedElsewhere = $"This flight did not end at its planned airport, so wayPoint sends no report. Finish it in {name} yourself.";
    private readonly string EndNotTold = $"Not known if you landed at your planned airport, so wayPoint sends no report. Finish it in {name} yourself.";

    private static readonly string FreezeLimit = $"{TrackerRules.FreezeLimit.TotalMinutes:0} min";

    private string? HeldFor(TrackerFacts f) => f.EndedAsPlanned switch
    {
        true => null,
        false => LandedElsewhere,
        null => f.Yours switch
        {
            ReportYours.LandingUnseen => $"wayPoint didn't see the landing, so it sends no report. Send it in {name} yourself.",
            ReportYours.TrackedBefore => $"{name} tracked before Dispatch, so wayPoint sends no report. Send it in {name} yourself.",
            ReportYours.SlewedDown => $"Slew was on at the touchdown, so wayPoint sends no report. Send it in {name} yourself.",
            ReportYours.Slewed => $"Slew was on after the take-off, so wayPoint sends no report. Send it in {name} yourself.",
            ReportYours.LeftElsewhere => $"This flight left from another airport than planned, so wayPoint sends no report. Send it in {name} yourself.",
            ReportYours.LandedElsewhereFirst => $"This flight landed elsewhere first, so wayPoint sends no report. Send it in {name} yourself.",
            ReportYours.Interrupted => $"The flight was interrupted in MSFS, so wayPoint sends no report. Send it in {name} yourself.",
            ReportYours.Froze => $"Nothing came from MSFS for over {FreezeLimit}, so wayPoint sends no report. Send it in {name} yourself.",
            ReportYours.TrackerGone => $"{name} was not running for a while, so wayPoint sends no report. Send it in {name} yourself.",
            ReportYours.TrackedLate => $"{name} started tracking after off blocks, so wayPoint sends no report. Send it in {name} yourself.",
            _ => EndNotTold,
        },
    };

    /// <param name="maybe">It stands beside "may already be sent": then it neither says that none was sent nor asks for one.</param>
    public string? ReportHeld(TrackerFacts now, bool maybe) => !now.OnStand ? null : !maybe ? HeldFor(now) : now.EndedAsPlanned switch
    {
        true => null,
        false => "wayPoint presses nothing, as this flight did not end at its planned airport.",
        null => now.Yours switch
        {
            ReportYours.LandingUnseen => "wayPoint presses nothing, as it didn't see the landing.",
            ReportYours.TrackedBefore => $"wayPoint presses nothing, as {name} tracked before Dispatch.",
            ReportYours.SlewedDown => "wayPoint presses nothing, as slew was on at the touchdown.",
            ReportYours.Slewed => "wayPoint presses nothing, as slew was on after the take-off.",
            ReportYours.LeftElsewhere => "wayPoint presses nothing, as this flight left from another airport than planned.",
            ReportYours.LandedElsewhereFirst => "wayPoint presses nothing, as this flight landed elsewhere first.",
            ReportYours.Interrupted => "wayPoint presses nothing, as the flight was interrupted in MSFS.",
            ReportYours.Froze => $"wayPoint presses nothing, as nothing came from MSFS for over {FreezeLimit}.",
            ReportYours.TrackerGone => $"wayPoint presses nothing, as {name} was not running for a while.",
            ReportYours.TrackedLate => $"wayPoint presses nothing, as {name} started tracking after off blocks.",
            _ => "wayPoint presses nothing, as it doesn't know if you landed at your planned airport.",
        },
    };

    /// <summary>The last look showed this flight's line in the tracker: its report is still there to be sent.</summary>
    public bool ShowsThisFlight => _facts?.Look is { Reach: WindowReach.Open, Line: FlightMatch.Same, NoFlight: false };

    /// <summary>Nothing says whether the report went through: a Submit without its proof, or a restart since.</summary>
    public bool ReportMayBeSent => Of(TrackerStep.Submit) is { State: State.Stopped, Made: true }
        || (afterRestart && !ShowsThisFlight && Of(TrackerStep.Complete).State is not (State.Pressed or State.Done));

    /// <summary>
    /// wayPoint still presses the report's buttons by its own rules, or would at once on "Send it". After a restart that is
    /// only so while every rule holds and the window names this flight.
    /// </summary>
    public bool MaySend(TrackerFacts now)
    {
        if (now is not { OnStand: true, CompleteAsk: true, Submits: true, EndedAsPlanned: true, LeftOut: false }) return false;
        if (!known.Contains(TrackerStep.Complete) || !known.Contains(TrackerStep.Submit)) return false;
        var (complete, submit) = (Of(TrackerStep.Complete), Of(TrackerStep.Submit));
        if (!AwaitsSend)
            return !OtherBooking(_facts?.Look) && !(submit.State == State.Stopped)
                && (complete.Open || complete.State is State.Pressed or State.Done);
        return complete.Open && submit.Open && Unfit(now) is null && NotYet(now) is null && ShowsThisFlight
            && _facts!.Look is { Completes: true } look && look.Button(TrackerStep.Complete) == ControlState.Enabled;
    }

    public (string? Stands, string? For) ReportGoes(TrackerFacts now)
    {
        if (SendsReport) return ("works", null);
        if (AwaitsSend || !MaySend(now)) return (null, null);
        if (CompleteWords() is { } words) return ("waits", words.Line);
        // The summary shows a moment after Complete.
        if (Of(TrackerStep.Complete).State == State.Done) return ("works", null);
        return ("waits", Waits(TrackerStep.Complete, _facts ?? now).Line ?? (now.BrakeSet != true ? "Waiting for your parking brake." : $"Waiting for {name}."));
    }

    /// <summary>"Send it". It presses nothing itself: the steps go on, each with its own guards and countdown.</summary>
    public bool Send(TrackerFacts now)
    {
        if (!MaySend(now)) return false;
        _sendPressed = true;
        return true;
    }

    private string HeldWords(TrackerStep step) => $"{Needs}open wayPoint, or press {ButtonOf(step)} in {name} yourself.";

    private static string ButtonOf(TrackerStep step) => step switch
    {
        TrackerStep.Refresh => "refresh", TrackerStep.Start => "Start Flight", TrackerStep.Complete => "Complete Flight",
        TrackerStep.Forward => "the page's one button", _ => step.ToString(),
    };

    /// <summary>What a press is waiting for, told from the facts of now, and whether that ends without the pilot.</summary>
    private (string? Line, bool ByItself) Waits(TrackerStep step, TrackerFacts f)
    {
        if (f.SimGone) return ("Waiting for MSFS to run.", true);
        // Nothing has been looked at yet.
        if (f is { Running: null, Look: null }) return (null, true);
        if (f.Running == false || f.Look?.Reach == WindowReach.NotRunning) return ($"Waiting for {name} to run.", false);
        if (f.Running is null || (Hides(f) && !SimFirst(f))) return ($"Waiting for {name}'s window to open.", true);
        if (step != TrackerStep.Start) return (null, true);
        if (f.SimRunning == false) return ("Waiting for the sim to be unpaused.", false);
        if (f.SimRunning is null) return ("Waiting for data from MSFS.", true);
        return f.StartMayBeOut || ReadyToStart(f) ? (null, true) : ("Waiting for the aircraft at its departure airport.", false);
    }

    /// <summary>What the one press that is made waits for; null without one.</summary>
    private string? PressedNote(TrackerStep[] steps) => steps.Where(s => Of(s).State == State.Pressed).Select(s => s switch
    {
        TrackerStep.Continue => $"wayPoint pressed Continue. Waiting for {name}'s main page.",
        TrackerStep.Next => "wayPoint pressed Next. Waiting for the booking page.",
        TrackerStep.Refresh => "wayPoint pressed refresh. Waiting for your booking to show.",
        TrackerStep.Start => $"wayPoint pressed Start Flight. Waiting for {name} to start tracking.",
        TrackerStep.Forward => "wayPoint pressed the one button of an extra page. Waiting for the next page.",
        _ => $"Waiting for {name} to finish the flight.",
    }).FirstOrDefault();

    /// <summary>Whether a look is due. False ends the turn with no process, log or window call.</summary>
    public bool Wants(TrackerFacts facts, TimeSpan at)
    {
        // The words follow the facts also when no look is due.
        _at = at;
        if (!facts.ParkedElsewhere) (LeftUnsent, _goneSince) = (false, null);
        _facts = facts with { Look = _facts?.Look, Running = _facts?.Running, ScreenSeen = _facts?.ScreenSeen ?? false };
        WaitToRun(_facts, at);
        // A start of before a restart: once the flight moved no turn comes that would mark it.
        if (!facts.Unmoved || facts.LooksAgain) Recorded(TrackerStep.Start);
        var busy = _steps.Any(s => s.State is State.Counting or State.Pressed);
        if (!busy && !LeftToDo(facts))
        {
            // What is asked for later starts with the whole wait.
            _waitSince = null;
            return false;
        }
        var every = busy || (facts.OnStand && !AwaitsSend && Of(TrackerStep.Complete).State != State.Stopped && !Late(facts)) ? TrackerRules.LiveEvery : TrackerRules.QuietEvery;
        if (_lastLook is { } last && at - last < every - TimeSpan.FromMilliseconds(500)) return false;
        _lastLook = at;
        return true;
    }

    private bool LeftToDo(TrackerFacts facts)
    {
        if (facts.LooksAgain) return facts.Booked;
        if (AwaitsProof(facts)) return true;
        if (facts.ParkedElsewhere) return !facts.ReportSent;
        if (facts.OnStand)
            // A Complete that is the pilot's is looked at too: the words follow the summary he opens.
            return facts.CompleteAsk && (Of(TrackerStep.Complete).Open
                || (Of(TrackerStep.Complete) is { State: State.Stopped, Made: false } && Of(TrackerStep.Submit).Open)
                || (Of(TrackerStep.Complete).State == State.Done && Of(TrackerStep.Submit).Open && facts.Submits));
        if (!facts.Unmoved || !facts.Booked || facts.BookingAsked || facts.Log.Tracked > 0) return false;
        // Read while either ask is open, whatever became of the step: the pilot's own refresh shows the booking.
        return (facts.RefreshAsk && Of(TrackerStep.Refresh).State != State.Done)
            || (facts.StartAsk && Of(TrackerStep.Start).State != State.Done);
    }

    /// <summary>The log had its line: the window is looked at for what proves that the report went through.</summary>
    private bool AwaitsProof(TrackerFacts facts) => facts is { OnStand: true } or { ParkedElsewhere: true } && LineCame(facts) && !Sends && ProvenLog is null
        && (_shownIn is not null || (!_lookedBefore && !Late(facts)));

    private bool LineCame(TrackerFacts facts) => facts.ReportSent || (Of(TrackerStep.Submit).Made && facts.Log.Sent > _atPress?.Sent);

    /// <summary>The time in which the window lets the flight go after the line is over.</summary>
    private bool Late(TrackerFacts facts) => facts.Log.Sent == _sentLines && _at - _sentSince >= TrackerRules.SendWait;

    /// <summary>After that time the window still showed the flight, or did not; null when it was not seen since.</summary>
    public bool? StillThere { get; private set; }

    /// <summary>The window that showed this flight on stand, before its report was sent.</summary>
    private string? _shownIn;
    /// <summary>Since when the newest line of a report is known, and how many there were by then.</summary>
    private TimeSpan? _sentSince;
    private int _sentLines;
    /// <summary>The window was seen before any line of a report. If it did not show this flight then, it proves nothing later.</summary>
    private bool _lookedBefore;
    /// <summary>Since when that window has no flight open, with no line of a report in the log.</summary>
    private TimeSpan? _goneSince;
    /// <summary>The flight went from the tracker's window and no report of it was sent: there is none to send any more.</summary>
    public bool LeftUnsent { get; private set; }

    /// <summary>The list of flights with none open: it is empty, or holds this flight's booking alone.</summary>
    private static bool NoneOpen(TrackerLook look) =>
        look is { Reach: WindowReach.Open, Page: TrackerPage.Flights, Step: TrackerStep.Refresh, NoFlight: true, Question: false, SignedOut: false };

    /// <summary>The same proof as of wayPoint's own Submit: the log's line, then no flight left in that window.</summary>
    private void PilotsReport(TrackerFacts facts, TimeSpan at)
    {
        if (!(facts.OnStand || facts.ParkedElsewhere) || facts.Look is not { } look) return;
        var there = ShowsThisFlight || look is { Reach: WindowReach.Open, ReportOpen: true };
        if (!LineCame(facts))
        {
            if (there) LeftUnsent = false;
            _lookedBefore |= look.Reach == WindowReach.Open;
            if (ShowsThisFlight) _shownIn = look.Window;
            _goneSince = facts is { ParkedElsewhere: true, Log.Readable: true } && _shownIn is not null && look.Window == _shownIn && NoneOpen(look) ? _goneSince ?? at : null;
            // The log is read apart from the window: its line may still come.
            LeftUnsent |= at - _goneSince >= TrackerRules.SendWait;
            return;
        }
        if (_sentSince is null || facts.Log.Sent != _sentLines) (_sentSince, _sentLines, StillThere) = (at, facts.Log.Sent, null);
        if (ShowsThisFlight) _shownIn ??= look.Window;
        if (Late(facts) && there) StillThere = true;
        else if (look is { Reach: WindowReach.Open, NoFlight: true, SignedOut: false } && look.Window == _shownIn) StillThere = false;
        if (AwaitsProof(facts) && _shownIn is not null && !look.SignedOut && look.Window == _shownIn && facts.LogAtLook?.Sent == facts.Log.Sent && NothingLeft(look)) (ProvenLog, _holds) = (facts.Log, false);
    }

    /// <summary>Takes one look and gives at most one press.</summary>
    public (TrackerStep Step, TrackerLook Seen)? Step(TrackerFacts facts, TimeSpan at)
    {
        (_facts, _at, _why, Shows) = (facts, at, null, null);
        if (facts.OnStand && !AwaitsSend) _standAt ??= at;
        Booking(facts);
        Recorded();
        WaitToRun(facts, at);
        if (facts is { LooksAgain: true, OnStand: false })
        {
            LookAgain(facts, at);
            return null;
        }
        Results(facts, at);
        PilotsReport(facts, at);
        if (facts.OnStand)
        {
            if (AwaitsSend) return null;
            if (Of(TrackerStep.Complete).Open) return Complete(facts, at);
            return Of(TrackerStep.Complete).State == State.Done && Of(TrackerStep.Submit).Open ? Submit(facts, at) : null;
        }
        if (!facts.Unmoved)
        {
            // What was still waited for in Prepare is over.
            foreach (var step in Prepares)
                if (Of(step).Open) Stop(step);
            return null;
        }
        if (facts.BookingAsked) Again(Prepares);
        if (!facts.Booked || facts.BookingAsked) return null;
        return Prepare(facts, at);
    }

    /// <summary>It presses nothing: what was started before the restart is only looked at, and a second start is the pilot's.</summary>
    private void LookAgain(TrackerFacts facts, TimeSpan at)
    {
        foreach (var step in Prepares)
            if (Of(step).Open) Stop(step, ClosedSince);
        var seen = SeenStill(facts);
        // One look alone may have fallen between two pages.
        if (seen is StillTracks.Yes or StillTracks.CantTell || seen == _seenStill) Still = seen;
        _seenStill = seen;
        _unsureSince = seen == StillTracks.CantTell ? _unsureSince ?? at : null;
    }

    private static StillTracks SeenStill(TrackerFacts f)
    {
        if (f.Running == false || f.Look is { Reach: WindowReach.NotRunning }) return StillTracks.NotRunning;
        var open = f.Look is { Reach: WindowReach.Open } look ? look : null;
        if (open is { AsksPilot: true }) return StillTracks.Asks;
        if (OtherBooking(open)) return StillTracks.OtherFlight;
        if (f.LogTracks || (open is { Line: FlightMatch.Same } its && (its.ReportOpen || its.Button(TrackerStep.Complete) != ControlState.Missing))) return StillTracks.Yes;
        // Only a page that is known: no flight is open, or this one where it is still to be started.
        return open is { Question: false, ReportOpen: false } page && page.Button(TrackerStep.Complete) == ControlState.Missing
            && (page is { NoFlight: true, Page: TrackerPage.Flights } || (FlightShown(page) && page.Step is TrackerStep.Next or TrackerStep.Start)) ? StillTracks.Nothing : StillTracks.CantTell;
    }

    private void Booking(TrackerFacts facts)
    {
        if (facts is not { Booked: true, Look: { Reach: WindowReach.Open } look }) return;
        if (FlightShown(look) && look.Line == FlightMatch.Same) BookingShows = true;
    }

    /// <summary>A press in the file that this run did not make: never again.</summary>
    private void Recorded()
    {
        foreach (var step in Enum.GetValues<TrackerStep>()) Recorded(step);
    }

    /// <summary>The tracker's log shows that the presses of before are lost: their steps go on, each with its guards and its whole countdown.</summary>
    public void PrepareAnew()
    {
        foreach (var step in Prepares)
            if (Of(step) is { State: State.Stopped, Why: ClosedSince } s) (s.State, s.Why, s.Made) = (State.Waiting, null, false);
    }

    /// <summary>
    /// The flight was booked once more: a list wayPoint refreshed is of before that booking, so its refresh is open once again, with its
    /// guards and its whole countdown. One the pilot made or stopped stays.
    /// </summary>
    public bool RefreshAgain()
    {
        var s = Of(TrackerStep.Refresh);
        if (!(s.Made ? s is { Out: false, State: State.Done } or { Out: false, State: State.Stopped, Why: NothingOpened } : s.Open && pressed(TrackerStep.Refresh))) return false;
        (s.State, s.Why, s.Made, BookingShows) = (State.Waiting, null, true, false);
        return true;
    }

    private void Recorded(TrackerStep step)
    {
        // A step this run pressed and opened again is its own.
        if (!Of(step).Open || Of(step).Made || !pressed(step)) return;
        Of(step).Made = true;
        Stop(step, ClosedSince);
    }

    private void Stop(TrackerStep step, string? why)
    {
        var s = Of(step);
        if (s.State is State.Done or State.Stopped) return;
        (s.State, s.Why) = (State.Stopped, why);
        _why = why ?? _why;
    }

    /// <summary>Nothing can be pressed now: it is waited out, however long, and what was counting starts again in full.</summary>
    private void Wait(string why, TimeSpan at, IEnumerable<TrackerStep> steps)
    {
        _waitSince ??= at;
        // What ended a step in this turn is the better reason.
        _why ??= why;
        Again(steps);
    }

    private void Finish(TrackerStep step) => (Of(step).State, Of(step).Why) = (State.Done, null);

    /// <summary>What the presses came to.</summary>
    private void Results(TrackerFacts facts, TimeSpan at)
    {
        var look0 = facts.Look is { Reach: WindowReach.Open } open ? open : null;
        var cont = Of(TrackerStep.Continue);
        if (cont.State == State.Pressed)
        {
            if (look0 is { Page: not (TrackerPage.Notice or TrackerPage.None) }) Finish(TrackerStep.Continue);
            else if (at - cont.PressedAt >= TrackerRules.WindowWait) Stop(TrackerStep.Continue, "the notice stayed after Continue");
        }

        var refresh = Of(TrackerStep.Refresh);
        if (refresh.State != State.Done && (BookingShows || facts.Log.Tracked > 0)) Finish(TrackerStep.Refresh);
        else if (refresh.State == State.Pressed && look0?.Line != FlightMatch.Differs
            && at - refresh.PressedAt >= TrackerRules.FlightViewWait)
            Stop(TrackerStep.Refresh, NothingOpened);

        var next = Of(TrackerStep.Next);
        if (next.State is State.Waiting or State.Held or State.Counting or State.Pressed)
        {
            if (look0 is { Page: TrackerPage.Start } || facts.Log.Tracked > 0) Finish(TrackerStep.Next);
            else if (next.State == State.Pressed && at - next.PressedAt >= TrackerRules.BookingWait)
                Stop(TrackerStep.Next, "no booking page after Next");
        }

        var forward = Of(TrackerStep.Forward);
        if (forward is { State: State.Pressed, Out: false })
        {
            // The page went on: another extra page may follow, each pressed after its own countdown.
            if (look0 is { } now && now.Shape != _forwardShape)
            {
                if (_forwards < MaxForwards) (forward.State, forward.Why) = (State.Waiting, null);
                else Finish(TrackerStep.Forward);
            }
            else if (at - forward.PressedAt >= TrackerRules.WindowWait) Stop(TrackerStep.Forward, "the page stayed after its one button");
        }

        var start = Of(TrackerStep.Start);
        if (start.State == State.Pressed)
        {
            if (facts.Log.Tracked > _atPress!.Tracked) Finish(TrackerStep.Start);
            else if (facts.Log.StartsFailed > _atPress.StartsFailed) Stop(TrackerStep.Start, $"{name} could not start the flight");
            else if (at - start.PressedAt >= TrackerRules.TrackingWait) Stop(TrackerStep.Start, "no tracking after Start Flight");
        }
        else if (start.State != State.Done && facts.Log.Tracked > 0) Finish(TrackerStep.Start);

        _runs |= facts.Unmoved && look0 is { Line: FlightMatch.Same } its && its.Button(TrackerStep.Complete) != ControlState.Missing;
        if (_runs)
            foreach (var step in Prepares)
                if (Of(step) is { Open: true, Made: false }) Finish(step);

        var complete = Of(TrackerStep.Complete);
        if (complete.State == State.Pressed)
        {
            if (facts.Look is { } look && look.Window == _window && look.ReportOpen) Finish(TrackerStep.Complete);
            else if (at - complete.PressedAt >= TrackerRules.SummaryWait)
                Stop(TrackerStep.Complete, "no summary after Complete Flight");
        }

        var submit = Of(TrackerStep.Submit);
        if (submit.State == State.Pressed)
        {
            // The look must have begun after the line was applied.
            if (facts.Look is { } look && look.Window == _window && facts.LogAtLook?.Sent > _atPress!.Sent
                && NothingLeft(look))
            {
                Finish(TrackerStep.Submit);
                (ProvenLog, _holds) = (facts.Log, false);
            }
            else if (at - submit.PressedAt >= TrackerRules.SendWait) Stop(TrackerStep.Submit, ReportUnproven);
        }
    }

    private string? Unreached(WindowReach reach) => reach switch
    {
        WindowReach.Open => null,
        WindowReach.TrayOnly or WindowReach.NotRunning => NoWindow,
        WindowReach.Elevated => $"{name} runs as administrator",
        WindowReach.OtherPlace => $"{name} runs from another folder",
        WindowReach.NoPath => $"wayPoint doesn't know where {name} is installed",
        WindowReach.SeveralPrograms => $"more than one {name} is open",
        _ => "the window was not read",
    };

    private static string Unknown(TrackerStep step) => $"button not known: {step.ToString().ToLowerInvariant()}";

    private (TrackerStep, TrackerLook)? Press(TrackerStep step, TrackerLook look, TrackerFacts facts, TimeSpan at)
    {
        var s = Of(step);
        (s.State, s.PressedAt, s.Out, s.Made) = (State.Pressed, at, true, true);
        (_window, _atPress) = (look.Window, facts.Log);
        _decided++;
        if (step == TrackerStep.Submit) _holds = true;
        if (step == TrackerStep.Forward)
        {
            (_forwardShape, _forwards) = (look.Shape, _forwards + 1);
            if (look.Shape is { } pressedOn) _forwardShapes.Add(pressedOn);
        }
        return (step, look);
    }

    private static bool Asked(TrackerStep step, TrackerFacts f) => step switch
    {
        TrackerStep.Continue or TrackerStep.Forward => f.RefreshAsk || f.StartAsk,
        TrackerStep.Refresh => f.RefreshAsk,
        TrackerStep.Next or TrackerStep.Start => f.StartAsk,
        _ => false,
    };

    private void StopAll(IEnumerable<TrackerStep> steps, string? why)
    {
        foreach (var step in steps.ToList()) Stop(step, why);
    }

    /// <summary>The tracker's window is judged page by page: only the step whose page shows may act, one press per look.</summary>
    private (TrackerStep, TrackerLook)? Prepare(TrackerFacts facts, TimeSpan at)
    {
        var look = facts.Look;
        if (OtherBooking(look))
        {
            // A booking that is not this flight's: nothing more is pressed, a press that is out included.
            StopAll(Prepares.Where(step => Of(step) is { State: not (State.Done or State.Stopped) }), Differs);
            return null;
        }
        // This flight shows again: a step that only another flight's booking stopped, with no press made, goes on with
        // its whole countdown. A press that was made, or may have been, never comes again.
        if (ThisFlightShows(look))
            foreach (var step in Prepares)
                if (Of(step) is { State: State.Stopped, Why: Differs, Made: false, Out: false } again) (again.State, again.Why) = (State.Waiting, null);
        // A countdown whose ask closed meanwhile: the pilot got there first.
        foreach (var step in Prepares)
            if (Of(step).State == State.Counting && !Asked(step, facts)) Stop(step, null);
        var open = Prepares.Where(step => Of(step).Open && Asked(step, facts)).ToList();
        // An extra page is passed only on the way to a start still to come: once a start may be made, nothing on the way
        // to it is pressed again; and never for itself alone.
        if (Of(TrackerStep.Start) is not { Open: true, Made: false, Out: false })
        {
            Again(TrackerStep.Forward);
            open.Remove(TrackerStep.Forward);
        }
        if (open.All(step => step == TrackerStep.Forward))
        {
            Again(TrackerStep.Forward);
            open.Clear();
        }
        foreach (var step in open.Where(step => step != TrackerStep.Forward && !known.Contains(step)).ToList())
        {
            Stop(step, Unknown(step));
            open.Remove(step);
        }
        // A press that is out is waited for: its own result decides, and no other step acts meanwhile.
        if (open.Count == 0 || Prepares.Any(step => Of(step).State == State.Pressed)) _waitSince = null;
        else if (SimFirst(facts) || (Hides(facts) && NextPress(facts) is { } needs && Show(needs, facts)))
        {
            _waitSince = null;
            Again(open);
        }
        else if (Gate(facts, at, open) is { } seen)
        {
            var page = seen.Step;
            foreach (var step in open)
                if (Of(step).State == State.Counting && step != page) Again(step);
            if (page is { } acts && open.Contains(acts)) return Act(acts, seen, facts, at);
            Wait(page is { } its && Over(its) ? StepOver : page is not null || seen.Page == TrackerPage.Flights ? NotTold : NotAsKnown, at, open);
        }
        return null;
    }

    /// <summary>The conditions that hold for every step; the look when they do, else null.</summary>
    private TrackerLook? Gate(TrackerFacts facts, TimeSpan at, List<TrackerStep> open)
    {
        // A sim that is not there, or a tracker not running, is waited for: it may be started yet.
        if (facts.SimGone || facts.Running == false || facts.Look is not { } look || look.Reach == WindowReach.NotRunning)
        {
            _waitSince = null;
            Again(open);
            return null;
        }
        if (Unreached(facts.Running is null ? WindowReach.CantRead : look.Reach) is { } why) Wait(why, at, open);
        else if (look.Question) Wait(Asks, at, open);
        else return look;
        return null;
    }

    /// <summary>What a countdown needs can't be told just now, on an aircraft that has not moved: it starts again in full.</summary>
    private void Again(TrackerStep step)
    {
        var s = Of(step);
        // Held too: what it waits for now is another thing than the screen.
        if (s.State is State.Counting or State.Held) s.State = State.Waiting;
    }

    private void Again(IEnumerable<TrackerStep> steps)
    {
        foreach (var step in steps) Again(step);
    }

    /// <summary>One step's own guards, then its countdown.</summary>
    private (TrackerStep, TrackerLook)? Act(TrackerStep step, TrackerLook look, TrackerFacts facts, TimeSpan at)
    {
        var s = Of(step);
        var control = look.Button(step);
        var wait = s.State == State.Counting && look.Window != _window ? Changed
            : step == TrackerStep.Forward && !known.Contains(step) ? Unknown(step)
            // A page that is the same as the one pressed did not go on: it is not pressed twice.
            : step == TrackerStep.Forward && (look.Shape is null || _forwardShapes.Contains(look.Shape)) ? NotAsKnown
            // Another page than the one its countdown began on: the countdown starts again in full.
            : step == TrackerStep.Forward && s.State == State.Counting && look.Shape != _forwardCounted ? Changed
            : step != TrackerStep.Start && control == ControlState.Disabled ? Disabled
            : step == TrackerStep.Next && look.Line != FlightMatch.Same ? NotTold
            : step == TrackerStep.Start && !(look.Booking == FlightMatch.Same && BookingShows) ? NotTold : null;
        if (wait is null && step == TrackerStep.Start)
        {
            // The sim's conditions are waited for until the flight moves. Read not to hold, they end a countdown.
            if (!ReadyToStart(facts))
            {
                _waitSince = null;
                if (s.State == State.Counting && (facts.OnGround == false || facts.StoodStill == false || facts.AtOrigin == false)) Stop(step, CantTellSim);
                else Again(step);
                return null;
            }
            if (control == ControlState.Disabled) wait = NoSim;
        }
        if (wait is not null)
        {
            Wait(wait, at, [step]);
            return null;
        }
        // The wait runs on until a press: a page that comes and goes may be counted on for ever.
        return Count(step, look, facts, at);
    }

    private static bool ReadyToStart(TrackerFacts f) =>
        f is { SimRunning: true, SimGone: false, OnGround: true, StoodStill: true, AtOrigin: true, StartMayBeOut: false };

    /// <summary>Why the sim and the aircraft don't allow a press on stand, whatever time passes; null when they do.</summary>
    private static string? Unfit(TrackerFacts f)
    {
        if (f.EndedAsPlanned != true) return f.EndedAsPlanned == false ? EndedElsewhere : f.Yours is null ? EndUnknown : NotAsPlanned;
        if (f.SimGone || f.SimRunning is null || f is not { OnGround: true, StoodStill: true, EnginesOff: true }) return CantTellSim;
        if (f.AtDestination == false) return "not at the destination";
        return f.AtDestination is null ? CantTellSim : null;
    }

    /// <summary>What may only not be met yet.</summary>
    private static string? NotYet(TrackerFacts f) =>
        f.SimRunning == false ? CantTellSim
        : f.BrakeSet != true ? NoBrake
        : f.Log is not { Readable: true, Completed: true } ? NotCompleted : null;

    private (TrackerStep, TrackerLook)? Complete(TrackerFacts facts, TimeSpan at)
    {
        var s = Of(TrackerStep.Complete);
        if (!facts.CompleteAsk)
        {
            // Closed under a countdown: the pilot got there first.
            if (s.State != State.Waiting) Stop(TrackerStep.Complete, null);
            return null;
        }
        if (facts.LeftOut)
        {
            Stop(TrackerStep.Complete, Left);
            return null;
        }
        if (!known.Contains(TrackerStep.Complete))
        {
            Stop(TrackerStep.Complete, Unknown(TrackerStep.Complete));
            return null;
        }
        if (Unfit(facts) is { } unfit)
        {
            Stop(TrackerStep.Complete, unfit);
            return null;
        }
        if (facts.Look is not { } look) return null;
        if (PilotAsked(s, look, at) || Hidden(TrackerStep.Complete, facts, at)) return null;
        var control = look.Button(TrackerStep.Complete);
        // Another flight's line: Complete Flight would end that flight, so it is never pressed.
        var shape = Unreached(look.Reach) ?? (look.Line == FlightMatch.Differs ? Differs
            // What was matched before the restart is not known any more: the window has to name this flight again.
            : afterRestart && look.Line != FlightMatch.Same ? NotTold
            // A button that is only disabled leaves the page known.
            : look.Completes && (s.State != State.Counting || look.Window == _window) ? null : NotAsKnown);
        var wait = shape ?? NotYet(facts) ?? (control == ControlState.Disabled ? Disabled : null);
        if (wait is not null)
        {
            if (s.State == State.Counting || at - _standAt >= TrackerRules.StandWait) Stop(TrackerStep.Complete, wait);
            else s.State = State.Waiting;
            return null;
        }
        return Count(TrackerStep.Complete, look, facts, at);
    }

    /// <summary>The tracker waits for the pilot's answer: what counted starts again in full once it is given.</summary>
    private bool PilotAsked(Outcome step, TrackerLook look, TimeSpan at)
    {
        if (!look.AsksPilot) return false;
        (step.State, _standAt, _why) = (State.Waiting, at, Asks);
        return true;
    }

    /// <summary>Only the hidden window keeps wayPoint from its press: it is brought back once, then the pilot opens it, however long that takes.</summary>
    private bool Hidden(TrackerStep step, TrackerFacts facts, TimeSpan at)
    {
        if (!Hides(facts) || StandPress(facts) != step) return false;
        (Of(step).State, _standAt, _why) = (State.Waiting, at, NoWindow);
        if (step == TrackerStep.Submit) _reportHidden = at;
        Show(step, facts);
        return true;
    }

    private (TrackerStep, TrackerLook)? Submit(TrackerFacts facts, TimeSpan at)
    {
        var s = Of(TrackerStep.Submit);
        if (!facts.CompleteAsk || !facts.Submits)
        {
            // Switched off under a countdown: it is over, and the pilot sends the report.
            if (s.State != State.Waiting) Stop(TrackerStep.Submit, null);
            return null;
        }
        if (!known.Contains(TrackerStep.Submit))
        {
            Stop(TrackerStep.Submit, Unknown(TrackerStep.Submit));
            return null;
        }
        if (facts.Look is not { } look) return null;
        if (PilotAsked(s, look, at) || Hidden(TrackerStep.Submit, facts, at)) return null;
        var page = Unreached(look.Reach) ?? (look.ReportReady && look.Window == _window ? null : NotAsKnown);
        var why = Unfit(facts) ?? NotYet(facts)
            ?? (look.Line == FlightMatch.Differs ? Differs : null)
            // Only emptiness is read; a comment half written must not be sent.
            ?? (look.Comment ? Comment : null);
        if (why is null && page is not null && ReportComes(at))
        {
            (s.State, _why) = (State.Waiting, page);
            return null;
        }
        if ((why ?? page) is { } ends)
        {
            Stop(TrackerStep.Submit, ends);
            return null;
        }
        return Count(TrackerStep.Submit, look, facts, at);
    }

    private (TrackerStep, TrackerLook)? Count(TrackerStep step, TrackerLook look, TrackerFacts facts, TimeSpan at)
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
            if (step == TrackerStep.Forward) _forwardCounted = look.Shape;
            return null;
        }
        var passed = at - _countedAt;
        _counted += passed < TrackerRules.MaxStep ? passed : TrackerRules.MaxStep;
        _countedAt = at;
        return _counted < TrackerRules.Countdown ? null : Press(step, look, facts, at);
    }

    /// <summary>
    /// A press that is out is judged again on the facts of now, as it can't be undone. A guard that fails ends the step.
    /// </summary>
    public bool StillFits(TrackerStep step, TrackerFacts facts)
    {
        if (!Awaiting(step)) return false;
        var (fits, why) = facts.BookingAsked && Prepares.Contains(step) ? (false, null) : step switch
        {
            TrackerStep.Continue or TrackerStep.Forward => (facts is { Unmoved: true, SimGone: false, Log.Tracked: 0 } && (facts.RefreshAsk || facts.StartAsk),
                facts.SimGone ? CantTellSim : null),
            TrackerStep.Next => (facts is { StartAsk: true, Unmoved: true, Booked: true } && facts.Log.Tracked == _atPress!.Tracked, null),
            TrackerStep.Refresh => (facts is { RefreshAsk: true, Unmoved: true, SimGone: false, Log.Tracked: 0 },
                facts is { RefreshAsk: true, SimGone: true } ? CantTellSim : null),
            TrackerStep.Start => (facts is { StartAsk: true, Unmoved: true, Booked: true } && facts.Log.Tracked == _atPress!.Tracked
                    && ReadyToStart(facts),
                facts is { StartAsk: true, Unmoved: true } && !ReadyToStart(facts) ? CantTellSim : null),
            TrackerStep.Complete or TrackerStep.Submit => OnStandStillFits(step, facts),
            _ => throw new ArgumentOutOfRangeException(nameof(step)),
        };
        if (!fits) TakeBack(step, why, Back.ByGuard);
        return fits;
    }

    private static (bool, string?) OnStandStillFits(TrackerStep step, TrackerFacts facts)
    {
        if (!facts.CompleteAsk || (step == TrackerStep.Submit && !facts.Submits)) return (false, null);
        var why = Unfit(facts) ?? NotYet(facts);
        return (facts.OnStand && why is null, why);
    }

    private void TakeBack(TrackerStep step, string? why, Back by)
    {
        Of(step).Back = by;
        Stop(step, why);
    }

    public void Answered(TrackerStep step, PressAnswer answer, TimeSpan at)
    {
        var s = Of(step);
        if (!s.Out) return;
        (s.Out, s.PressedAt) = (false, at);
        if (answer.Result == PressResult.NotPressed)
        {
            s.Made = false;
            // A step already stopped keeps the words of what stopped it.
            Stop(step, answer.Why is "may" or "given up" ? TakenBack : Changed);
            if (step == TrackerStep.Submit) _holds = false;
            return;
        }
        s.Known = answer.Result == PressResult.Pressed;
        // It was pressed after all. What a guard stopped goes on to what the press comes to; the pilot's stop stays.
        if (s.Back == Back.ByGuard) (s.State, s.Why) = (State.Pressed, null);
        else if (s.Back == Back.ByPilot)
            s.Why = step == TrackerStep.Submit ? ReportUnproven : "pressed as the pilot took over";
    }

    /// <summary>The press could not be written down, so it is not made.</summary>
    public void NotRecorded(TrackerStep step)
    {
        (Of(step).Out, Of(step).Made) = (false, false);
        Stop(step, NotSaved);
        if (step == TrackerStep.Submit) _holds = false;
    }

    /// <summary>The tracker's tick was taken away: a countdown, or a press not made yet, is the pilot's, as after "Stop".</summary>
    public void GiveUp()
    {
        foreach (var step in Enum.GetValues<TrackerStep>())
            if (Of(step).State == State.Counting || Awaiting(step)) Leave(Of(step).Round);
    }

    /// <summary>"Stop" for the countdown the page showed, also while its press has not been made.</summary>
    public bool Leave(int round)
    {
        foreach (var step in Enum.GetValues<TrackerStep>())
        {
            var s = Of(step);
            // Open: the countdown may have been cut in the same moment, and would start again.
            if (round == 0 || s.Round != round || !(s.Open || Awaiting(step))) continue;
            // A Submit that is out keeps its hold until the answer says it was not made.
            TakeBack(step, Left, s.Out ? Back.ByPilot : Back.No);
            // Before the flight moves it is the whole flight that is left.
            if (Prepares.Contains(step)) StopAll(Prepares.Where(other => Of(other).Open), Left);
            return true;
        }
        return false;
    }

    /// <summary>That step's ask was answered by the pilot.</summary>
    public void Stop(TrackerStep step)
    {
        Stop(step, null);
        // The ask is answered: nothing more is said on it.
        (Of(step).Why, Of(step).Back) = (null, Back.No);
        if (step == TrackerStep.Submit) _holds = false;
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
        foreach (var step in Enum.GetValues<TrackerStep>())
            if (Of(step).State == State.Counting) Stop(step, CantTellSim);
            else if (Awaiting(step)) TakeBack(step, CantTellSim, Back.ByGuard);
    }
}
