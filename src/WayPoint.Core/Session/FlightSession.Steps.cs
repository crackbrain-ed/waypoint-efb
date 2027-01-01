using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

/// <summary>Where each step of the flight held stands, told from the machines that make them. Nothing is decided by it.</summary>
public sealed partial class FlightSession
{
    /// <summary>The row each step was last seen in, and since when. In memory only.</summary>
    private Dictionary<(StepId, string?), (object State, DateTimeOffset Since)> _stepsSeen = [];
    private string? _stepsOf;

    /// <summary>The flight that an earlier run left unfinished.</summary>
    private string? _leftBefore;

    /// <summary>What closing the programs stands at where its view has nothing to say.</summary>
    private StepCase? _closingAt;

    /// <param name="State">What <see cref="StepTable.Of"/> finds the row by.</param>
    private readonly record struct StepSeen(StepId Step, object State)
    {
        public string? Program { get; init; }
        /// <summary>In the place of the row's own cause.</summary>
        public StepWhy? Why { get; init; }
        /// <summary>In the place of the row's own limit: the time wayPoint itself goes by.</summary>
        public DateTimeOffset? Until { get; init; }
        /// <summary>The row's limit does not run now, or its end is not known.</summary>
        public bool Open { get; init; }
        public TimeSpan? Limit { get; init; }
        public int? Try { get; init; }
    }

    /// <summary>The steps that have come up so far, in the order of the evening; null without a flight.</summary>
    private IReadOnlyList<StepState>? StepsNow(SimState sim, DateTimeOffset now)
    {
        var before = _stepsOf == _flight?.Id ? _stepsSeen : [];
        (_stepsOf, _stepsSeen) = (_flight?.Id, []);
        if (_beforeStart is null && _flight is null) return null;
        List<StepState> steps = [];
        var states = _flight is null ? [] : StepsSeen(_flight, sim);
        if (_beforeStart is not null && LookStands(now) is var stands)
            states = states.Prepend(new StepSeen(StepId.Look, stands) { Until = stands == LookAt.Reading ? _beforeStart.Since + LookLimit : null });
        foreach (var seen in states)
        {
            if (StepTable.Of(seen.Step, seen.State) is not { } row) continue;
            var key = (seen.Step, seen.Program);
            var since = before.TryGetValue(key, out var held) && held.State.Equals(seen.State) && held.Since <= now ? held.Since : now;
            _stepsSeen[key] = (seen.State, since);
            var again = row.At == StepAt.TryingAgain;
            var ends = seen.Open || row.At is not (StepAt.Working or StepAt.Waiting or StepAt.TryingAgain) ? null : seen.Until ?? since + (again ? row.Before(seen.Try ?? 2) : seen.Limit ?? row.Limit);
            steps.Add(new(seen.Step, row.At, since, row.Outs, StepTable.Once(seen.Step))
            {
                Program = seen.Program, On = row.On, Why = seen.Why ?? row.Why, Until = again ? null : ends,
                NextTry = again ? ends : null, Try = again ? seen.Try : null, Tries = row.Tries,
            });
        }
        return steps;
    }

    private IEnumerable<StepSeen> StepsSeen(StoredFlight flight, SimState sim)
    {
        var plan = _rowsUnread ? null : Plan;
        if (plan is not null)
        {
            if (On.Booked && BookStep(flight, plan) is { } book) yield return new(StepId.Book, book);
            if (PlanStep(flight, plan) is { } made) yield return new(StepId.Plan, made);
            if (FileStep(flight, plan) is { } filed) yield return filed;
        }
        foreach (var program in ProgramSteps(flight)) yield return program;
        if (plan is not null)
        {
            var words = TrackerSaid(flight.Id);
            if (TrackerAskStep(plan, TrackerStep.Refresh, StepId.TrackerRefresh, words?.RefreshStands) is { } refresh) yield return refresh;
            if (TrackerAskStep(plan, TrackerStep.Start, StepId.TrackerStart, words?.StartStands) is { } start) yield return start;
            if (ClientStep(plan, true) is { } connect) yield return connect;
        }
        yield return RecordingStep(flight, sim);
        if (plan is not null)
        {
            if (EndAsked() is not null && AsksReport(flight)) yield return new(StepId.EndQuestion, StepCase.NotAsPlanned);
            foreach (var end in ReportSteps(plan, TrackerSaid(flight.Id)?.CompleteStands)) yield return end;
            if (ClientStep(plan, false) is { } disconnect) yield return disconnect;
        }
        if (ClosingStep() is { } closing) yield return new(StepId.ClosePrograms, closing);
    }

