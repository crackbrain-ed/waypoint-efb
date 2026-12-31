using System.Text.Json;
using WayPoint.Core.Apps;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;

namespace WayPoint.Core.Session;

/// <summary>The programs started for the flight held, the asks they leave and what the page is told.</summary>
public sealed partial class FlightSession
{
    private ToolStarting? _starting;
    /// <summary>The newest look the run made at each program, and when it was read.</summary>
    private readonly Dictionary<string, (bool? Running, TimeSpan At)> _runSeen = [];

    /// <summary>The sim let go of wayPoint and its program has not been seen gone since: it is closing, not loading.</summary>
    private bool _simLeft;

    private void SimProgram(bool? running)
    {
        if (running == false) _simLeft = false;
    }
    private TimeSpan _runningAt;

    /// <summary>The run of the flight held; another flight never sees it.</summary>
    private ToolStarting? Run => _starting is { } run && run.FlightId == _flight?.Id ? run : null;

    public bool SimLinked => _connected;

    /// <summary>The pilot's settings and what is on this PC are read: before that nothing is judged, as all would look switched off or missing.</summary>
    private bool StartsKnown => _foundRead && !ReferenceEquals(Settings, SetupSettings.Unread);

    /// <summary>Why a program may not be started, by the settings of now; null when it may.</summary>
    private string? Refusal(string id)
    {
        var s = Settings;
        if (!_programs.Has(id))
            return s.Apps?.Any(a => a.Id == id && a.On && _programs.Order.InFlight(a)) == true ? null : "off";
        if (!s.StartTools) return "off";
        if (KeptOut(id) && s.Tools.GetValueOrDefault(id)) return "off";
        if (s.DontStart?.Contains(id) == true || !s.Tools.GetValueOrDefault(id)) return "unticked";
        return _found.GetValueOrDefault(id) ? null : "noFile";
    }

    /// <summary>What the flight's run starts, in the pilot's order, by the settings of now.</summary>
    private IReadOnlyList<StartEntry> StartEntries(StartInfo start)
    {
        var flow = Flow(start);
        return _programs.Order.For(Settings, tool => _programs.Startable.Contains(tool) && flow.Contains(tool));
    }

    /// <summary>
    /// Makes the run of an accepted Start: the tools and the pilot's apps. A flight that began by itself or was split off
    /// has none.
    /// </summary>
    /// <param name="held">Nothing of it starts until <see cref="ReleaseStarts"/>.</param>
    public void BeginStarts(DateTimeOffset now, TimeSpan elapsed, bool held = false)
    {
        if (_flight is not { Status: FlightStatus.Open, Start: { } start } flight) return;
        var entries = StartEntries(start);
        _runSeen.Clear();
        _starting = entries.Count == 0 ? null : new ToolStarting(flight.Id, entries, Refusal, elapsed, now, held);
        if (_starting is null) return;
        SaveStarts();
        _recorder.Flush(now);
    }

    /// <summary>
    /// What the flight's programs still wait for: its booking, its plan or its filing, each seen; null when nothing. A step
    /// the pilot left out is not seen, and neither is one of a flight whose rows are not read. Where wayPoint can't see it, as
    /// its plugin is switched off, the pilot's own word for it counts by <see cref="SwitchedOffRules.OwnWordIsDone"/>.
    /// </summary>
    private (string? For, bool Skipped) StartGate()
    {
        if (_flight?.Start is null || !On.HasPlan) return (null, false);
        var plan = Plan;
        var ownWord = _programs.Rules.OwnWordIsDone;
        if (plan?.StateOf(AskId.MakePlan) is var made && made != "seen")
            // Without a plan wayPoint knows, no filing is asked for either.
            return made == "done" && ownWord ? (null, false)
                : (On.Booked && _flight.State.Booking is not { Known: true } ? "booking" : "plan", made is "skipped" or "done");
        if (On.Online && plan?.StateOf(AskId.SubmitFiling) is var filed && filed != "seen" && !(filed == "done" && ownWord))
            return ("filing", filed is "skipped" or "done");
        return (null, false);
    }

