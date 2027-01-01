using WayPoint.Core.Apps;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

/// <summary>An ask to start a program by hand. <paramref name="Closed"/> is seen, skipped or done; null while open.</summary>
public sealed record StartAsk(
    string Tool, string Title, string Line, DateTimeOffset RaisedAt, DateTimeOffset? ClosedAt, string? Closed, string? Fact);

/// <summary>
/// The one ordered run of a flight: the tools and the pilot's apps, one after the other, and those after MSFS only once it
/// is ready. Each is tried once; only a press ("Start the rest") tries one again. Single-threaded, with no clock and no IO
/// of its own: elapsed times and moments are given to it. Only tools leave an ask of their own: what became of an app is
/// told by a notice.
/// </summary>
public sealed class ToolStarting
{
    private const string Waiting = "waiting", StartingNow = "starting", Running = "running", WasRunning = "wasRunning",
        WithSim = "withSim", DidntStart = "didntStart", CantTell = "cantTell", Left = "left";

    private sealed record Entry
    {
        public required string Id;
        public required string Name;
        public string? Tool;
        public bool AfterSim;
        public bool HasOptions;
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
        /// <summary>It ran by the file, or before an interruption: it counts only once a look confirms it.</summary>
        public bool Unseen;
        /// <summary>It ran when "Start the rest" took it over, and is looked for again.</summary>
        public bool Kept;
        /// <summary>How often its path was looked for since it was started, to see it there once. In memory only.</summary>
        public int Looks;
        /// <summary>The pilot has the notice on its changed file. In memory only, as the notice is.</summary>
        public bool Noticed;
        /// <summary>wayPoint started it, or may have, and it was not found gone since. In memory only.</summary>
        public bool Started;
        /// <summary>An app that was not found: its file is there now.</summary>
        public bool FileThere;

        public bool Asks => Tool is not null && State is DidntStart or CantTell or Left;
        public bool Raised => Tool is not null && (Asks || ClosedHow is not null);
        public bool Ran => State is Running or WasRunning or WithSim;
        public bool Up => Ran && !Unseen;
        /// <summary>By the pilot, and not started by hand since.</summary>
        public bool Closed => !Ran && ClosedHow is "done" or "skipped";
        /// <summary>
        /// An app may be a launcher that ends once its real program runs: only one seen by its path, which is its fact in
        /// the file, can be told to be gone.
        /// </summary>
        public bool ByPath => Seen || ForSim;
        /// <summary>Told by its path: an app was seen under it at least once.</summary>
        public bool Seen => Tool is not null || State == WasRunning || Fact is not null;
        /// <summary>
        /// An app with start options before MSFS, as an injector is: it does its work for the MSFS that comes and ends. Gone
        /// while MSFS runs it has done it; once MSFS is closed too, it starts again with it.
        /// </summary>
        public bool ForSim => Tool is null && HasOptions && !AfterSim && State != WithSim;
        /// <summary>Its own notice asks the pilot.</summary>
        public bool HasNotice => Tool is null && Why == "changed" && Noticed;
    }

    private const string SimClosed = "closed", SimNotReady = "notReady", SimFailed = "failed";

    private List<Entry> _entries;
    /// <summary>
    /// Stored marks of programs that are not known now, as their plugin is missing, each with the id before it. Nothing is done
    /// with them; they are stored again as they were.
    /// </summary>
    private IReadOnlyList<(string? After, StartMark Mark)> _unknown = [];
    private bool _stopped;
    private TimeSpan? _looked, _lookedApps;

    /// <summary>MSFS as the run waits for it: from when its time counts, whether it was seen, and the looks it was missing in.</summary>
    private TimeSpan? _simFrom;
    private bool _simSeen, _simReady;
    /// <summary>When MSFS has to be ready at the latest; null while its time does not run.</summary>
    public DateTimeOffset? SimReadyBy { get; private set; }
    private TimeSpan? _simReadyFrom;
    private int _simGone;
    /// <summary>
    /// What is after MSFS waits for "Start the rest": MSFS was not ready in time, closed, or could not be started. One that
    /// closed or could not be started is also waited for: seen again, the run goes on by itself.
    /// </summary>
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
        new() { Id = e.Id, Name = e.Name, Tool = e.Tool, AfterSim = e.AfterSim, HasOptions = e.HasOptions, State = Waiting, RaisedAt = now };

    public string FlightId { get; }

    /// <summary>A look found it running.</summary>
    public bool Seen(string id) => Find(id)?.Fact is not null;