    /// <summary>What an ask that is closed says of its step; null while it is open or not there yet.</summary>
    private static StepCase? Closed(string? ask, bool byWayPoint) => ask switch
    {
        "seen" => byWayPoint ? StepCase.Made : StepCase.SeenDone, "done" => StepCase.SaidDone, "skipped" => StepCase.LeftOut, _ => null,
    };

    private object? BookStep(StoredFlight flight, PlanFlow plan)
    {
        if (plan.StateOf(AskId.MakePlan) is not { } ask) return null;
        var booking = flight.State.Booking;
        if (booking is { Known: true }) return booking.PressedAt is not null ? StepCase.Made : StepCase.SeenDone;
        if (Closed(ask, booking?.PressedAt is not null) is { } over) return over;
        // Nobody said that it is booked, so what a look found is what it stands at.
        if (PilotBooked && !BookingUnseen) return StepCase.SaidDone;
        if (BackReads(flight.Id)) return BookingAt.Finding;
        var step = BookingStepOf(flight.Id);
        if (OpenPress is not null && step is { Works: false, Waits: false, At: not (BookingAt.Limited or BookingAt.NoPlanYet) })
            return step is { At: BookingAt.CantTell, Looked: true } ? StepCase.NothingThere : StepCase.PressUnknown;
        return step?.At ?? (object)StepCase.NotBegun;
    }

    private object? PlanStep(StoredFlight flight, PlanFlow plan)
    {
        if (plan.StateOf(AskId.MakePlan) is not { } ask) return null;
        if (Closed(ask, On.Booked ? flight.State.Booking?.PressedAt is not null : plan.Pressed) is { } over) return over;
        if (!On.Booked) return MakingOf(flight.Id)?.At ?? (object)StepCase.NotBegun;
        return flight.State.Booking is { Known: true } || (PilotBooked && !BookingUnseen) ? StepCase.PlanToCome : null;
    }

    private StepSeen? FileStep(StoredFlight flight, PlanFlow plan)
    {
        if (!On.Online || plan.StateOf(AskId.SubmitFiling) is not { } ask) return null;
        var pressed = FilingOf(flight)?.PressedAt is not null;
        if (Closed(ask, pressed) is { } over) return new(StepId.File, over);
        var step = FilingStepOf(flight.Id, plan);
        if (step is null) return new(StepId.File, pressed ? StepCase.PressUnknown : StepCase.NotBegun);
        if (pressed && step is { Works: false, Waits: false }) return new(StepId.File, StepCase.PressUnknown);
        return new(StepId.File, step.At) { Until = step.Until };
    }