    /// <summary>
    /// After each change: a held run takes the settings of now, and is let go once everything it waits for was seen.
    /// </summary>
    public void ReleaseStarts(DateTimeOffset now, TimeSpan elapsed)
    {
        if (EmergencyOn || _flight is not { Status: FlightStatus.Open, Start: { } start } || Run is not { Held: true } run || !StartsKnown || _rowsUnread) return;
        // Nobody waits for a flight of yesterday: only the pilot's word starts its programs.
        if (Old(_flight, now) is { } old)
        {
            StopStarts(now, old);
            _recorder.Flush(now);
        }
        else if (StartGate().For is null) LetGo(run, now, elapsed);
        else if (run.Relist(StartEntries(start), now))
        {
            SaveStarts();
            _recorder.Flush(now);
        }
    }

    /// <summary>Why nothing of the flight may start by itself any more: late by its off-block time, old by its Dispatch. Null while it may.</summary>
    private static string? Old(StoredFlight flight, DateTimeOffset now) =>
        now - (flight.State.Pick?.DepartureTime ?? flight.Start?.At ?? now) <= Overdue ? null : flight.State.Pick?.DepartureTime is null ? "old" : "late";

    private void LetGo(ToolStarting run, DateTimeOffset now, TimeSpan elapsed)
    {
        if (_flight?.Start is { } start) run.Relist(StartEntries(start), now);
        run.Release(Refusal, elapsed, now);
        SaveStarts();
        _recorder.Flush(now);
    }

