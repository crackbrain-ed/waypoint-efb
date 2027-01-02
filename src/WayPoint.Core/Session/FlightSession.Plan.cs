using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Session;

/// <summary>A read the session asks for, with what decides whether it may be made and whose it is.</summary>
public sealed record ReadTicket(string FlightId, int Generation, ReadReason Reason, ReadContext Context, PlannerId Identity, string? StaticId = null)
{
    /// <summary>The flight's planner: the only one that is asked.</summary>
    public string? Planner { get; init; }

    public string Owner => $"{FlightId} {Generation}";
}

public sealed partial class FlightSession
{
    private readonly Func<SetupSettings>? _setup;
    private readonly Action<string>? _log;
    private PlanFlow? _plan;

    /// <summary>The one way the flight's values reach the planner.</summary>
    public IPlanHandOver HandOver { get; set; } = new NoPlanWindow();
    private int _generation;
    private ReadReason? _wanted;
    /// <summary>The flight's ask and network rows could not be read back, so none is written this run.</summary>
    private bool _rowsUnread;
    private DateTimeOffset? _readBackTriedAt;
    private bool _readBackLogged;
    private IReadOnlyDictionary<string, bool?> _running = new Dictionary<string, bool?>();
    private IReadOnlyDictionary<string, bool> _found = new Dictionary<string, bool>();
    private bool _foundRead;

    /// <summary>The plan flow of the flight held; another flight never sees it.</summary>
    private PlanFlow? Plan
    {
        get
        {
            if (_plan is not { } p || p.FlightId != _flight?.Id) return null;
            // Set on the way out, so a flow built anew shows the same step, and none once it is not wanted.
            (p.PlannerOff, p.NetworkOff) = (KeptOut(On.Planner), KeptOut(On.Network));
            (p.Making, p.OpensWindow) = (MakingOf(p.FlightId), WindowWanted(p.FlightId));
            p.GivenBack = _pressGivenBack == p.FlightId;
            var booking = _flight!.State.Booking;
            (p.Booking, p.BooksInWindow) = (BookingStepOf(p.FlightId), BooksForMe && Site.Books is not null && ValuesToBook() is not null);
            (p.BookPressed, p.BookedAlready) = (OnlyLooks, booking is { Known: true });
            (p.EarlierPress, p.PressNote) = (EarlierPress, PressNote);
            (p.OwnPress, p.PilotBooked) = (OwnPress, PilotBooked);
            p.Back = BackNow(_flight);
            (p.BookingUnseen, p.BooksAgain) = (BookingUnseen, BooksAgain(_flight));
            (p.AirlineOut, p.BookingLooks) = (KeptOut(AirlineId) || Site.Books is null, BookingLooks);
            p.Handling = TrackerSaid(p.FlightId);
            p.Client = ClientSaid(p.FlightId);
            TellGone(_flight, p);
            (p.Filing, p.FilingPressed) = (FilingStepOf(p.FlightId, p), FilingPressedNow);
            p.FiledSince = _flight.State.Filing is { Before: true, Of: { } filed } ? filed.MadeAt : null;
            if (_network is { } network && network.FlightId == p.FlightId) (network.FiledSince, network.Pressed, network.Seen) = (p.FiledSince, p.FilingPressed, p.StateOf(AskId.SubmitFiling) == "seen");
            return p;
        }
    }

    private SetupSettings Settings => _setup?.Invoke() ?? SetupSettings.Empty;

    private PlanFlow NewFlow(StoredFlight flight, StartInfo start, Aircraft.FlightPick? pick, string? lastArrival, IReadOnlyList<CancelledFlight>? cancelled = null) =>
        new(flight.Id, start, Flow(start), pick, lastArrival, FlownPlans(flight.State.Booking is { Found: true, Number: var number } ? number : null), cancelled, _plugins)
        {
            InUse = id => Settings.Tools.GetValueOrDefault(id) && !KeptOut(id),
            FoundBooking = flight.State.Booking is { Found: true } booking ? new(start.From, start.To!, booking.Number, booking.PlanId) : null,
        };

