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
    private readonly Dictionary<ToolId, (bool? Running, TimeSpan At)> _runSeen = [];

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

    /// <summary>Why a program may not be started, by the settings of now; null when it may.</summary>
    private string? Refusal(string id)
    {
        var s = Settings;
        if (Tools.Parse(id) is not { } tool)
            return s.Apps?.Any(a => a.Id == id && a.On && StartOrder.InFlight(a)) == true ? null : "off";
        if (!s.StartTools) return "off";
        if (s.DontStart?.Contains(id) == true || !s.Tools.GetValueOrDefault(id)) return "unticked";
        return _found.GetValueOrDefault(tool) ? null : "noFile";
    }

    /// <summary>What the flight's run starts, in the pilot's order, by the settings of now.</summary>
    private IReadOnlyList<StartEntry> StartEntries(StartInfo start)
    {
        var flow = Flow(start.Scenario);
        return StartOrder.For(Settings, tool => Tools.Startable.Contains(tool) && flow.Contains(tool));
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
    /// the pilot left out is not seen, and neither is one of a flight whose rows are not read.
    /// </summary>
    private (string? For, bool Skipped) StartGate()
    {
        if (_flight?.Start is not { } start || !Tools.HasPlan(start.Scenario)) return (null, false);
        var plan = Plan;
        if (plan?.StateOf(AskId.MakePlan) is var made && made != "seen")
            return (Tools.Airline(start.Scenario) && _flight.State.Booking?.Number is null ? "booking" : "plan", made == "skipped");
        if (Tools.Online(start.Scenario) && plan?.StateOf(AskId.SubmitFiling) is var filed && filed != "seen")
            return ("filing", filed == "skipped");
        return (null, false);
    }

    /// <summary>
    /// After each change: a held run takes the settings of now, and is let go once everything it waits for was seen.
    /// </summary>
    public void ReleaseStarts(DateTimeOffset now, TimeSpan elapsed)
    {
        if (_flight is not { Status: FlightStatus.Open, Start: { } start } || Run is not { Held: true } run) return;
        if (StartGate().For is null) LetGo(run, now, elapsed);
        else if (run.Relist(StartEntries(start), now))
        {
            SaveStarts();
            _recorder.Flush(now);
        }
    }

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
        if (_flight is not { Status: FlightStatus.Open } flight || flight.Id != id || Run is not { Held: true } run || !StartGate().Skipped)
            return CommandResult.NothingHeld;
        LetGo(run, now, elapsed);
        return CommandResult.Ok;
    }

    /// <summary>"Try again": MSFS was not ready in time, or closed, and is waited for anew.</summary>
    public CommandResult WaitForSimAgain(string id, DateTimeOffset now, TimeSpan elapsed)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || flight.Id != id || Run is not { } run || !run.Retry(elapsed))
            return CommandResult.NothingHeld;
        SaveStarts();
        _recorder.Flush(now);
        return CommandResult.Ok;
    }

    private void SaveStarts()
    {
        if (_flight is not { } flight || Run is not { } run) return;
        var next = run.Save();
        if (flight.State.Starts is { } held && held.Held == next.Held && held.Tools.SequenceEqual(next.Tools)) return;
        flight.State.Starts = next;
        _recorder.Touch();
    }

    private void RestoreStarts(StoredFlight flight, DateTimeOffset now)
    {
        _runSeen.Clear();
        _starting = flight.State.Starts is { } stored ? ToolStarting.Restore(flight.Id, stored, now) : null;
        SaveStarts();
    }

    /// <summary>The flight is interrupted or completed: nothing more is started for it.</summary>
    private void StopStarts(DateTimeOffset now)
    {
        Run?.Stop(now);
        SaveStarts();
    }

    /// <summary>The programs to look for now; none while nothing is to be started or asked.</summary>
    public IReadOnlyList<ToolId> StartLook(TimeSpan elapsed) =>
        _flight is { Status: FlightStatus.Open } && Run is { } run ? run.Look(elapsed) : [];

    /// <summary>
    /// Takes one look and gives at most one program to start. The attempt is in the file before it is given; when it
    /// can't be saved, nothing is started.
    /// </summary>
    /// <param name="at">When the look was read, on the run's clock.</param>
    /// <param name="busyApps">Apps of the pilot's still on their way out.</param>
    public (string FlightId, StartEntry Entry)? StartStep(IReadOnlyDictionary<ToolId, bool?> running, IReadOnlySet<ToolId> busy,
        TimeSpan at, TimeSpan elapsed, DateTimeOffset now, IReadOnlySet<string>? busyApps = null)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || Run is not { } run) return null;
        foreach (var (tool, value) in running)
        {
            if (busy.Contains(tool)) continue;
            _runSeen[tool] = (value, at);
            if (tool == ToolId.Msfs2024) SimProgram(value);
        }
        var start = run.Step(running, Refusal, busy.Select(Tools.Id).Concat(busyApps ?? new HashSet<string>()).ToHashSet(), SimLinked, elapsed, now);
        SaveStarts();
        var saved = _recorder.Store is not ReopeningStore { IsOpen: false } && _recorder.Flush(now);
        if (start is not { } give) return null;
        if (saved) return (flight.Id, give);
        run.NotRecorded(give.Id, now);
        SaveStarts();
        return null;
    }

    public void StartAnswered(string flightId, ToolId tool, StartResult result, TimeSpan at, DateTimeOffset now)
    {
        if (flightId != _flight?.Id || _flight.Status != FlightStatus.Open || Run is not { } run) return;
        run.Answered(tool, result, now);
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

    /// <summary>The pilot approved an app's changed file. False when the flight it was to start for no longer wants it.</summary>
    public bool StartAppAgain(string flightId, string app, TimeSpan elapsed, DateTimeOffset now)
    {
        if (flightId != _flight?.Id || _flight.Status != FlightStatus.Open || Run is not { } run || !run.Again(app, elapsed, now)) return false;
        SaveStarts();
        _recorder.Flush(now);
        return true;
    }

    /// <summary>The flight whose programs are started, or null: not a cancelled, interrupted or finished one.</summary>
    public string? StartsFor => _flight is { Status: FlightStatus.Open } flight && Run is not null ? flight.Id : null;

    /// <summary>Whether an attempt is still wanted: once it is not, the program must not be started any more.</summary>
    public bool StillStarting(string flightId, string id) => StartsFor == flightId && Run!.Wants(id);

    private CommandResult AnswerStart(string id, ToolId tool, bool done, DateTimeOffset now)
    {
        if (_flight?.Id != id || Run is not { } run || run.Asks().All(a => a.Tool != tool)) return CommandResult.NoAsk;
        if (_flight.Status != FlightStatus.Open) return CommandResult.AskClosed;
        var result = done ? run.Done(tool, now) : run.Skip(tool, now);
        if (result != CommandResult.Ok) return result;
        SaveStarts();
        _recorder.Flush(now);
        return result;
    }

    /// <summary>The newest look at a program, from the run or from the poll of the local tools.</summary>
    private bool? Known(ToolId tool) =>
        _runSeen.TryGetValue(tool, out var seen) && (!_running.ContainsKey(tool) || seen.At >= _runningAt)
            ? seen.Running : _running.GetValueOrDefault(tool);

    private FlightView WithStarts(FlightView view, StoredFlight flight)
    {
        if (flight.Status != FlightStatus.Open || Run is not { } run) return view;
        var asks = view.Asks.ToList();
        List<AskView> starts = run.Asks().Select(a => new AskView(AskWord(a.Tool),
            a.Closed ?? "waiting", "seen", a.Title, a.Line, a.RaisedAt, a.ClosedAt, a.Fact) { CanDone = true }).ToList();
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
            Starting = run.View(Known(ToolId.Msfs2024)) with { HeldFor = gate.For, Skipped = gate.Skipped },
        };
    }

    private static string AskWord(ToolId tool) => JsonNamingPolicy.CamelCase.ConvertName(AskIds.Start(tool).ToString());

    /// <summary>What a tool's row says: the run's word while it is the better one, else the newest look.</summary>
    private string ToolWord(ToolId tool)
    {
        var known = Known(tool);
        var open = _flight is { Status: FlightStatus.Open } ? Run : null;
        if (open is not null && tool is ToolId.Gsx or ToolId.Any2Gsx && known == false && _flight!.Start is not null && !_flight.Active)
            return "withSim";
        var state = open?.StateOf(tool);
        if (known != true && state is "waiting" or "starting" or "didntStart") return state;
        if (known != false && state == "wasRunning") return state;
        return known switch { true => "running", false => "notRunning", _ => "cantTell" };
    }
}