    /// <summary>"Start the apps anyway": the pilot left out a step the run waits for, and says so again here.</summary>
    public CommandResult StartAnyway(string id, DateTimeOffset now, TimeSpan elapsed)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || flight.Id != id || Run is not { Held: true } run || !StartsKnown || !StartGate().Skipped)
            return CommandResult.NothingHeld;
        run.PressedAt = now;
        LetGo(run, now, elapsed);
        return CommandResult.Ok;
    }

    /// <summary>
    /// "Start the rest": what is missing of a run that stopped halfway, stands still for MSFS, or did not start is started.
    /// It changes nothing when it can't be saved, or while wayPoint is still at it.
    /// </summary>
    public CommandResult StartRest(string id, DateTimeOffset now, TimeSpan elapsed)
    {
        if (_flight is not { Status: FlightStatus.Open, Start: { } start } flight || flight.Id != id || Run is not { } run || !StartsKnown)
            return CommandResult.NothingHeld;
        if (run is { Held: false, Live: true }) return CommandResult.Ok;
        if (run.Rest(StartEntries(start), Refusal, elapsed, now) is not { } next) return CommandResult.NothingHeld;
        _starting = next;
        // The pilot goes on with it, however long ago it was.
        GoOnWithOld(id);
        SaveStarts();
        if (_recorder.Store is not ReopeningStore { IsOpen: false } && _recorder.Flush(now)) return CommandResult.Ok;
        _starting = run;
        SaveStarts();
        return CommandResult.StoreUnavailable;
    }

    private void SaveStarts()
    {
        if (_flight is not { } flight || Run is not { } run) return;
        var next = run.Save();
        if (flight.State.Starts is { } held && held.Held == next.Held && held.Tools.SequenceEqual(next.Tools)) return;
        flight.State.Starts = next;
        _recorder.Touch();
    }

    private void RestoreStarts(StoredFlight flight, DateTimeOffset now, bool carryOn)
    {
        _runSeen.Clear();
        _starting = flight.State.Starts is { } stored ? ToolStarting.Restore(_programs, flight.Id, stored, now, carryOn) : null;
        SaveStarts();
    }

    /// <summary>The flight is interrupted or completed, or long past: nothing more is started for it by itself.</summary>
    private void StopStarts(DateTimeOffset now, string why = "interrupted")
    {
        Run?.Stop(now, why);
        SaveStarts();
    }

    /// <summary>The programs to look for now; none while nothing is to be started or asked.</summary>
    public IReadOnlyList<string> StartLook(TimeSpan elapsed) =>
        _flight is { Status: FlightStatus.Open } && Run is { } run ? run.Look(elapsed) : [];

    /// <summary>The pilot's apps to look for by their path now.</summary>
    public IReadOnlyList<string> StartLookApps(TimeSpan elapsed) => StartsFor is null || !StartsKnown ? [] : Run!.LookApps(elapsed);

    /// <summary>The files of these apps, of the ones looked for, are there: one that was not found may be tried again.</summary>
    public void AppFilesThere(IReadOnlySet<string> apps) => Run?.FilesThere(apps);

    /// <summary>MSFS may be closed again after the run is through, on a flight that has not moved: then it is missing.</summary>
    private void SimPolled(bool? running, DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open, Active: false } || SimLinked || Run?.SimPolled(running, now) != true) return;
        SaveStarts();
        _recorder.Flush(now);
    }

    /// <summary>
    /// Takes one look and gives at most one program to start. The attempt is in the file before it is given; when it
    /// can't be saved, nothing is started.
    /// </summary>
    /// <param name="at">When the look was read, on the run's clock.</param>
    /// <param name="busyApps">Apps of the pilot's still on their way out.</param>
    /// <param name="apps">The look at <see cref="StartLookApps"/>.</param>
    public (string FlightId, StartEntry Entry)? StartStep(IReadOnlyDictionary<string, bool?> running, IReadOnlySet<string> busy,
        TimeSpan at, TimeSpan elapsed, DateTimeOffset now, IReadOnlySet<string>? busyApps = null, IReadOnlyDictionary<string, bool?>? apps = null)
    {
        if (EmergencyOn || _flight is not { Status: FlightStatus.Open } flight || Run is not { } run) return null;
        foreach (var (tool, value) in running)
        {
            if (busy.Contains(tool)) continue;
            _runSeen[tool] = (value, at);
            if (tool == ProgramList.Sim) SimProgram(value);
        }
        // wayPoint was left open: an MSFS opened a day later is not for this flight.
        if (run.Pending && !(now - run.PressedAt <= Overdue) && Old(flight, now) is { } old) StopStarts(now, old);
        var start = run.Step(running, Refusal, busy.Concat(busyApps ?? new HashSet<string>()).ToHashSet(), SimLinked, elapsed, now, apps);
        SaveStarts();
        var saved = _recorder.Store is not ReopeningStore { IsOpen: false } && _recorder.Flush(now);
        if (start is not { } give) return null;
        if (saved) return (flight.Id, give);
        run.NotRecorded(give.Id, now);
        SaveStarts();
        return null;
    }

    public void StartAnswered(string flightId, string tool, StartResult result, TimeSpan at, DateTimeOffset now)
    {
        if (flightId != _flight?.Id || _flight.Status != FlightStatus.Open || Run is not { } run) return;
        run.Answered(tool, result, now);
        // Not found at its start: it may be tried again once the next look at this PC finds it.
        if (result == StartResult.NoFile) _found = new Dictionary<string, bool>(_found) { [tool] = false };
        // The second look is the newest one there is: the row and the sim ask follow it.
        if (result is StartResult.AlreadyRunning or StartResult.CantTell)
            _runSeen[tool] = (result == StartResult.AlreadyRunning ? true : null, at);
        SaveStarts();
        _recorder.Flush(now);
    }

    public void AppStartAnswered(string flightId, string app, AppStartResult? result, DateTimeOffset now)
    {
        if (flightId != _flight?.Id || _flight.Status != FlightStatus.Open || Run is not { } run) return;
        run.Answered(app, result, now);
        SaveStarts();
        _recorder.Flush(now);
    }

    /// <summary>The pilot approved an app's changed file, or wants a second try. False when the flight it was to start for no longer wants it.</summary>
    public bool StartAppAgain(string flightId, string app, TimeSpan elapsed, DateTimeOffset now)
    {
        if (flightId != _flight?.Id || _flight.Status != FlightStatus.Open || Run is not { } run || !run.Again(app, elapsed, now)) return false;
        SaveStarts();
        _recorder.Flush(now);
        return true;
    }

    /// <summary>The pilot said no to an app's changed file.</summary>
    public void StartAppLeft(string flightId, string app, DateTimeOffset now)
    {
        if (flightId != _flight?.Id || Run is not { } run) return;
        run.LeaveApp(app, now);
        SaveStarts();
        _recorder.Flush(now);
    }

    /// <summary>The flight whose programs are started, or null: not a cancelled, interrupted or finished one.</summary>
    public string? StartsFor => _flight is { Status: FlightStatus.Open } flight && Run is not null ? flight.Id : null;

    /// <summary>Whether an attempt is still wanted: once it is not, the program must not be started any more.</summary>
    public bool StillStarting(string flightId, string id) => !EmergencyOn && StartsFor == flightId && Run!.Wants(id);

    /// <summary>The answer to the one ask for all that is missing.</summary>
    private CommandResult AnswerRest(string id, bool done, DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || flight.Id != id || Run is not { } run || !StartsKnown) return CommandResult.NoAsk;
        var result = run.CloseRest(done ? "done" : "skipped", Refusal, now);
        if (result != CommandResult.Ok) return result;
        SaveStarts();
        _recorder.Flush(now);
        return result;
    }

    private CommandResult AnswerStart(string id, string tool, bool done, DateTimeOffset now)
    {
        if (_flight?.Id != id || Run is not { } run || run.Asks(StartsKnown ? Refusal : null).All(a => a.Tool != tool)) return CommandResult.NoAsk;
        if (_flight.Status != FlightStatus.Open) return CommandResult.AskClosed;
        var result = done ? run.Done(tool, now) : run.Skip(tool, now);
        if (result != CommandResult.Ok) return result;
        SaveStarts();
        _recorder.Flush(now);
        return result;
    }

    /// <summary>The newest look at a program, from the run or from the poll of the local tools.</summary>
    private bool? Known(string tool) =>
        _runSeen.TryGetValue(tool, out var seen) && (!_running.ContainsKey(tool) || seen.At >= _runningAt)
            ? seen.Running : _running.GetValueOrDefault(tool);

    private FlightView WithStarts(FlightView view, StoredFlight flight)
    {
        if (flight.Status != FlightStatus.Open || StaysOpen(flight) || Run is not { } run) return view;
        var asks = view.Asks.ToList();
        Func<string, string?>? refusal = StartsKnown ? Refusal : null;
        var said = run.View(refusal);
        // While wayPoint is at it nothing is asked: what failed is asked for with the rest, at the end.
        List<AskView> starts = run.Asks(refusal).Where(a => (a.Closed is not null || !run.Live) && AskWord(a.Tool) is not null).Select(a => new AskView(AskWord(a.Tool)!,
            a.Closed ?? "waiting", "seen", a.Title, a.Line, a.RaisedAt, a.ClosedAt, a.Fact) { CanDone = true }).ToList();
        if (refusal is not null && run.RestAsk(refusal) is { } rest)
        {
            // One ask for all of it; the single ones stand behind it.
            var ids = said.Missing.Where(_programs.Has).Select(AskWord).ToHashSet();
            starts = [new(Word(AskId.StartRest), "waiting", "seen", rest.Title, rest.Line, rest.RaisedAt, null, null) { CanDone = true },
                .. starts.Select(a => a.State == "waiting" && ids.Contains(a.Id) ? a with { InRest = true } : a)];
        }
        // The plan's amber ask and the ones on stand keep the bar.
        var first = starts.FindIndex(a => a.State == "waiting");
        var held = asks.FindIndex(a => a.State == "current");
        if (first >= 0 && !(held >= 0 && (asks[held].Amber || asks[held].Countdown is not null || AskIds.OnStand(asks[held].Id))))
        {
            starts[first] = starts[first] with { State = "current" };
            if (held >= 0) asks[held] = asks[held] with { State = "waiting" };
        }
        var gate = run.Held ? StartGate() : default;
        return view with
        {
            Asks = [.. starts, .. asks],
            Starting = said with { HeldFor = gate.For, Skipped = gate.Skipped },
        };
    }

    private string? AskWord(string tool) => AskIds.Start(_programs.Find(tool)) is { } id ? Word(id) : null;

    /// <summary>The program this ask is for: one of the flight's own.</summary>
    private string AskedFor(AskId ask) => Run?.Asks(StartsKnown ? Refusal : null).Select(a => a.Tool).FirstOrDefault(t => AskIds.Start(_programs.Find(t)) == ask) ?? "";

    private static string Word(AskId id) => AskIds.Shown(id);

    /// <summary>What a tool's row says: the run's word while it is the better one, else the newest look.</summary>
    private string ToolWord(string tool)
    {
        var known = Known(tool);
        var open = _flight is { Status: FlightStatus.Open } ? Run : null;
        if (open is not null && _programs.Find(tool) is { WithSim: true } && known == false && _flight!.Start is not null && !_flight.Active)
            return "withSim";
        var state = open?.StateOf(tool);
        if (known != true && state is "waiting" or "starting" or "didntStart") return state;
        if (known != false && state == "wasRunning") return state;
        return known switch { true => "running", false => "notRunning", _ => "cantTell" };
    }

    /// <summary>
    /// The pilot took these ticks away. During a flight that ends what the client's or the tracker's step was doing, as the pilot's Stop
    /// does, and the steps are the pilot's for the rest of the flight: also after a restart, and with the tick back. Outside a
    /// flight it changes nothing here. Nothing is started or closed.
    /// </summary>
    public void TicksTaken(IReadOnlyList<string> tools, DateTimeOffset now)
    {
        Plan?.TicksTaken(tools);
        TakeOff([.. tools.Where(t => _programs.Trackers.Contains(t) || _programs.Clients.Contains(t))], now);
    }

    /// <summary>
    /// The pilot switched these plugins off, or what they can't do without. Beside what a tick taken away does, the steps of the
    /// flight at its airline, its planner and its network are the pilot's for the rest of it. Nothing is cancelled, closed or sent.
    /// </summary>
    public void SwitchedOff(IReadOnlyList<string> plugins, DateTimeOffset now)
    {
        Plan?.TicksTaken(plugins);
        TakeOff([.. plugins.Where(p => _programs.Trackers.Contains(p) || _programs.Clients.Contains(p) || p == On.Airline || p == On.Planner || p == On.Network)], now);
    }

    private void TakeOff(IReadOnlyList<string> tools, DateTimeOffset now)
    {
        if (_flight is not { Start: not null, Status: not FlightStatus.Incomplete } flight || flight.Id == _doneId) return;
        var taken = tools.Except(flight.State.TakenOff ?? []).ToList();
        if (taken.Count == 0) return;
        flight.State.TakenOff = [.. flight.State.TakenOff ?? [], .. taken];
        var plan = Plan?.FlightId == flight.Id ? Plan : null;
        if (ClientId is { } its && tools.Contains(its) && _client is { } client && client.FlightId == flight.Id && client.GiveUp() is { } connect)
        {
            MarkClientUsed(flight, connect, now);
            plan?.RaiseClient(connect, now);
        }
        if (plan is not null) plan.Client = ClientSaid(flight.Id);
        if (On.Tracker is { } tracker && tools.Contains(tracker) && _handling is { } handling && handling.FlightId == flight.Id) handling.GiveUp();
        // As for the pilot's Stop: a save that fails is no reason to forget it. It stays marked, and is saved when it can be.
        _recorder.Touch();
        _recorder.Flush(now);
    }
}