    /// <summary>Goes up whenever an answer still under way stops being wanted.</summary>
    public int Generation => _generation;

    public string? FlightId => _flight?.Id;

    private void RestorePlan(StoredFlight flight)
    {
        (_plan, _network, _rowsUnread, _readBackTriedAt, _readBackLogged) = (null, null, false, null, false);
        AskStandingAgain(flight);
        if (flight.Start is not { } start || Scenarios.Of(start) is not { HasPlan: true } on) return;
        // A blank flow until the rows are read; it reads nothing meanwhile.
        _plan = NewFlow(flight, start, flight.State.Pick, flight.State.LastArrival);
        if (on.Network is { } network)
        {
            _network = new NetworkFlow(flight.Id, FlightNetwork.Flown(_plugins, network), NameOf(on.Planner));
            // Before the read-back: a later change of the ID is then seen as one, even when the read-back failed.
            _network.Bind(Its(network).Member, false);
        }
        // What the file holds is unknown when this fails: nothing is deleted from it for being absent from memory.
        if (!ReadBack(flight)) _rowsUnread = true;
    }

    /// <summary>
    /// Loads the flight's plan, events and rows into a fresh plan flow, which replaces the held one only when all three
    /// loads worked. Rows fetched before the last "network forgotten" event belong to an ID that is gone: they are left out
    /// of memory but stay in <c>flight.External</c>, so the next sync deletes them.
    /// </summary>
    private bool ReadBack(StoredFlight flight)
    {
        if (flight.Start is not { } start)
        {
            _rowsUnread = false;
            return true;
        }
        PlanRecord? record;
        IReadOnlyList<EventRow> events;
        NetworkRows rows;
        IReadOnlyList<CancelledFlight> cancelled;
        try
        {
            cancelled = Scenarios.Of(start).HasPlan ? _recorder.Store.LoadCancelled() : [];
            record = _recorder.Store.LoadPlan(flight.Id);
            events = _recorder.Store.LoadEvents(flight.Id);
            rows = _recorder.Store.LoadNetwork(flight.Id);
        }
        catch (StoreException e)
        {
            if (!_readBackLogged) _log?.Invoke($"The plan can't be read back: {e.Code}");
            _readBackLogged = true;
            return false;
        }
        var held = PlanOf(flight, record);
        if (held.Unread)
        {
            if (!_readBackLogged) _log?.Invoke($"The plan can't be read back: no answer from {Planner.Planner}");
            _readBackLogged = true;
            return false;
        }
        var forgotten = events.Where(e => e.Kind == EventKind.NetworkForgotten).Select(ForgottenAt).DefaultIfEmpty().Max();
        var kept = forgotten is { } cut ? rows.External.Where(r => Millis(r.FetchedAt) >= Millis(cut)).ToList() : rows.External.ToList();
        var plan = NewFlow(flight, start, flight.State.Pick, flight.State.LastArrival, cancelled);
        // The connect ask is raised once, when loading is done after the filing closed. A restart rebuilds the flow from the
        // settings of now, which may know less of the loading tools: a flow that never raised it must not raise it later.
        var filingClosed = rows.Asks.Any(a => a.Id == "submitFiling" && a.ClosedAt is not null);
        var connectRaised = rows.Asks.Any(a => a.Id == "connect");
        plan.Restore(record, held.Plan, events, kept.Any(NetworkFlow.IsConnection) || (filingClosed && !connectRaised));
        (flight.Plan, flight.External, flight.Checks, flight.Asks) = (record, rows.External, rows.Checks, rows.Asks);
        if (Network is { } network)
        {
            network.Restore(kept);
            plan.Network(network.Filed, null, null, flight.LastSavedAt ?? flight.StartedAt);
        }
        _plan = plan;
        _rowsUnread = false;
        _readBackLogged = false;
        // The file has the flight's plan, so its press is answered.
        EndAnsweredPress();
        if (kept.Count != rows.External.Count)
        {
            // Rows were left out: the sync sees the difference and deletes them from the file.
            SyncRows(flight, plan);
            _recorder.Touch();
        }
        return true;
    }