    private IEnumerable<StepSeen> ProgramSteps(StoredFlight flight)
    {
        // Nobody looks at the programs once the flight is over.
        if (flight.Status != FlightStatus.Open || Run is not { } run) yield break;
        if (run.Held)
        {
            var gate = StartGate();
            if (gate.For is { } on) yield return new(StepId.AppsHeld, gate.Skipped ? StepCase.WaitsForLeftOut : on);
            yield break;
        }
        Func<string, string?>? refusal = StartsKnown ? Refusal : null;
        var view = run.View(refusal);
        var asks = run.Asks(refusal);
        if (view.Sim is { } sim) yield return new(StepId.SimReady, sim) { Until = run.SimReadyBy, Open = run.SimReadyBy is null };
        foreach (var tool in view.Tools)
        {
            var off = tool.Why is "off" or "unticked" || (tool.State == "left" && refusal?.Invoke(tool.Id) is "off" or "unticked");
            var started = run.Started(tool.Id);
            object state = tool.State switch
            {
                "didntStart" or "cantTell" or "left" when Closed(asks.FirstOrDefault(a => a.Tool == tool.Id)?.Closed, started) is { } closed => closed,
                "left" when off => StepCase.SwitchedOff,
                // Once the sim is ready it waits for its turn only.
                "waiting" when tool.AfterSim && view.Sim is not null => StepCase.WaitsForSim,
                "starting" when tool.Id == ProgramList.Sim => StepCase.SimStarting,
                "wasRunning" when started => StepCase.Made,
                // It came up after wayPoint's start of it had failed, or was not made.
                "running" when !started && (tool.Why is not null || asks.Any(a => a.Tool == tool.Id && a.Closed == "seen")) => StepCase.SeenDone,
                "withSim" when run.Seen(tool.Id) => StepCase.SeenDone,
                _ => tool.State,
            };
            yield return new(StepId.Program, state) { Program = tool.Id, Why = state is "didntStart" or "cantTell" or "left" ? StepTable.ProgramWhy(tool.Why) : null };
        }
    }

    private StepSeen? TrackerAskStep(PlanFlow plan, TrackerStep press, StepId step, TrackerStands? stands)
    {
        if (plan.StateOf(AskIds.Of(press)) is not { } ask) return null;
        if (Closed(ask, plan.TrackerPressed(press)) is { } over) return new(step, over);
        if (stands is { NotRunning: true }) return new(step, StepCase.NotRunning);
        if (Watching?.MayBeMade(press) == true) return new(step, StepCase.PressUnknown);
        return stands is null ? new(step, StepCase.NotBegun) : new(step, stands.At) { Limit = stands.Longest };
    }

    /// <summary>The tracker's step of the flight held, only looked at.</summary>
    private TrackerHandling? Watching => HandlesTracker && _handling is { } handling && handling.FlightId == _flight?.Id ? handling : null;

    /// <summary>The report goes by two presses under one ask: the flight is completed, then its report is sent.</summary>
    private IEnumerable<StepSeen> ReportSteps(PlanFlow plan, TrackerStands? stands)
    {
        if (plan.StateOf(AskIds.Of(TrackerStep.Complete)) is not { } ask) yield break;
        if (Closed(ask, false) is { } over)
        {
            yield return new(StepId.TrackerComplete, over == StepCase.SeenDone && plan.TrackerPressed(TrackerStep.Complete) ? StepCase.Made : over);
            yield return new(StepId.Report, over == StepCase.SeenDone && plan.TrackerPressed(TrackerStep.Submit) ? StepCase.Made : over);
            yield break;
        }
        if (Watching is not { } handling || stands is null)
        {
            yield return new(StepId.TrackerComplete, StepCase.NotBegun);
            yield break;
        }
        if (handling.IsDone(TrackerStep.Complete))
        {
            yield return new(StepId.TrackerComplete, StepCase.Made);
            yield return handling.ReportMayBeSent ? new(StepId.Report, StepCase.PressUnknown) : new(StepId.Report, stands.At) { Limit = stands.Longest };
            yield break;
        }
        yield return handling.MayBeMade(TrackerStep.Complete) ? new(StepId.TrackerComplete, StepCase.PressUnknown)
            : new(StepId.TrackerComplete, stands.At) { Limit = stands.Longest };
        if (handling.ReportMayBeSent) yield return new(StepId.Report, StepCase.PressUnknown);
    }

