using WayPoint.Core.Apps;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

/// <summary>An ask to start a program by hand. <paramref name="Closed"/> is seen, skipped or done; null while open.</summary>
public sealed record StartAsk(
    ToolId Tool, string Title, string Line, DateTimeOffset RaisedAt, DateTimeOffset? ClosedAt, string? Closed, string? Fact);

/// <summary>
/// The one ordered run of a flight: the tools and the pilot's apps, each started at most once, one after the other, and
/// those after MSFS only once it is ready. Single-threaded, with no clock and no IO of its own: elapsed times and moments
/// are given to it. Only tools leave asks: what became of an app is told by a notice.
/// </summary>
public sealed class ToolStarting
{
    private const string Waiting = "waiting", StartingNow = "starting", Running = "running", WasRunning = "wasRunning",
        WithSim = "withSim", DidntStart = "didntStart", CantTell = "cantTell", Left = "left";

    private sealed class Entry
    {
        public required string Id;
        public required string Name;
        public ToolId? Tool;
        public bool AfterSim;
        public required string State;
        public string? Why;
        public DateTimeOffset? TriedAt;
        public DateTimeOffset RaisedAt;
        public DateTimeOffset? ClosedAt;
        public string? ClosedHow;
        public string? Fact;
        /// <summary>When its turn came, and when it was tried. In memory only.</summary>
        public TimeSpan? Turn;
        public TimeSpan Tried;
        /// <summary>Looked for at least once since this program started.</summary>
        public bool Looked;

        public bool Asks => Tool is not null && State is DidntStart or CantTell or Left;
        public bool Raised => Tool is not null && (Asks || ClosedHow is not null);
        public bool Ran => State is Running or WasRunning or WithSim;
    }

    private List<Entry> _entries;
    private bool _stopped;
    private TimeSpan? _looked;
    /// <summary>Read back from the file while still held: releasing it starts nothing.</summary>
    private bool _restored;

    /// <summary>MSFS as the run waits for it: from when its time counts, whether it was seen, and the looks it was missing in.</summary>
    private TimeSpan? _simFrom;
    private bool _simSeen, _simReady;
    private int _simGone;
    /// <summary>notReady or closed: what is after MSFS waits for "Try again".</summary>
    private string? _halt;

    private ToolStarting(string flightId, List<Entry> entries) => (FlightId, _entries) = (flightId, entries);

    /// <param name="refusal">Why a program may not be started, or null when it may.</param>
    /// <param name="held">Nothing is looked for, started or asked until <see cref="Release"/>.</param>
    public ToolStarting(string flightId, IReadOnlyList<StartEntry> entries, Func<string, string?> refusal, TimeSpan elapsed, DateTimeOffset now,
        bool held = false)
        : this(flightId, entries.Select(e => Fresh(e, now)).ToList())
    {
        Held = held;
        if (!held) Judge(refusal, elapsed, now);
    }

    private static Entry Fresh(StartEntry e, DateTimeOffset now) =>
        new() { Id = e.Id, Name = e.Name, Tool = e.Tool, AfterSim = e.AfterSim, State = Waiting, RaisedAt = now };

    public string FlightId { get; }

    /// <summary>The flight's booking, plan or filing is still to be seen.</summary>
    public bool Held { get; private set; }

    /// <summary>The programs and the order as the settings have them now, for a run that has not been let go.</summary>
    /// <returns>Whether anything changed.</returns>
    public bool Relist(IReadOnlyList<StartEntry> entries, DateTimeOffset now)
    {
        if (!Held || _restored || _entries.Select(e => new StartEntry(e.Id, e.Name, e.Tool, e.AfterSim)).SequenceEqual(entries)) return false;
        _entries = entries.Select(e => Fresh(e, now)).ToList();
        return true;
    }

    /// <summary>
    /// Lets a held run go, judged by the settings of now. One held over a restart starts nothing: its programs are asked for.
    /// </summary>
    public void Release(Func<string, string?> refusal, TimeSpan elapsed, DateTimeOffset now)
    {
        if (!Held) return;
        Held = false;
        if (_restored) Stop(now);
        else Judge(refusal, elapsed, now);
    }

    private void Judge(Func<string, string?> refusal, TimeSpan elapsed, DateTimeOffset now)
    {
        foreach (var e in _entries)
            if (e.State == Waiting && refusal(e.Id) is { } why) Fail(e, Left, why, now);
        TakeTurns(elapsed);
    }