    private static long Millis(DateTimeOffset at) => at.ToUnixTimeMilliseconds();

    private static DateTimeOffset? ForgottenAt(EventRow row)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(row.Detail ?? "{}");
            if (doc.RootElement.TryGetProperty("at", out var time) && time.TryGetDateTimeOffset(out var t)) return t;
        }
        catch (System.Text.Json.JsonException) { }
        return row.At;
    }

    /// <summary>A failed read-back is tried again every few seconds, so later rows are stored after all.</summary>
    private void RetryReadBack(DateTimeOffset now)
    {
        if (!_rowsUnread || _flight is not { } flight || (flight.Id == _doneId && !PageOnly(flight))) return;
        if (_readBackTriedAt is { } tried && now >= tried && now - tried < PickUpRetry) return;
        _readBackTriedAt = now;
        if (_recorder.Failed && !_recorder.Flush(now)) return;
        if (!ReadBack(flight)) return;
        // Judged late: the pilot had closed a restored booking ask with "Not this time".
        if (DropSkipped()) return;
        if (LeaveAnswered())
        {
            _generation++;
            return;
        }
        // A flight that has not moved waits for the aircraft afresh, as after a restart with its rows read.
        if (flight is { Status: FlightStatus.Open, Active: false })
        {
            HoldAnew(flight, now, sameSim: true);
            return;
        }
        // Rows of another ID were left out: the sync deleted them from memory, and the file follows.
        _recorder.Touch();
        _recorder.Flush(now);
        Apply(PlanEffects.None, now);
    }

    /// <summary>The planner has read kept plans, or failed to: what waited for one is looked at again. A page's look comes by itself.</summary>
    public void KeptPlansRead(DateTimeOffset now)
    {
        _readBackTriedAt = null;
        _flownPlans = null;
        RetryReadBack(now);
        LateArrival(now);
    }

    private void Apply(PlanEffects effects, DateTimeOffset now)
    {
        if (_flight is not { } flight || Plan is not { } plan) return;
        EndAnsweredPress();
        var changed = effects.Events.Count > 0;
        // A booking made at the airline names its airports with its plan.
        if (flight.Start is { From: "" } && plan.Start.From != "")
        {
            flight.Start = plan.Start;
            changed = true;
        }
        // Unread rows: the file's plan is not known, so a blank flow must not replace it.
        if (!_rowsUnread && !ReferenceEquals(flight.Plan, plan.Record) && plan.Record is not null)
        {
            flight.Plan = plan.Record;
            changed = true;
        }
        foreach (var e in effects.Events) _recorder.AddEvent(e.At, e.Kind, flight.State.Segment, e.Detail);
        changed |= SyncRows(flight, plan);
        changed |= SyncValues();
        changed |= KeepFilingPlan(flight, plan);
        changed |= SeeReport(flight, plan, now);
        if (!changed) return;
        _recorder.Touch();
        _recorder.Flush(now);
    }

    /// <summary>The read the session itself wants made (Start, a new ofpId), if any. It is not asked twice.</summary>
    public ReadTicket? TakeWantedRead()
    {
        if (_wanted is not { } reason) return null;
        _wanted = null;
        return Ticket(reason);
    }

    /// <summary>A read that had to wait, judged on the flight as it is now; null when there is nothing left to read for.</summary>
    public ReadTicket? HeldRead(ReadReason reason) => _flight is { Active: false } ? Ticket(reason) : null;

    /// <summary>The read of this flight that was under way was given up.</summary>
    public void PlanLost() => Plan?.Lost();

    /// <summary>The read that was to come will not be made.</summary>
    public void PlanIdle() => Plan?.Idle();

    // A planner that is not here is read all the same, for nobody: the answer then says that nothing came from it.
    private ReadTicket? Ticket(ReadReason reason) =>
        _flight is { Status: FlightStatus.Open } flight && Plan is { } plan && !KeptOut(On.Planner) && (Lacks(On.Planner) ? null : Its(On.Planner).Pilot ?? Setup.PlannerId.None) is { } identity
            ? new(flight.Id, _generation, reason, plan.ReadContext, identity, plan.ReadId) { Planner = On.Planner }
            : null;

    /// <summary>The planner of this flight is switched off: no plan is read for it.</summary>
    public bool PlannerOff(string id) => _flight?.Id == id && Plan is not null && KeptOut(On.Planner);

    /// <summary>A read the pilot asked for. The gate has the last word on the ticket.</summary>
    public (CommandResult Result, ReadTicket? Ticket) PlanRead(string id, ReadReason reason)
    {
        if (_flight?.Id != id || Plan is null) return (CommandResult.NotPlanFlight, null);
        if (_rowsUnread) return (CommandResult.StoreUnavailable, null);
        // Every ask is in Prepare: once the flight moves there is nothing to read for.
        if (Ticket(reason) is not { } ticket) return (CommandResult.ReadRefused, null);
        return (CommandResult.Ok, ticket);
    }

    public void PlanChecking(ReadTicket ticket)
    {
        if (Current(ticket)) Plan!.Checking();
    }

    private bool Current(ReadTicket ticket) => ticket.FlightId == _flight?.Id && ticket.Generation == _generation
        && _flight.Status == FlightStatus.Open && Plan is not null;

    public void PlanArrived(ReadTicket ticket, PlanAnswer read, DateTimeOffset now)
    {
        if (!Current(ticket))
        {
            _log?.Invoke($"An answer of {Planner.Planner} for an earlier state of the flight was dropped ({ticket.Reason}).");
            if (ticket.FlightId == _flight?.Id && ticket.Generation == _generation) Plan?.Idle();
            return;
        }
        Apply(Plan!.Read(read, now), now);
    }

    /// <summary>"Use this plan" on the older plan the last press found.</summary>
    public CommandResult UseOffered(string id, string? shown, DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open, Active: false } flight || flight.Id != id || Plan is not { } plan) return CommandResult.NotPlanFlight;
        if (_rowsUnread) return CommandResult.StoreUnavailable;
        var (result, effects) = plan.UseOffered(shown, now);
        Apply(effects, now);
        return result;
    }

    public (CommandResult Result, Uri? Address) OpenPlanPage(string id)
    {
        if (_flight?.Id != id || Plan is not { } plan) return (CommandResult.NotPlanFlight, null);
        if (On.Booked)
            return AirlineAt is { } site ? (CommandResult.Ok, site.Uri) : (CommandResult.SetupNeeded, null);
        if (plan.Start.To is null) return (CommandResult.NotPlanFlight, null);
        // The planner takes no flight: there is no page to fill in.
        if (Planner.Making is not { } making) return (CommandResult.NotPlanFlight, null);
        plan.PageOpened();
        return (CommandResult.Ok, making.AddressOf(making.Sent(ValuesOf(_flight), plan.StaticId, _flight.State.Pick?.Airframe)));
    }

    public CommandResult UsePlanAirports(string id, ShownPlan shown, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id || Plan is not { } plan) return CommandResult.NotPlanFlight;
        // A press that waited behind a close or a landing answers a question that is gone.
        if (flight is not { Status: FlightStatus.Open, Active: false }) return CommandResult.QuestionChanged;
        if (_rowsUnread) return CommandResult.StoreUnavailable;
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now)))
            return CommandResult.StoreUnavailable;
        var (result, effects) = plan.UseAirports(shown, now);
        if (result != CommandResult.Ok) return result;
        flight.Start = plan.Start;
        _recorder.Touch();
        Apply(effects, now);
        _recorder.Flush(now);
        return result;
    }

    // The start asks are the run's, not the plan's: they work on a free flight too.
    public CommandResult SkipAsk(string id, AskId ask, DateTimeOffset now) => AnswersStanding(id, ask) ? GoOnUnbooked(id, now) : ask == AskId.StartRest ? AnswerRest(id, done: false, now) : AskIds.Starts(ask)
        ? AnswerStart(id, AskedFor(ask), done: false, now) : ask == AskId.TrackerComplete && !_rowsUnread ? ReportGoesNow(id, now) && Handled() is { Sends: true } its && !its.Awaiting(Plugins.Contracts.TrackerStep.Submit) ? CommandResult.ReportGoes : AnswerReport(id, ReportIs.None, now) : TrackerSaid(id)?.Of(ask) is { NotRunning: true }
        ? WithoutTracker(id, ask, now) : Answer(id, ask, plan => plan.Skip(ask, now), now);

    /// <summary>"Go on without" the tracker is said of the program: neither of its asks before the flight comes again.</summary>
    private CommandResult WithoutTracker(string id, AskId ask, DateTimeOffset now)
    {
        var result = Answer(id, ask, plan => plan.WithoutTracker(ask, now), now);
        if (result == CommandResult.Ok) foreach (var both in new[] { AskId.TrackerRefresh, AskId.TrackerStart }) TrackerAskAnswered(id, both);
        return result;
    }

    public CommandResult DoneAsk(string id, AskId ask, DateTimeOffset now) => ask == AskId.StartRest ? AnswerRest(id, done: true, now) : AskIds.Starts(ask)
        ? AnswerStart(id, AskedFor(ask), done: true, now) : ask == AskId.TrackerComplete && !_rowsUnread ? AnswerReport(id, ReportIs.Sent, now) : Answer(id, ask, plan => plan.Done(ask, now), now);

    private CommandResult Answer(string id, AskId ask, Func<PlanFlow, (CommandResult, PlanEffects)> answer, DateTimeOffset now)
    {
        if (_flight?.Id != id || Plan is not { } plan) return CommandResult.NoAsk;
        if (_rowsUnread) return CommandResult.StoreUnavailable;
        // Only the ask on stand lives on a completed flight, until Done.
        var onStand = AskIds.OnStand(ask) && OnStand(_flight);
        if (_flight.Status != FlightStatus.Open && !onStand) return CommandResult.AskClosed;
        var (result, effects) = answer(plan);
        // A first Done that leaves the start ask open ends no step.
        if (result == CommandResult.Ok && AskIds.Tracker(ask) && plan.StateOf(ask) != "open") TrackerAskAnswered(id, ask);
        Apply(effects, now);
        return result;
    }

    /// <summary>The program that loads the aircraft, while it is worth asking, with the sample its port is in; null otherwise.</summary>
    public (Plugins.Filled<Plugins.Contracts.ILoadingStatus> Loader, Sim.SimSample? Sample)? LoaderToAsk() =>
        _flight is { Status: FlightStatus.Open, Active: false } && Plan?.Loader is { } loader ? (loader, _sample) : null;

    public bool LoaderUnread => Plan is { LoaderUnread: true };

    public void LoaderArrived(int generation, Plugins.Contracts.Answer<Plugins.Contracts.LoadingStatus> said, DateTimeOffset now)
    {
        if (generation != _generation || Plan is not { } plan) return;
        Apply(plan.LoaderSaid(said, now), now);
        if (_flight is { Status: FlightStatus.Open } flight) KeepServices(flight, plan.Loaded(flight.Services, now, _servicesAsOf));
    }

    /// <param name="at">When the look was read, on the run's clock, so an older one can't undo a newer.</param>
    /// <param name="now">Given by the poll itself, which may find MSFS closed again.</param>
    public void ToolsSeen(IReadOnlyDictionary<string, bool?> running, TimeSpan at = default, DateTimeOffset? now = null)
    {
        (_running, _runningAt) = (running, at);
        SimProgram(running.GetValueOrDefault(ProgramList.Sim));
        if (now is not { } moment) return;
        SimPolled(running.GetValueOrDefault(ProgramList.Sim), moment);
        TrackerLooked(running, moment);
    }

    public void ToolsFound(IReadOnlyDictionary<string, bool> found) => (_found, _foundRead) = (found, true);

    private SetupBrief SetupBriefOf()
    {
        var s = Settings;
        var featured = s.LastScenario ?? s.Scenarios.FirstOrDefault() ?? Scenarios.Plain;
        return new(s.Stored, s.Scenarios, featured, s.LastScenario is null ? null : s.LastScenarioAt,
            s.Planner is not null ? "saved" : s.PlannerSkipped ? "skipped" : "none",
            _programs.All.Select(t => new SetupTool(t, _found.GetValueOrDefault(t), s.Tools.GetValueOrDefault(t))).ToList())
        {
            Network = s.Member is not null ? "saved" : s.MemberSkipped ? "skipped" : "none",
            Airline = s.Airline is not null ? "saved" : s.AirlineSkipped ? "skipped" : "none",
            MakePlan = s.MakePlan, BookForMe = s.BookForMe, FileForMe = s.FileForMe,
            ConnectForMe = s.ConnectForMe, HandleTracker = s.HandleTracker, StartTools = s.StartTools, CloseAdministrators = s.CloseAdministrators, ChartsButton = s.ChartsButton, BriefFigures = s.BriefFigures,
        };
    }

    private List<ToolStateView> ToolStates()
    {
        var s = Settings;
        List<ToolStateView> states = _programs.All.Where(t => s.Tools.GetValueOrDefault(t))
            .Select(t => new ToolStateView(t, ToolWord(t)))
            .ToList();
        if (PlannerId is { } planner && !Lacks(planner))
            states.Add(new(planner, _programs.Declared(planner) is null ? "cantTell" : Plan is not { } plan ? "noPlan"
                : plan.Plan is not null ? "planRead" : plan.ReadView.State == "failed" ? "cantTell" : "noPlan"));
        return states;
    }

    private FlightView WithPlan(FlightView view, PlanFlow plan, StoredFlight flight, DateTimeOffset now)
    {
        var picked = plan.Picked;
        object? place = picked is null ? null
            : PlaceOf(PlanFlown!, _sample, _lastSampleAt ?? flight.StartedAt);
        var read = plan.ReadView;
        plan.Taken = TakenCallsign(flight, plan, now);
        var asks = Timed(flight.Id, plan.Asks(flight is { Status: FlightStatus.Open } && flight.Stages.Any(s => s.Stage == Stages.FlightStage.TaxiOut)), now);
        return view with
        {
            StaticId = plan.StaticId, Plan = plan.Plan,
            // The asks live in Prepare: a flight that moves, ends or waits for an answer has none to read for.
            // The loading program is no longer read then, so there is no status to give.
            PlanRead = flight is { Status: FlightStatus.Open, Active: false } ? read : read with { Status = null },
            Place = place, NotHeadingThere = picked is not null && _heading.NotThere, GoingTo = GoingToNow(flight, picked), Asks = asks, Checks = flight.Checks.Count > 0 ? Stored(flight.Checks) : LiveChecks(plan, flight, now), Loading = plan.Loading(),
            Network = NetworkViewOf(flight, plan, now),
            TrackedIn = TrackerName,
            OfPlugins = flight.Status == FlightStatus.Open ? plan.OfTracker(asks) : null,
        };
    }

    private static DebriefPlan? DebriefPlanOf(PlanSummary? plan)
    {
        if (plan is not { } p) return null;
        var times = PlanTimes.From(p);
        static int? Minutes(DateTimeOffset? from, DateTimeOffset? to) =>
            from is { } a && to is { } b ? (int)Math.Round((b - a).TotalMinutes) : null;
        return new(times,
            new(Minutes(times.OffBlocks, times.TakeOff), Minutes(times.TakeOff, times.Landing),
                Minutes(times.Landing, times.OnBlocks), Minutes(times.OffBlocks, times.OnBlocks)),
            p.InitialAltitudeFt, p.Callsign,
            new(p.Fuel.RampKg, p.Fuel.TripKg, p.Fuel.LandingKg, p.InPounds), PlanFlow.Fixes(p))
            { OriginRunway = p.OriginRunway, DestinationRunway = p.DestinationRunway };
    }
}