    /// <summary>What runs of it is wayPoint's own start, or may be.</summary>
    public bool Started(string id) => Find(id) is { Started: true };

    /// <summary>The flight's booking, plan or filing is still to be seen.</summary>
    public bool Held { get; private set; }

    /// <summary>The pilot's own press that let it go on, in this program's time: an old flight goes on by that alone.</summary>
    public DateTimeOffset? PressedAt { get; set; }

    /// <summary>The pilot pressed for the programs themselves ("Start the rest", "Start the apps anyway"), not only for the flight.</summary>
    public bool Pressed { get; set; }

    /// <summary>Something may still start by itself.</summary>
    public bool Pending => !Held && (Live || _halt is not null);

    /// <summary>The programs and the order as the settings have them now, for a run that has not been let go.</summary>
    /// <returns>Whether anything changed.</returns>
    public bool Relist(IReadOnlyList<StartEntry> entries, DateTimeOffset now)
    {
        if (!Held || _entries.Select(e => new StartEntry(e.Id, e.Name, e.Tool, e.AfterSim, e.HasOptions)).SequenceEqual(entries)) return false;
        _entries = entries.Select(e => Fresh(e, now)).ToList();
        return true;
    }

    /// <summary>Lets a held run go, judged by the settings of now. One held over a restart goes on the same way.</summary>
    public void Release(Func<string, string?> refusal, TimeSpan elapsed, DateTimeOffset now)
    {
        if (!Held) return;
        Held = false;
        Judge(refusal, elapsed, now);
    }

    private void Judge(Func<string, string?> refusal, TimeSpan elapsed, DateTimeOffset now)
    {
        foreach (var e in _entries)
            if (e.State == Waiting && refusal(e.Id) is { } why) Fail(e, Left, why, now);
        TakeTurns(elapsed);
    }

    /// <summary>
    /// The run as it was stored. A held one stays held, and so does one let go with no attempt written: nothing of it was
    /// started. Any other has stopped, until the pilot's word, and what ran is looked for before it counts.
    /// </summary>
    /// <param name="carryOn">False for a flight that was interrupted: nothing of it starts by itself.</param>
    public static ToolStarting Restore(ProgramList programs, string flightId, StartRun run, DateTimeOffset now, bool carryOn = true)
    {
        List<Entry> entries = [];
        List<(string?, StartMark Mark)> unknown = [];
        string? before = null;
        foreach (var mark in run.Tools)
        {
            var tool = programs.Has(mark.Tool) ? mark.Tool : null;
            if (tool is null && mark.Name is null) unknown.Add((before, mark));
            before = mark.Tool;
            if (tool is not null ? !programs.Startable.Contains(tool) : mark.Name is null) continue;
            var known = mark.State is Waiting or StartingNow or Running or WasRunning or WithSim or DidntStart or CantTell or Left;
            entries.Add(new()
            {
                Id = mark.Tool, Name = tool is not null ? programs.Name(tool) : mark.Name!, Tool = tool, AfterSim = mark.AfterSim, HasOptions = mark.HasOptions,
                State = known ? mark.State : Left, Why = known ? mark.Why : "stopped", TriedAt = mark.TriedAt,
                RaisedAt = mark.RaisedAt, ClosedAt = mark.ClosedAt, ClosedHow = mark.ClosedHow, Fact = mark.Fact,
                Started = mark is { TriedAt: not null, State: not (WasRunning or WithSim), Why: null or "notSeen" or "stopped" or "interrupted" },
            });
        }
        var restored = new ToolStarting(flightId, entries) { _unknown = unknown };
        var untouched = entries.Count > 0 && entries.All(e => e.TriedAt is null && e.ClosedHow is null
            && (e.State == Waiting || e is { State: Left, Why: "off" or "unticked" or "noFile" }))
            && unknown.All(u => u.Mark is { TriedAt: null, ClosedHow: null });
        if (carryOn && (run.Held || untouched))
        {
            restored.Held = true;
            foreach (var e in entries) Anew(e);
            return restored;
        }
        restored.Stop(now);
        foreach (var e in entries) e.Unseen = e.Ran;
        return restored;
    }

    public bool Live => !_stopped && _entries.Any(e => e.State == StartingNow || (e.State == Waiting && !(_halt is not null && e.AfterSim)));

    public string? StateOf(string id) => Find(id)?.State;

    /// <summary>An attempt at this program is still wanted.</summary>
    public bool Wants(string id) => !Held && !_stopped && StateOf(id) == StartingNow;