    /// <summary>The run as it was stored, never live: a program not tried is not tried any more.</summary>
    public static ToolStarting Restore(string flightId, StartRun run, DateTimeOffset now)
    {
        List<Entry> entries = [];
        foreach (var mark in run.Tools)
        {
            var tool = Setup.Tools.Parse(mark.Tool);
            if (tool is { } t ? !Setup.Tools.Startable.Contains(t) : mark.Name is null) continue;
            var known = mark.State is Waiting or StartingNow or Running or WasRunning or WithSim or DidntStart or CantTell or Left;
            entries.Add(new()
            {
                Id = mark.Tool, Name = tool is { } named ? Name(named) : mark.Name!, Tool = tool, AfterSim = mark.AfterSim,
                State = known ? mark.State : Left, Why = known ? mark.Why : "stopped", TriedAt = mark.TriedAt,
                RaisedAt = mark.RaisedAt, ClosedAt = mark.ClosedAt, ClosedHow = mark.ClosedHow, Fact = mark.Fact,
            });
        }
        var restored = new ToolStarting(flightId, entries);
        if (run.Held) (restored.Held, restored._restored) = (true, true);
        else restored.Stop(now);
        return restored;
    }

    public bool Live => !_stopped && _entries.Any(e => e.State == StartingNow || (e.State == Waiting && !(_halt is not null && e.AfterSim)));

    public string? StateOf(ToolId tool) => _entries.FirstOrDefault(e => e.Tool == tool)?.State;

    public string? StateOf(string id) => Find(id)?.State;

    /// <summary>An attempt at this program is still wanted.</summary>
    public bool Wants(string id) => !Held && !_stopped && StateOf(id) == StartingNow;

    private Entry? Find(string id) => _entries.FirstOrDefault(e => e.Id == id);

    private bool WaitsForSim => !_stopped && _halt is null && _entries.Any(e => e.AfterSim && e.State == Waiting);

    /// <summary>The tools to look for now; none while it is not time, or nothing is left to watch.</summary>
    public IReadOnlyList<ToolId> Look(TimeSpan elapsed)
    {
        if (Held) return [];
        var live = Live;
        var watched = _entries.Where(e => e.Tool is not null && (live || (e.Asks && (e.ClosedHow is null || !e.Looked))))
            .Select(e => e.Tool!.Value).ToList();
        // Looked for also when it is not in the run: what comes after it waits for it all the same.
        if (WaitsForSim && !watched.Contains(ToolId.Msfs2024)) watched.Add(ToolId.Msfs2024);
        // A run of apps alone is stepped with the same look.
        if (live && watched.Count == 0) watched.Add(ToolId.Msfs2024);
        if (watched.Count == 0) return [];
        var every = live ? StartingRules.LiveEvery : StartingRules.OpenAskEvery;
        // A turn is about a second apart, so a pace is met a little early rather than a turn late.
        if (_looked is { } last && elapsed - last < every - TimeSpan.FromMilliseconds(500)) return [];
        _looked = elapsed;
        return watched;
    }