    private StepSeen? ClientStep(PlanFlow plan, bool connect)
    {
        var step = connect ? StepId.Connect : StepId.Disconnect;
        if (plan.StateOf(connect ? AskId.Connect : AskId.Disconnect) is not { } ask) return null;
        var client = _client is { } its && its.FlightId == _flight?.Id ? its : null;
        var at = client?.At(connect);
        if (Closed(ask, at is ClientAt.Connected or ClientAt.NoFeed or ClientAt.Disconnected) is { } over) return new(step, over);
        if (at == ClientAt.SimNotReady && connect)
            return client!.AsksAgain ? new(step, at) { Try = client.Asks + 1 } : new(step, StepCase.TriesOver);
        return new(step, at is { } stands ? stands
            : connect && client is { Held: true } ? StepCase.CallsignTaken : connect && client?.CutBy is { } cut ? cut : StepCase.NotBegun);
    }

    private StepSeen RecordingStep(StoredFlight flight, SimState sim) => new(StepId.Recording,
        flight.Status != FlightStatus.Interrupted ? Recording(sim)
        // The pilot said to go on with it: the sim is waited for.
        : flight.ResumeRequestedAt is not null ? RecorderState.Waiting : flight.InterruptionCause ?? InterruptionCause.CoreRestart);

    /// <summary>
    /// The row of what has happened to the flight held; null while nothing has. A stop, a next flight and what Dispatch finds are
    /// presses and no state of a flight held: whoever answers one reads <see cref="SequenceTable.Of"/> with its case.
    /// </summary>
    internal SequenceRow? SequenceNow() => CaseNow() is { } what ? SequenceTable.Of(what) : null;

    private SequenceCase? CaseNow()
    {
        if (_flight is not { } flight || flight.Id == _doneId) return null;
        if (flight.Status == FlightStatus.Completed)
            // Without an airline there is no report to ask about.
            return !On.Booked || EndedAsPlanned(flight, Plan?.Picked) != false ? null : BackAtOrigin(flight) ? SequenceCase.Returned : SequenceCase.Diverted;
        if (StaysOpen(flight)) return flight.State.End!.Kind switch { EndKind.Returned => SequenceCase.Returned, EndKind.Diverted => SequenceCase.Diverted, _ => null };
        var interrupted = flight.Status == FlightStatus.Interrupted;
        var atGate = UnderWay() == false;
        // One that began by itself and never moved has nothing to keep.
        if (atGate && flight.Start is null) return null;
        SequenceCase? Where(SequenceCase gate, SequenceCase air) => atGate ? gate : interrupted ? air : null;

        var before = _leftBefore == flight.Id;
        // Null is not yet looked at, and not gone.
        if (before && _simName is null && Known(ProgramList.Sim) == false) return Where(SequenceCase.AllGoneAtGate, SequenceCase.AllGoneInFlight);
        // A sim that closed before Start was pressed took nothing from this flight.
        var closed = !_connected && _simName is not null && _since >= (flight.Start?.At ?? flight.StartedAt);
        if (closed || (interrupted && !_connected && flight.InterruptionCause is not (null or InterruptionCause.CoreRestart)))
            return Where(SequenceCase.SimGoneAtGate, SequenceCase.SimGoneInFlight);
        // One that goes on in the air has the run before this one behind it.
        if (interrupted || (before && atGate)) return Where(SequenceCase.RestartedAtGate, SequenceCase.RestartedInFlight);
        if (TrackerId is not { } tracker || Known(tracker) != false || Plan is not { } plan) return null;
        return !plan.TrackerPressed(TrackerStep.Start) && plan.StateOf(AskIds.Of(TrackerStep.Start)) is not ("seen" or "done") ? null
            : atGate ? SequenceCase.TrackerGoneAtGate : SequenceCase.TrackerGoneInFlight;
    }

    private bool BackAtOrigin(StoredFlight flight) =>
        flight.State.Detector is { Latitude: { } lat, Longitude: { } lon } && Plan?.Picked?.Origin is { Lat: { } fromLat, Lon: { } fromLon }
        && Geo.DistanceNm(lat, lon, fromLat, fromLon) <= PlanFlow.AtOriginNm;

    private object? ClosingStep() => _closing is not { } view ? _closingAt
        : view.State != "left" ? view.State
        : view.Tools.Any(t => t.State == "leftOpen") ? "leftOpen" : "waiting";
}