    /// <summary>The run still brings this program by itself, or has its own question about it.</summary>
    public bool Brings(string id, Func<string, string?>? refusal) => Find(id) is { } e
        && (e.State is Waiting or StartingNow ? Held || Pending : e.Asks && e.ClosedHow is null && !Off(e, refusal));

    private Entry? Find(string id) => _entries.FirstOrDefault(e => e.Id == id);

    private Entry? Sim => _entries.FirstOrDefault(e => e.Tool == ProgramList.Sim);

    /// <summary>MSFS is gone: what ran beside it may have been closed with it, so it is looked for again.</summary>
    private bool SimGone => Sim is { State: Left, Why: "gone", Closed: false };

    private bool WaitsForSim => !_stopped && _halt is null && _entries.Any(e => e.AfterSim && e.State == Waiting);

    /// <summary>The tools to look for now; none while it is not time, or nothing is left to watch.</summary>
    public IReadOnlyList<string> Look(TimeSpan elapsed)
    {
        if (Held) return [];
        var live = Live;
        var watched = _entries.Where(e => e.Tool is not null && (live || e.Unseen || (e.Ran && SimGone) || (_halt is not null && e.State == Waiting) || (e.Asks && (e.ClosedHow is null || !e.Looked))))
            .Select(e => e.Tool!).ToList();
        // Looked for also when it is not in the run: what comes after it waits for it all the same.
        if ((WaitsForSim || _halt is SimClosed or SimFailed || _entries.Any(e => e.ForSim && e.Unseen)) && !watched.Contains(ProgramList.Sim)) watched.Add(ProgramList.Sim);
        // A run of apps alone is stepped with the same look.
        if (live && watched.Count == 0) watched.Add(ProgramList.Sim);
        if (watched.Count == 0) return [];
        var every = live ? StartingRules.LiveEvery : StartingRules.OpenAskEvery;
        // A turn is about a second apart, so a pace is met a little early rather than a turn late.
        if (_looked is { } last && elapsed - last < every - TimeSpan.FromMilliseconds(500)) return [];
        _looked = elapsed;
        return watched;
    }

    /// <summary>The pilot's apps to look for by their path now: at once what ran before this wayPoint saw it, and now and then what is missing.</summary>
    public IReadOnlyList<string> LookApps(TimeSpan elapsed)
    {
        if (Held) return [];
        var watched = _entries.Where(e => e.Tool is null && !e.Closed && (e.Unseen || (e.Ran && e.ByPath && SimGone)
            || (e.State == Running && !e.Seen && e.Looks < StartingRules.PathLooks) || e.State is DidntStart or CantTell or Left
            || (_halt is not null && e.AfterSim && e.State == Waiting))).ToList();
        if (watched.Count == 0 || (!watched.Any(e => e.Unseen) && _lookedApps is { } last
            && elapsed - last < StartingRules.OpenAskEvery - TimeSpan.FromMilliseconds(500))) return [];
        _lookedApps = elapsed;
        return watched.Select(e => e.Id).ToList();
    }