    /// <summary>Takes one look and gives at most one program to start now.</summary>
    /// <param name="refusal">From the settings of now, so a switch turned off stops what has not started.</param>
    /// <param name="busy">Programs still on their way out: neither looked at nor started.</param>
    /// <param name="simLinked">SimConnect has accepted wayPoint.</param>
    public StartEntry? Step(IReadOnlyDictionary<ToolId, bool?> running, Func<string, string?> refusal, IReadOnlySet<string> busy,
        bool simLinked, TimeSpan elapsed, DateTimeOffset now)
    {
        if (Held) return null;
        foreach (var e in _entries)
        {
            if (e.Tool is not { } tool || !running.TryGetValue(tool, out var seen) || busy.Contains(e.Id)) continue;
            e.Looked = true;
            if (seen == true) See(e, now);
        }
        if (running.TryGetValue(ToolId.Msfs2024, out var sim) && !busy.Contains(StartOrder.Sim)) SeeSim(sim, simLinked, elapsed);
        StartEntry? start = null;
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            TakeTurns(elapsed);
            if (e.State == StartingNow && e.Tool is not null && elapsed - e.Tried >= StartingRules.Wait(e.Tool)) Fail(e, DidntStart, "notSeen", now);
            if (_stopped || e.State != Waiting) continue;
            if (refusal(e.Id) is { } why)
            {
                Fail(e, Left, why, now);
                continue;
            }
            if (e.Turn is null || start is not null || busy.Contains(e.Id)) continue;
            // An app is looked for by its path, off the channel, right before it is started.
            bool? seen = false;
            if (e.Tool is { } tool && !running.TryGetValue(tool, out seen)) continue;
            if (seen is null) Fail(e, CantTell, null, now);
            else if (seen == false)
            {
                (e.State, e.TriedAt, e.Tried) = (StartingNow, now, elapsed);
                if (e.Tool == ToolId.Msfs2024) _simFrom = elapsed;
                start = new(e.Id, e.Name, e.Tool, e.AfterSim);
            }
        }
        TakeTurns(elapsed);
        return start;
    }

    /// <summary>MSFS is ready once its process runs and SimConnect has accepted wayPoint.</summary>
    private void SeeSim(bool? running, bool linked, TimeSpan elapsed)
    {
        if (running == true)
        {
            (_simSeen, _simGone) = (true, 0);
            _simFrom ??= elapsed;
        }
        else if (running == false && _simSeen) _simGone++;
        var ready = running != false && linked;
        // The link was lost in a sim that still runs: its time counts anew.
        if (_simReady && !ready) _simFrom = elapsed;
        _simReady = ready;
        if (ready) _simFrom ??= elapsed;
        if (!WaitsForSim || !BeforeIsSettled(elapsed)) return;
        if (_simGone >= StartingRules.SimGoneLooks) _halt = "closed";
        else if (!ready && _simFrom is { } from && elapsed - from >= StartingRules.SimReady) _halt = "notReady";
    }

    private bool BeforeIsSettled(TimeSpan elapsed) =>
        _entries.Where(e => !e.AfterSim && e.Tool != ToolId.Msfs2024).All(e => Settled(e, elapsed));

    /// <summary>"Try again": MSFS is waited for anew, and started when it is not running.</summary>
    /// <returns>False when the run does not stand still.</returns>
    public bool Retry(TimeSpan elapsed)
    {
        if (_stopped || Held || _halt is null) return false;
        (_halt, _simFrom, _simSeen, _simReady, _simGone, _looked) = (null, null, false, false, 0, null);
        if (_entries.FirstOrDefault(e => e.Tool == ToolId.Msfs2024) is { } sim)
            (sim.State, sim.Why, sim.Turn, sim.ClosedAt, sim.ClosedHow, sim.Fact, sim.Looked) = (Waiting, null, elapsed, null, null, null, false);
        return true;
    }

    public void Answered(ToolId tool, StartResult result, DateTimeOffset now)
    {
        if (_entries.FirstOrDefault(e => e.Tool == tool) is not { State: StartingNow } e) return;
        switch (result)
        {
            case StartResult.Started: break;
            case StartResult.AlreadyRunning: e.State = WasRunning; break;
            case StartResult.CantTell: Fail(e, CantTell, null, now); break;
            case StartResult.NeedsAdmin: Fail(e, DidntStart, "needsAdmin", now); break;
            case StartResult.NoFile: Fail(e, DidntStart, "noFile", now); break;
            default: Fail(e, DidntStart, "refused", now); break;
        }
    }

    /// <summary>What became of an app's attempt. Null: it was given up, as the app is off or gone.</summary>
    public void Answered(string app, AppStartResult? result, DateTimeOffset now)
    {
        if (Find(app) is not { Tool: null, State: StartingNow } e) return;
        switch (result)
        {
            case AppStartResult.Started: e.State = Running; break;
            case AppStartResult.AlreadyRunning: e.State = WasRunning; break;
            case AppStartResult.StartedBySim: e.State = WithSim; break;
            case AppStartResult.Changed: Fail(e, DidntStart, "changed", now); break;
            case AppStartResult.NeedsAdmin: Fail(e, DidntStart, "needsAdmin", now); break;
            case AppStartResult.Missing: Fail(e, DidntStart, "noFile", now); break;
            case AppStartResult.CantTell: Fail(e, CantTell, null, now); break;
            case null: Fail(e, Left, "off", now); break;
            default: Fail(e, DidntStart, "refused", now); break;
        }
    }

    /// <summary>The pilot approved an app's changed file: one more attempt, while the run still stands.</summary>
    public bool Again(string app, TimeSpan elapsed, DateTimeOffset now)
    {
        if (_stopped || Held || Find(app) is not { Tool: null, State: DidntStart, Why: "changed" } e) return false;
        (e.State, e.Why, e.TriedAt, e.Tried) = (StartingNow, null, now, elapsed);
        return true;
    }

    /// <summary>The attempt could not be saved, so nothing is started.</summary>
    public void NotRecorded(string id, DateTimeOffset now)
    {
        if (Find(id) is not { State: StartingNow } e) return;
        e.TriedAt = null;
        Fail(e, DidntStart, "notRecorded", now);
    }

    /// <summary>Nothing more is started for this flight.</summary>
    public void Stop(DateTimeOffset now)
    {
        _stopped = true;
        Held = false;
        foreach (var e in _entries)
        {
            if (e.State == Waiting) Fail(e, Left, "stopped", now);
            else if (e.State == StartingNow) Fail(e, DidntStart, "stopped", now);
        }
    }

    public Session.CommandResult Skip(ToolId tool, DateTimeOffset now) => Close(tool, "skipped", now);

    public Session.CommandResult Done(ToolId tool, DateTimeOffset now) => Close(tool, "done", now);

    private Session.CommandResult Close(ToolId tool, string how, DateTimeOffset now)
    {
        if (_entries.FirstOrDefault(e => e.Tool == tool) is not { Raised: true } e) return Session.CommandResult.NoAsk;
        if (e.ClosedHow is not null) return Session.CommandResult.AskClosed;
        if (!e.Looked) return Session.CommandResult.NoAsk;
        (e.ClosedAt, e.ClosedHow) = (now, how);
        return Session.CommandResult.Ok;
    }

    /// <summary>An open ask shows only once the program has been looked for, so none flashes up for one that runs.</summary>
    public IReadOnlyList<StartAsk> Asks() => _entries.Where(e => !Held && e.Raised && (e.ClosedHow is not null || e.Looked))
        .Select(e => new StartAsk(e.Tool!.Value, $"Start {e.Name}", Line(e), e.RaisedAt, e.ClosedAt, e.ClosedHow, e.Fact)).ToList();

    /// <param name="simNow">Whether MSFS runs, by the newest look; null when that can't be told.</param>
    public StartingView View(bool? simNow)
    {
        var sim = _entries.FirstOrDefault(e => e.Tool == ToolId.Msfs2024);
        var covers = sim is not null && !(sim.Ran && simNow == false)
            && (sim.State is Waiting or StartingNow || sim.Raised || sim.Ran);
        var pending = Held || _stopped ? null : _entries.FirstOrDefault(e => e.State is Waiting or StartingNow && e.Tool != ToolId.Msfs2024);
        var next = pending is { AfterSim: true, State: Waiting } && !_simReady ? pending : null;
        return new(Live, covers, _entries.Select(e => new StartingToolView(e.Id, e.State, e.Why, e.Tool is null ? e.Name : null, e.AfterSim)).ToList(), Held)
        {
            Sim = _halt ?? (next is null ? null : "waiting"),
            Next = (_halt is null ? next : _entries.FirstOrDefault(e => e.AfterSim && e.State == Waiting))?.Name,
        };
    }

    public StartRun Save() => new(_entries.Select(e =>
        new StartMark(e.Id, e.State, e.Why, e.TriedAt, e.RaisedAt, e.ClosedAt, e.ClosedHow, e.Fact, e.Tool is null ? e.Name : null, e.AfterSim)).ToList(), Held);

    public static string Name(ToolId tool) => tool switch
    {
        ToolId.ActiveSky => "Active Sky",
        ToolId.Msfs2024 => "MSFS 2024",
        ToolId.VPilot => "vPilot",
        ToolId.Pegasus => "Pegasus",
        _ => Setup.Tools.Id(tool),
    };

    private static string Line(Entry e) => e.State == CantTell || (e.ClosedHow is not null && e.Why is null)
        ? "wayPoint can't tell if it is running, so it started nothing. Start it if it isn't."
        : e.Why switch
        {
            "notSeen" => $"wayPoint started it, but didn't see it running within {StartingRules.Wait(e.Tool).TotalSeconds:0} s. Start it yourself.",
            "needsAdmin" => "It asks for administrator rights, which wayPoint never gives. Start it yourself.",
            "noFile" => "wayPoint can't tell where it is installed. Start it yourself.",
            "refused" => "Windows didn't start it. Start it yourself.",
            "notRecorded" => "wayPoint can't save the flight, so it started nothing. Start it yourself.",
            "off" or "unticked" => "Starting it is switched off in Flows. Start it yourself.",
            _ => "wayPoint was closed or the flight was interrupted first. Start it yourself.",
        };

    private static void Fail(Entry e, string state, string? why, DateTimeOffset now) =>
        (e.State, e.Why, e.RaisedAt) = (state, why, now);

    private static void See(Entry e, DateTimeOffset now)
    {
        if (e.Ran) return;
        if (e.State == Waiting) e.State = WasRunning;
        else
        {
            if (e.Asks && e.ClosedHow is null) (e.ClosedAt, e.ClosedHow, e.Fact) = (now, "seen", $"{e.Name} is running");
            e.State = Running;
        }
    }

    /// <summary>It holds the next one no longer: it runs, the pilot closed its ask, an app has its answer, or its wait is over.</summary>
    private static bool Settled(Entry e, TimeSpan elapsed) => e.Ran || e.ClosedHow is not null
        || (e.Tool is null && e.State is not (Waiting or StartingNow))
        || (e.Turn is { } turn && elapsed - turn >= StartingRules.Wait(e.Tool));

    /// <summary>
    /// One after the other. What is after MSFS does not go by how MSFS was started: it waits until the sim is ready.
    /// </summary>
    private void TakeTurns(TimeSpan elapsed)
    {
        foreach (var e in _entries)
        {
            if (e.Turn is null)
            {
                if (e.AfterSim && (_halt is not null || !_simReady)) return;
                e.Turn = elapsed;
            }
            if (e.Tool == ToolId.Msfs2024 || Settled(e, elapsed)) continue;
            return;
        }
    }
}