    /// <summary>Takes one look and gives at most one program to start now.</summary>
    /// <param name="refusal">From the settings of now, so a switch turned off stops what has not started.</param>
    /// <param name="busy">Programs still on their way out: neither looked at nor started.</param>
    /// <param name="simLinked">SimConnect has accepted wayPoint.</param>
    /// <param name="apps">What became of <see cref="LookApps"/>.</param>
    public StartEntry? Step(IReadOnlyDictionary<string, bool?> running, Func<string, string?> refusal, IReadOnlySet<string> busy,
        bool simLinked, TimeSpan elapsed, DateTimeOffset now, IReadOnlyDictionary<string, bool?>? apps = null)
    {
        if (Held) return null;
        var simRuns = SimRuns(running, simLinked);
        foreach (var e in _entries)
        {
            if (!(e.Unseen || (e.Ran && e.ByPath && SimGone)) || busy.Contains(e.Id)) continue;
            if (e.Tool is { } t ? !running.TryGetValue(t, out var still) : apps is null || !apps.TryGetValue(e.Id, out still)) continue;
            var (unseen, kept) = (e.Unseen, e.Kept);
            e.Unseen = e.Kept = false;
            if (still == true || (kept && !e.ByPath)) continue;
            if (e.ForSim && simRuns != false)
            {
                // Told once MSFS is: until then it stays unseen. Beside a running MSFS it has started, whether or not it can be told to run.
                if (simRuns is null) (e.Unseen, e.Kept) = (unseen, kept);
                else if (still == false) e.State = Running;
                continue;
            }
            if (unseen && (still is null || !e.ByPath))
            {
                Fail(e, CantTell, null, now);
                e.Looked = true;
            }
            // Only MSFS is started again unasked, as the others wait for it, and what works for it. What else is gone is asked for first.
            else if (still == false && kept && (e.Tool == ProgramList.Sim || e.ForSim))
            {
                Anew(e);
                e.Started = false;
                // It starts before MSFS again: a turn given while it counted as running is given out anew.
                if (e.ForSim) foreach (var w in _entries.Where(w => w.State == Waiting)) w.Turn = null;
            }
            else if (still == false) Gone(e, now);
        }
        foreach (var e in _entries)
        {
            if (busy.Contains(e.Id)) continue;
            if (e.Tool is { } tool ? !running.TryGetValue(tool, out var seen) : apps is null || !apps.TryGetValue(e.Id, out seen)) continue;
            e.Looked = true;
            if (e.Tool is null && e.State == Running) e.Looks++;
            if (seen == true) See(e, now);
        }
        // MSFS was opened again without it: beside a running MSFS it is neither asked for nor started.
        if (simRuns == true)
            foreach (var e in _entries.Where(e => e is { ForSim: true, State: Left, Why: "gone", ClosedHow: null })) (e.State, e.Why) = (Running, null);
        if (running.TryGetValue(ProgramList.Sim, out var sim) && !busy.Contains(ProgramList.Sim)) SeeSim(sim, simLinked, elapsed, now);
        if (_simReadyFrom != _simFrom)
            (_simReadyFrom, SimReadyBy) = (_simFrom, _simFrom is { } from ? now + StartingRules.SimReady - (elapsed - from) : null);
        StartEntry? start = null;
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            TakeTurns(elapsed);
            if (e.State == StartingNow && e.Tool is not null && elapsed - e.Tried >= StartingRules.Wait(e.Tool)) Unsure(e, "notSeen", now);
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
                // One that ran before is gone: while this one comes up it is not taken for closed.
                if (e.Tool == ProgramList.Sim) (_simFrom, _simSeen, _simGone) = (elapsed, false, 0);
                start = new(e.Id, e.Name, e.Tool, e.AfterSim, e.HasOptions) { Pressed = Pressed };
            }
        }
        TakeTurns(elapsed);
        // The press is used up: what starts again by itself later has none behind it.
        if (_entries.All(e => e.State != Waiting)) Pressed = false;
        return start;
    }

    /// <summary>
    /// Whether MSFS runs, for what works for it: by this look, else by what is known of it. One the pilot answered for counts
    /// as running: nothing is started for it any more. Null while it can't be told.
    /// </summary>
    private bool? SimRuns(IReadOnlyDictionary<string, bool?> running, bool linked)
    {
        var looked = running.TryGetValue(ProgramList.Sim, out var now);
        if (now == true || (linked && now != false) || Sim is { Closed: true }) return true;
        return looked ? now : Sim is { Up: true } ? true : SimGone ? false : null;
    }

    /// <summary>MSFS is ready once its process runs and SimConnect has accepted wayPoint.</summary>
    private void SeeSim(bool? running, bool linked, TimeSpan elapsed, DateTimeOffset now)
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
        // Opened again by the pilot: the run waits for it to be ready, and goes on.
        if (_halt is SimClosed or SimFailed && (running == true || ready)) (_halt, _simFrom, _simGone) = (null, elapsed, 0);
        // The pilot says it runs: it has its time to get ready as well.
        if (WaitsForSim && Sim is { Closed: true }) _simFrom ??= elapsed;
        if (!WaitsForSim || !BeforeIsSettled(elapsed)) return;
        // What waits for MSFS starts minutes after the press: the pilot is in the sim by then.
        if (!ready) Pressed = false;
        if (_simGone >= StartingRules.SimGoneLooks)
        {
            _halt = SimClosed;
            if (Sim is { Ran: true } gone) Gone(gone, now);
        }
        else if (!ready && running != true && Sim is { Closed: false } sim
            && sim is { State: CantTell } or { State: DidntStart or Left, Why: "needsAdmin" or "noFile" or "refused" or "notRecorded" or "notSeen" }) _halt = SimFailed;
        else if (!ready && _simFrom is { } from && elapsed - from >= StartingRules.SimReady) _halt = SimNotReady;
    }

    private bool BeforeIsSettled(TimeSpan elapsed) =>
        _entries.Where(e => !e.AfterSim && e.Tool != ProgramList.Sim).All(e => Settled(e, elapsed));

    /// <summary>MSFS as the poll of the local tools sees it, once the run has nothing left to look for: it may be closed again.</summary>
    /// <returns>Whether it is gone now.</returns>
    public bool SimPolled(bool? running, DateTimeOffset now)
    {
        if (Held || Live || Sim is not { Up: true } sim) return false;
        _simGone = running == false ? _simGone + 1 : 0;
        if (_simGone < StartingRules.SimGoneLooks) return false;
        Gone(sim, now);
        return true;
    }

    private static void Gone(Entry e, DateTimeOffset now)
    {
        Fail(e, Left, "gone", now);
        (e.ClosedAt, e.ClosedHow, e.Fact, e.Looked, e.Started) = (null, null, null, true, false);
    }

    private static void Anew(Entry e) =>
        (e.State, e.Why, e.Turn, e.ClosedAt, e.ClosedHow, e.Fact, e.Looked, e.Unseen, e.Noticed, e.FileThere, e.Looks) = (Waiting, null, null, null, null, null, false, false, false, false, 0);

    /// <summary>Switched off in Flows now: it is not one that should run. While the settings are unread, as it was judged.</summary>
    private static bool Off(Entry e, Func<string, string?>? refusal) => (refusal is null ? e.Why : refusal(e.Id)) is "off" or "unticked";

    /// <summary>
    /// It should run, was not seen running, wayPoint is not at it and the pilot has not closed it. It counts only once
    /// it was looked for, so none flashes up that runs.
    /// </summary>
    private bool Missing(Entry e, Func<string, string?>? refusal) => !Held && !Off(e, refusal) && !e.Closed
        && (e.State == Waiting ? _halt is not null && e.AfterSim : e.State is DidntStart or CantTell or Left && e.Looked);

    /// <summary>Missing, and another try may end differently.</summary>
    private bool Startable(Entry e, Func<string, string?>? refusal) => Missing(e, refusal) && refusal?.Invoke(e.Id) is null && e.Why != "needsAdmin"
        && !e.HasNotice && !(e.Tool is null && e.Why == "noFile" && !e.FileThere) && !Follows(e, refusal);

    /// <summary>It waits for an MSFS that only the pilot can start, and goes on by itself after that.</summary>
    private bool Follows(Entry e, Func<string, string?>? refusal) =>
        _halt == SimFailed && e.AfterSim && e.State == Waiting && Sim is { } sim && !Startable(sim, refusal);

    /// <summary>
    /// "Start the rest": a run in which everything missing starts in the order of now, as at first, looked for before its
    /// turn. This one stays as it is, for when the press can't be saved.
    /// </summary>
    /// <param name="entries">The flow of now: what is new in it is started too, what is gone from it is left out.</param>
    /// <returns>Null when nothing is missing that wayPoint may start, or it is still at work.</returns>
    public ToolStarting? Rest(IReadOnlyList<StartEntry> entries, Func<string, string?> refusal, TimeSpan elapsed, DateTimeOffset now)
    {
        if (Held || Live || !_entries.Any(e => Startable(e, refusal))) return null;
        var next = new ToolStarting(FlightId, entries.Select(n =>
        {
            if (Find(n.Id) is not { } e) return Fresh(n, now);
            var copy = e with { AfterSim = n.AfterSim, HasOptions = n.HasOptions };
            // What waits for an MSFS of the pilot's keeps waiting, for this run to see.
            if (Startable(e, refusal) || Follows(e, refusal)) Anew(copy);
            else
            {
                // What stays as it is holds up none of the others; what ran may be gone since it was last looked for.
                copy.Turn = elapsed - StartingRules.Wait(e.Tool);
                copy.Unseen = copy.Kept = copy.Ran;
            }
            return copy;
        }).ToList());
        next._unknown = _unknown;
        // Its time counts from the press, also when this run does not start MSFS itself.
        (next.PressedAt, next.Pressed) = (now, true);
        (next._simFrom, next._simSeen) = (elapsed, next.Sim is { Ran: true });
        next.Judge(refusal, elapsed, now);
        return next;
    }

    /// <summary>
    /// "They run already" or "Not this time", for all that is missing. What follows an MSFS of the pilot's is not said to
    /// run: it waits for it, unless the pilot wants none of it.
    /// </summary>
    public Session.CommandResult CloseRest(string how, Func<string, string?> refusal, DateTimeOffset now)
    {
        var missing = Live ? [] : _entries.Where(e => Missing(e, refusal) && !e.HasNotice).ToList();
        var follow = missing.Where(e => Follows(e, refusal)).ToList();
        if (missing.Count == follow.Count) return Session.CommandResult.NoAsk;
        if (how == "done") missing.RemoveAll(follow.Contains);
        foreach (var e in missing)
        {
            if (e.State == Waiting) Fail(e, Left, _halt == SimClosed ? SimClosed : SimNotReady, now);
            (e.ClosedAt, e.ClosedHow) = (now, how);
        }
        GoOn();
        return Session.CommandResult.Ok;
    }

    /// <summary>The halt is answered: what still waits waits for MSFS.</summary>
    private void GoOn()
    {
        if (_halt is not null) (_halt, _simFrom, _simSeen, _simGone) = (null, null, false, 0);
    }

    /// <summary>The pilot's apps with a question on their changed file now. One whose question went away may be tried again.</summary>
    public void NoticesAre(IReadOnlySet<string> apps)
    {
        foreach (var e in _entries.Where(e => e.Tool is null)) e.Noticed = apps.Contains(e.Id);
    }

    /// <summary>The files of these apps are there.</summary>
    public void FilesThere(IReadOnlySet<string> apps)
    {
        foreach (var e in _entries.Where(e => e.Tool is null && e.Why == "noFile")) e.FileThere = apps.Contains(e.Id);
    }

    /// <summary>The pilot said no to an app's changed file: it is not started for this flight.</summary>
    public void LeaveApp(string app, DateTimeOffset now)
    {
        if (Find(app) is { Tool: null, State: DidntStart, Why: "changed" } e) (e.ClosedAt, e.ClosedHow) = (now, "skipped");
    }

    public void Answered(string tool, StartResult result, DateTimeOffset now)
    {
        if (_entries.FirstOrDefault(e => e.Tool == tool) is not { State: StartingNow } e) return;
        switch (result)
        {
            case StartResult.Started: e.Started = true; break;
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
        // The attempt looked for it.
        e.Looked = true;
        switch (result)
        {
            case AppStartResult.Started: (e.State, e.Started) = (Running, true); break;
            case AppStartResult.AlreadyRunning: e.State = WasRunning; break;
            case AppStartResult.StartedBySim: e.State = WithSim; break;
            case AppStartResult.Changed:
                Fail(e, DidntStart, "changed", now);
                e.Noticed = true;
                break;
            case AppStartResult.NeedsAdmin: Fail(e, DidntStart, "needsAdmin", now); break;
            case AppStartResult.Missing: Fail(e, DidntStart, "noFile", now); break;
            case AppStartResult.BadOptions: Fail(e, DidntStart, "badOptions", now); break;
            case AppStartResult.CantTell: Fail(e, CantTell, null, now); break;
            case null: Fail(e, Left, "off", now); break;
            default: Fail(e, DidntStart, "refused", now); break;
        }
    }

    /// <summary>The pilot approved an app's changed file, or wants Windows' prompt again: one more attempt, while the run still stands.</summary>
    public bool Again(string app, TimeSpan elapsed, DateTimeOffset now)
    {
        if (_stopped || Held || Find(app) is not { Tool: null, State: DidntStart, Why: "changed" or "needsAdmin" } e) return false;
        (e.State, e.Why, e.TriedAt, e.Tried, PressedAt) = (StartingNow, null, now, elapsed, now);
        return true;
    }

    /// <summary>The attempt could not be saved, so nothing is started.</summary>
    public void NotRecorded(string id, DateTimeOffset now)
    {
        if (Find(id) is not { State: StartingNow } e) return;
        (e.TriedAt, e.Looked) = (null, true);
        Fail(e, DidntStart, "notRecorded", now);
    }

    /// <summary>Nothing more is started by itself for this flight.</summary>
    /// <param name="why">stopped: wayPoint closed; interrupted: the flight was; late: its off-block time is long past; old: its Dispatch is.</param>
    public void Stop(DateTimeOffset now, string why = "stopped")
    {
        _stopped = true;
        Held = false;
        _halt = null;
        foreach (var e in _entries)
        {
            if (e.State == Waiting) Fail(e, Left, why, now);
            else if (e.State == StartingNow) Unsure(e, why, now);
            if (why == "interrupted") e.Unseen = e.Ran;
        }
    }

    public Session.CommandResult Skip(string tool, DateTimeOffset now) => Close(tool, "skipped", now);

    public Session.CommandResult Done(string tool, DateTimeOffset now) => Close(tool, "done", now);

    private Session.CommandResult Close(string tool, string how, DateTimeOffset now)
    {
        if (_entries.FirstOrDefault(e => e.Tool == tool) is not { Raised: true } e) return Session.CommandResult.NoAsk;
        if (e.ClosedHow is not null) return Session.CommandResult.AskClosed;
        if (!e.Looked) return Session.CommandResult.NoAsk;
        (e.ClosedAt, e.ClosedHow) = (now, how);
        // The same answer as to the one ask: what follows MSFS waits for it, or is left out with it.
        if (tool == ProgramList.Sim && _halt == SimFailed)
        {
            if (how == "skipped")
                foreach (var f in _entries.Where(f => f.AfterSim && f.State == Waiting))
                {
                    Fail(f, Left, SimNotReady, now);
                    (f.ClosedAt, f.ClosedHow) = (now, how);
                }
            GoOn();
        }
        return Session.CommandResult.Ok;
    }

    /// <summary>An open ask shows only once the program has been looked for, so none flashes up for one that runs.</summary>
    /// <param name="refusal">From the settings of now: one switched off is not asked for.</param>
    public IReadOnlyList<StartAsk> Asks(Func<string, string?>? refusal = null) => _entries
        .Where(e => !Held && e.Raised && (e.ClosedHow is not null || (e.Looked && !Off(e, refusal))))
        .Select(e => new StartAsk(e.Tool!, $"Start {e.Name}", $"{Reason(e)} {(e.State == CantTell ? "Start it if it isn't." : Yourself(e))}", e.RaisedAt, e.ClosedAt, e.ClosedHow, e.Fact)).ToList();

    /// <summary>The one ask for all that is missing, once the run has ended: what it is and why. Null when nothing is.</summary>
    public (string Title, string Line, bool CanStart, DateTimeOffset RaisedAt)? RestAsk(Func<string, string?> refusal)
    {
        var all = Live ? [] : _entries.Where(e => Missing(e, refusal)).ToList();
        // What follows MSFS by itself, and what has a question of its own, are told of beside the others.
        var follow = all.Where(e => Follows(e, refusal)).ToList();
        var missing = all.Where(e => !e.HasNotice && !follow.Contains(e)).ToList();
        if (missing.Count == 0) return null;
        string?[] beside = [.. all.Where(e => e.HasNotice).Select(e => $"{e.Name} changed. Answer its notice."),
            follow.Count == 0 ? null : $"{Names(follow)} {(follow.Count == 1 ? "starts" : "start")} by {(follow.Count == 1 ? "itself" : "themselves")} once MSFS is ready."];
        string Said(params string?[] parts) => string.Join(" ", parts.Concat(beside).Where(s => !string.IsNullOrEmpty(s)));
        var rest = missing.Where(e => Startable(e, refusal)).ToList();
        var raised = missing.Min(e => e.RaisedAt);
        // Each that wayPoint can't start says why it can't.
        var own = string.Join(" ", missing.Except(rest).Select(e => $"{e.Name}: {Reason(e)}"));
        if (rest.Count == 0)
            return ($"Start {Names(missing)}", Said(missing.Count == 1 ? $"{Reason(missing[0])} {Yourself(missing[0])}" : $"{own} Start them yourself."), false, raised);
        var why = _halt == SimClosed ? "MSFS closed."
            : _halt == SimNotReady ? "MSFS was not ready in time."
            : _halt == SimFailed && rest.Contains(Sim!) ? $"MSFS 2024: {Reason(Sim!)}"
            // Switched on or found since: what held it back then is over.
            : rest.Count == 1 ? rest[0].Why is "off" or "unticked" or "noFile" ? null : Reason(rest[0])
            : rest.Any(e => e.Why == "stopped") ? "wayPoint closed before it was done."
            : rest.Any(e => e.Why == "interrupted") ? "The flight was interrupted before wayPoint was done."
            : rest.Find(e => e.Why is "late" or "old") is { } past ? Reason(past)
            : rest.All(e => e.Why == "gone") ? "They ran before and are not running now." : null;
        return ("Start the rest", Said($"Still to start: {Names(rest)}.", why, own), true, raised);
    }

    private static string Names(List<Entry> entries)
    {
        var names = entries.Select(e => e.Name).ToList();
        return names.Count == 1 ? names[0] : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";
    }

    /// <param name="refusal">From the settings of now: a program switched off since does not count.</param>
    public StartingView View(Func<string, string?>? refusal = null)
    {
        // Switched off in Flows, MSFS is the pilot's to start: the page asks for it.
        var covers = Sim is { } sim && (sim.Ran || (!Off(sim, refusal) && (sim.State is Waiting or StartingNow || sim.Raised)));
        var pending = Held || _stopped ? null : _entries.FirstOrDefault(e => e.State is Waiting or StartingNow && e.Tool != ProgramList.Sim);
        var next = pending is { AfterSim: true, State: Waiting } && !_simReady ? pending : null;
        var should = _entries.Where(e => !Off(e, refusal) && !e.Closed).ToList();
        return new(Live, covers, _entries.Select(e => new StartingToolView(e.Id, e is { Unseen: true, Kept: false } ? CantTell : e.State, e.Why, e.Tool is null ? e.Name : null, e.AfterSim, e.HasOptions)).ToList(), Held)
        {
            Sim = _halt == SimFailed ? null : _halt ?? (next is null ? null : "waiting"),
            Next = (_halt is null ? next : _entries.FirstOrDefault(e => e.AfterSim && e.State == Waiting))?.Name,
            Up = should.Count(e => e.Up), Of = should.Count,
            // What goes on by itself once the pilot has started MSFS is not the pilot's to start.
            Missing = should.Where(e => Missing(e, refusal) && !Follows(e, refusal)).Select(e => e.Id).ToList(),
            CanRest = !Held && !Live && should.Any(e => Startable(e, refusal)),
            Closed = _entries.Count(e => !Off(e, refusal) && e.Closed), LeftOut = _entries.Count(e => Off(e, refusal)),
        };
    }

    public StartRun Save()
    {
        var marks = _entries.Select(e =>
            new StartMark(e.Id, e.State, e.Why, e.TriedAt, e.RaisedAt, e.ClosedAt, e.ClosedHow, e.Fact, e.Tool is null ? e.Name : null, e.AfterSim, e.HasOptions)).ToList();
        foreach (var (after, mark) in _unknown)
        {
            if (marks.Any(m => m.Tool == mark.Tool)) continue;
            var at = marks.FindIndex(m => m.Tool == after);
            marks.Insert(after is null ? 0 : at < 0 ? marks.Count : at + 1, mark);
        }
        return new(marks, Held);
    }

    private static string Yourself(Entry e) => e is { Why: "notSeen", State: not CantTell } ? "Start it if it has no window." : "Start it yourself.";

    private static string Reason(Entry e) => e.State == CantTell || (e.ClosedHow is not null && e.Why is null)
        ? "wayPoint doesn't know if it is running, so it started nothing."
        : e.Why switch
        {
            "notSeen" => "wayPoint started it but can't see it.",
            "needsAdmin" => "It asks for administrator rights, which wayPoint never gives.",
            "noFile" => "wayPoint doesn't know where it is installed.",
            "refused" => "Windows didn't start it.",
            "badOptions" => StartOptions.Refused,
            "notRecorded" => "wayPoint can't save the flight, so it started nothing.",
            // In Flows its start, or in Settings, Plugins its use.
            "off" or "unticked" => "It was switched off when the others started.",
            "interrupted" => "The flight was interrupted before wayPoint started this.",
            "late" => "The off-block time was more than 12 hours ago.",
            "old" => "This flight was started more than 12 hours ago.",
            "gone" => "It ran before and is not running now.",
            "closed" => "MSFS closed before wayPoint started this.",
            "notReady" => "MSFS was not ready in time.",
            "changed" => "Its file has changed, and wayPoint asks before it starts it.",
            _ => e.State == DidntStart ? "wayPoint closed while it started this." : "wayPoint closed before it started this.",
        };

    private static void Fail(Entry e, string state, string? why, DateTimeOffset now) =>
        (e.State, e.Why, e.RaisedAt) = (state, why, now);

    /// <summary>Its start was made or may have been, and it was not seen running.</summary>
    private static void Unsure(Entry e, string why, DateTimeOffset now)
    {
        e.Started = true;
        Fail(e, DidntStart, why, now);
    }

    private static void See(Entry e, DateTimeOffset now)
    {
        if (e.Tool is null) e.Fact = $"{e.Name} is running";
        if (e.Ran) return;
        if (e.State == StartingNow) e.Started = true;
        if (e.State == Waiting) e.State = WasRunning;
        else
        {
            if (e.Asks && e.ClosedHow is null) (e.ClosedAt, e.ClosedHow, e.Fact) = (now, "seen", $"{e.Name} is running");
            e.State = Running;
        }
    }

    /// <summary>It holds the next one no longer: it runs, it is switched off, the pilot closed its ask, an app has its answer, or its wait is over.</summary>
    private static bool Settled(Entry e, TimeSpan elapsed) => e.Ran || e.ClosedHow is not null || e is { State: Left, Why: "off" or "unticked" }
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
            if (e.Tool == ProgramList.Sim || Settled(e, elapsed)) continue;
            return;
        }
    }
}
