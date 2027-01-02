using WayPoint.Core.Plugins.Contracts;
using System.Threading.Channels;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Closing;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>What the plan flow needs beside the session. Without it the worker is Step 2's.</summary>
public sealed record WorkerPlans(PlanReader Reader, Core.Plugins.ILoopback Loopback, IProgramWatch Watch, IUrlOpener Opener, SetupService Setup)
{
    /// <summary>wayPoint started itself again after a crash: the apps that start with it had their start, and one that is closed was closed since.</summary>
    public bool CameBack { get; init; }
    /// <summary>The flying network with this id; null for one that is not in use. Without it no network is read.</summary>
    public Func<string, INetworkSource?>? Networks { get; init; }
    /// <summary>The program with this id that gives the sim its weather; without one there is none to read.</summary>
    public Func<string?, Core.Plugins.Filled<Core.Plugins.Contracts.ISimWeather>?>? Sky { get; init; }
    /// <summary>The forecast and the warnings of the real world, of this plugin; without it there are none.</summary>
    public Func<string?, Core.Plugins.Filled<Core.Plugins.Contracts.IForecast>?>? RealWeather { get; init; }
    public INetworkConnector? Connector { get; init; }
    public Action<DateTimeOffset>? NetworkStarted { get; init; }
    public IInstalledAircraft? Installed { get; init; }
    /// <summary>Each follows its flights in the log of its own tracker. Without the flight's nothing is known of that.</summary>
    public IReadOnlyList<WayPoint.Core.Tracking.FlightTracking> Tracking { get; init; } = [];
    public IPlanHandOver? HandOver { get; init; }
    public WayPoint.Core.Booking.IBookingHandOver? Booking { get; init; }
    /// <summary>Filing in wayPoint's own window. Without it the ask opens the browser, as before.</summary>
    public IFilingHandOver? Filing { get; init; }
    /// <summary>Reads the airline's flights and aircraft; without it there are no lists.</summary>
    public WayPoint.Core.Booking.Lists.AirlineListWindow? Lists { get; init; }
    /// <summary>Moves the pilot by jumpseat; without it there is none.</summary>
    public WayPoint.Core.Booking.JumpseatWindow? Jumpseat { get; init; }
    /// <summary>The one press whose result is not known yet.</summary>
    public WayPoint.Core.Booking.JumpseatPressFile? JumpseatPress { get; init; }
    /// <summary>Reads the airline's events and focus airports, once an evening; without it there are none.</summary>
    public WayPoint.Core.Events.AirlineEventsWindow? Events { get; init; }
    /// <summary>The session checks and the sign-in window. Without it nothing is ever checked.</summary>
    public WayPoint.Core.Pages.SiteSessions? Sessions { get; init; }
    /// <summary>The windows of the plugins, which ask here for the airline's address.</summary>
    public WayPoint.Core.Plugins.PluginPages? OwnPages { get; init; }
    /// <summary>How long after the booking page the plan is read: the airline made it within about 15 s, seen once.</summary>
    public TimeSpan BookedWait { get; init; } = TimeSpan.FromSeconds(20);
    public AircraftMemoryFile? Aircraft { get; init; }
    /// <summary>The planner's public airframe list; without it only its default is offered.</summary>
    public ProfileShelf? Profiles { get; init; }
    /// <summary>The pilot's saved airframes, from one start to the next.</summary>
    public SavedAirframesFile? Airframes { get; init; }
    /// <summary>Where the airline had the pilot when its page was last read.</summary>
    public WayPoint.Core.Booking.AirlineAirportFile? AirlineAirport { get; init; }
    /// <summary>The limits of every call outside; null where none is made.</summary>
    public WayPoint.Core.Outside.OutsideCalls? Outside { get; init; }
    /// <summary>Real time for the planner's page after Dispatch and for the worker's own rounds: never the sim's or a replay's, which can stand still.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;
    /// <summary>The longest the scan of the installed aircraft may take before it says "can't tell".</summary>
    public TimeSpan ScanCap { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>Closing the tools once the sim has gone. Without it nothing is ever asked to close.</summary>
    public ClosingParts? Closing { get; init; }
    /// <summary>Starting the tools after Start. Without it nothing is ever started.</summary>
    public StartingParts? Starting { get; init; }
    /// <summary>Pressing in the tracker's window. Without it nothing is ever pressed.</summary>
    public HandlingParts? Handling { get; init; }
    /// <summary>Bringing a tool's window forward. Without it opening the tracker finds nothing.</summary>
    public WayPoint.Core.Starting.IAppFront? Front { get; init; }
    /// <summary>Connecting the client through wayPoint's plugin. Without it nothing is ever sent.</summary>
    public ClientParts? Client { get; init; }
    /// <summary>The pilot's apps. Without it none is ever scanned for, started or closed.</summary>
    public AppsService? Apps { get; init; }
    /// <summary>Which wayPoint of this PC acts. Without it this one does, whatever else runs.</summary>
    public HandParts? Hand { get; init; }
}

public sealed record ProfileChoice(string Id, string Name);

/// <param name="State">ready, or cantRead: the planner's list is not there, and only its default is sure.</param>
/// <param name="Remembered">What was sent last for this aircraft, "default" among it; null when nothing was, or it is no longer offered.</param>
/// <param name="ReadAt">When the planner gave its list.</param>
/// <param name="Limit">With cantRead: why wayPoint may not ask now, and from when it may.</param>
/// <param name="LimitSeconds">How long that still is; null where no time can be told, as of a plugin that is not in use.</param>
public sealed record ProfilesView(string State, IReadOnlyList<ProfileChoice> Listed, IReadOnlyList<ProfileChoice> Saved, string? Remembered,
    DateTimeOffset? ReadAt, string? Limit, int? LimitSeconds);

/// <param name="Executable">The only program file of a tool that may be asked, or null.</param>
/// <param name="Guards">The plugins that may hold their own program back.</param>
/// <param name="Clock">Real time, never the replay's: the 30 s are the pilot's.</param>
/// <param name="NewRound">Told the closing round before its tools and apps are asked: Windows' question is asked once per round.</param>
public sealed record ClosingParts(
    IProgramWatch Watch, IToolCloser Closer, Func<string, string?> Executable, IReadOnlyList<Core.Plugins.Filled<Core.Plugins.Contracts.IClosingGuard>> Guards, TimeProvider Clock,
    Action<int>? NewRound = null);

/// <summary>The only caller of the session: signals, the 1 s tick and commands go through one channel.</summary>
public sealed partial class SessionWorker : IAsyncDisposable, ISessionCommands
{
    private const int PollSeconds = 5;

    private delegate void Work(FlightSession session, DateTimeOffset now);

    private readonly Channel<Work> _work = Channel.CreateUnbounded<Work>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _stop = new();
    private readonly FlightSession _session;
    private readonly ISimSource _source;
    private readonly SnapshotHub _hub;
    private readonly Action<string>? _log;
    private readonly WorkerPlans? _plans;
    private readonly List<Task> _reads = [];
    private CancellationTokenSource _flightReads = new();
    private int _generation;
    private string? _reading;
    private readonly List<ReadReason> _held = [];
    private Task _sourceTask = Task.CompletedTask;
    private Task _forward = Task.CompletedTask;
    private Task _ticks = Task.CompletedTask;
    private Task _polls = Task.CompletedTask;
    private Task _network = Task.CompletedTask;
    private Task _skyLoop = Task.CompletedTask, _realWeatherLoop = Task.CompletedTask;
    private Task _closingLoop = Task.CompletedTask;
    /// <summary>Used on the session's channel only, so "Keep them open" and the closing can't cross.</summary>
    private readonly ToolClosing _closing = new();
    /// <summary>One look at a time, so an older reading is never applied after a newer one.</summary>
    private readonly SemaphoreSlim _closingTurn = new(1, 1);
    /// <summary>The waits for asked tools; no turn waits for them.</summary>
    private readonly System.Collections.Concurrent.ConcurrentBag<Task> _closes = [];
    /// <summary>What each guard was asked last. Used in a closing turn only.</summary>
    private readonly Dictionary<string, Task> _guardsAsked = [];
    private readonly long _closingFrom;
    /// <summary>The program's, not a flight's. Used on the session's channel only.</summary>
    /// <summary>By the network's id: one is not held back by another.</summary>
    private readonly Dictionary<string, NetworkPace> _paces = [];

    private NetworkPace PaceOf(string network)
    {
        if (!_paces.TryGetValue(network, out var pace)) _paces[network] = pace = new(_plans?.Networks?.Invoke(network)?.ReadEvery);
        return pace;
    }
    private Task _loop = Task.CompletedTask;
    /// <summary>Not waited for when stopping: a hung read must not hold the program.</summary>
    private Task _scan = Task.CompletedTask;

    public SessionWorker(FlightSession session, ISimSource source, SnapshotHub hub, Action<string>? log = null, WorkerPlans? plans = null)
    {
        (_session, _source, _hub, _log, _plans) = (session, source, hub, log, plans);
        _generation = session.Generation;
        _closingFrom = plans?.Closing?.Clock.GetTimestamp() ?? 0;
        _startingFrom = plans?.Starting?.Clock.GetTimestamp() ?? 0;
        _handlingFrom = plans?.Handling?.Clock.GetTimestamp() ?? 0;
        _clientFrom = plans?.Client?.Clock.GetTimestamp() ?? 0;
        if (plans is { Apps: not null, CameBack: false }) _appStarts.WayPointStarted();
        if (plans is not null)
        {
            plans.Opener.Airline = () => plans.Setup.Of(session.AirlineId).Site;
            session.ToolsFound(plans.Setup.Found);
            session.Remember(plans.Aircraft?.Load() ?? AircraftMemory.Empty);
            if (plans.Connector is not null) session.Connector = plans.Connector;
            if (plans.Client is { } client)
            {
                plans.Setup.PluginSpeaks = () => client.Link.Speaks;
                client.Link.Allowed = _ => plans.Setup.Of(client.Of ?? plans.Setup.Pilots.Client).On(SettingUse.Connect);
                WireMessages(client);
            }
            if (plans.Handling is { } handling) handling.Window.Allowed = action => SwitchedOn(plans, session.TrackerId, action);
            if (plans.HandOver is not null) session.HandOver = plans.HandOver;
            plans.Setup.Changed = () => _work.Writer.TryWrite((s, now) =>
            {
                s.ToolsFound(plans.Setup.Found);
                s.BindNetwork(now);
                ForgetSessions();
            });
            // One save at a time, so this is counted by one thread.
            plans.Setup.TicksTaken = tools =>
            {
                if (tools.Any(session.Trackers.Contains)) _trackerTaken++;
                _work.Writer.TryWrite((s, now) => s.TicksTaken(tools, now));
            };
            plans.Setup.SwitchedOff = off =>
            {
                if (off.Any(session.Trackers.Contains)) _trackerTaken++;
                _work.Writer.TryWrite((s, now) => s.SwitchedOff(off, now));
            };
            WireSessions();
            // A jumpseat that is not settled says first that nobody knows where the pilot is.
            WireJumpseat();
            WireLists();
        }
        FirstHand();
        _hub.Publish(session.Snapshot(source.Clock.GetUtcNow()));
    }

    public void Start()
    {
        // From here on the samples come in on the session's thread, and it waits for no plugin.
        _session.KeptPlans.Behind(() => _work.Writer.TryWrite((s, now) => s.KeptPlansRead(now)));
        var signals = Channel.CreateUnbounded<SimSignal>();
        _loop = Task.Run(Loop);
        _forward = Task.Run(async () =>
        {
            await foreach (var signal in signals.Reader.ReadAllAsync())
                _work.Writer.TryWrite((s, _) => s.Handle(signal));
        });
        _sourceTask = Task.Run(async () =>
        {
            try { await _source.RunAsync(signals.Writer, _stop.Token); }
            catch (OperationCanceledException) { }
            catch (Exception e) { _log?.Invoke($"The sim source failed: {e}"); }
            finally { signals.Writer.TryComplete(); }
        });
        _ticks = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), Rounds);
            try
            {
                while (await timer.WaitForNextTickAsync(_stop.Token))
                    _work.Writer.TryWrite((s, now) => s.Tick(now));
            }
            catch (OperationCanceledException) { }
        });
        if (_plans is not null) _scan = Task.Run(ScanInstalled);
        if (_plans is not null) _polls = Task.Run(Poll);
        if (_plans?.Networks is not null) _network = Task.Run(PollNetwork);
        if (_plans?.Sky is not null) _skyLoop = Task.Run(PollSky);
        if (_plans?.RealWeather is not null) _realWeatherLoop = Task.Run(PollRealWeather);
        if (_plans?.Closing is not null) _closingLoop = Task.Run(PollToClose);
        if (_plans?.Starting is not null) _startingLoop = Task.Run(PollToStart);
        if (_plans?.Handling is not null) _handlingLoop = Task.Run(PollToHandle);
        if (_plans?.Client is not null) _clientLoop = Task.Run(PollToConnect);
        if (_plans?.Apps is not null) _appsLoop = Task.Run(PollForApps);
        if (_plans?.Hand is not null) _handLoop = Task.Run(PollForHand);
    }

    /// <summary>What the worker's own rounds are counted on: the PC's clock in the program.</summary>
    private TimeProvider Rounds => _plans?.Clock ?? TimeProvider.System;

    private async Task PollToClose()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do await PollClosingAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// One look for closing the tools: what must be read is read off the channel, decided on it, and the tools to ask
    /// are asked without being waited for.
    /// </summary>
    public async Task PollClosingAsync()
    {
        if (_plans is not { Closing: { } parts } plans) return;
        try
        {
            await _closingTurn.WaitAsync(_stop.Token);
            try { await ClosingTurn(plans.Setup, parts); }
            finally { _closingTurn.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Closing the tools failed: {e.GetType().Name}"); }
    }

    /// <summary>The waits for the tools asked so far.</summary>
    public Task ClosingAnswered() => Task.WhenAll(_closes);

    private async Task ClosingTurn(SetupService setup, ClosingParts parts)
    {
        TimeSpan Elapsed() => parts.Clock.GetElapsedTime(_closingFrom);
        // Lines of the tracker that nobody understood may say that another report is open.
        bool Proven(FlightSession s) => s.TrackerReportProven && _plans?.Tracking.Any(t => t.Behind) != true;
        bool On(FlightSession s, int apps) => _hasHand && !NotDispatchedHere(s) && (setup.Settings.CloseTools || apps > 0);
        var (needs, look, apps, names, proven) = await Command((s, now) =>
        {
            var open = _hasHand ? s.TakeAppsOpen(now) : null;
            foreach (var left in open ?? []) if (left.Run is { } run) _appStarts.RanBefore(left.Id, run);
            foreach (var kept in _hasHand ? s.TakeRuns() : []) _appStarts.RanBefore(kept.Id, kept.Run);
            var apps = AppsToClose();
            if (On(s, apps.Count) && open is not null) _closing.StillOpen(open);
            if (On(s, apps.Count) && s.TakeAppsLeft(now) is { } asked) _closing.GoOn(asked);
            var needs = _closing.Needs(On(s, apps.Count), Elapsed());
            var view = _closing.View();
            SeeClosing(s);
            // Before the pace of the looks: an update may restart wayPoint right after Done.
            if (setup.Loaded && (On(s, apps.Count) || (_hasHand && apps.Count == 0)))
                s.KeepRuns(_closing.Over is null ? [.. apps.Where(a => !_ranOut.Contains(a.Run)).Select(a => new RunKept(a.Id, a.Run))] : [], now);
            // The ticked tools, and those still named on the page.
            var tools = needs is ClosingNeeds.Nothing or ClosingNeeds.Msfs ? [] : setup.ToClose
                .Concat(view?.Tools.Where(t => !t.App).Select(t => t.Id) ?? []).Distinct().ToList();
            return (needs, tools, apps, _closing.Names, Proven(s));
        });
        // Off, or not yet time: no process and no log is read.
        if (needs == ClosingNeeds.Nothing) return;

        var running = await Task.Run(() => parts.Watch.Running([ProgramList.Sim, .. look]), _stop.Token);
        var guards = await AskGuards(parts, needs == ClosingNeeds.MsfsToolsAndGuards ? look : [], proven);
        var alive = apps.Count == 0 ? [] : await Task.Run(
            () => apps.ToDictionary(a => a.Id, a => _plans!.Apps!.Parts.Watch.Alive(a.Run)), _stop.Token);
        // Only while the page names them, and only at what still runs.
        var (administrators, administratorApps) = !names ? ([], []) : await Task.Run(() => (
            look.Where(t => running.GetValueOrDefault(t) == true && parts.Closer.NeedsRights(t, parts.Executable(t)) == true).ToList(),
            apps.Where(a => alive.GetValueOrDefault(a.Id) == true && _plans!.Apps!.Parts.Closer.NeedsRights(a.Run) == true).Select(a => a.Id).ToList()), _stop.Token);
        var (ask, askApps, round) = await Command((s, now) =>
        {
            // The proof went while they were asked: what was said with it counts for nothing.
            if (proven && !Proven(s)) guards = guards.Keys.ToDictionary(g => g, _ => (Core.Plugins.Contracts.ClosingWait?)null);
            foreach (var tracked in _plans?.Tracking.Where(t => t.Missed).Select(t => t.Program) ?? [])
                if (guards.TryGetValue(tracked, out var told)) guards[tracked] = ClosingRules.WithLinesMissed(told);
            if (s.ReportSettled is { } settled && guards.TryGetValue(settled.Tracker, out var held)) guards[settled.Tracker] = ClosingRules.WithReportSettled(held, settled.Report);
            var facts = new ClosingFacts(setup.ToClose, On(s, apps.Count), running.GetValueOrDefault(ProgramList.Sim),
                s.OffBlocksUnfinished(), running, guards)
            {
                SimLinked = s.SimLinked, EndWaits = s.EndWaits, AtGate = s.KeptAtGate, Disconnecting = s.Disconnecting,
                AppsToClose = apps.Select(a => a.Id).ToList(), AppsRunning = alive,
                Administrators = administrators, AdministratorApps = administratorApps,
            };
            var ask = _closing.Step(facts, Elapsed());
            // Taking empties the list: once, never once per app.
            var taken = _closing.TakeApps();
            var askApps = apps.Where(a => taken.Contains(a.Id)).ToList();
            SeeClosing(s);
            _ranOut.UnionWith(apps.Where(a => alive.GetValueOrDefault(a.Id) == false).Select(a => a.Run));
            // On its way out until its close is answered, whatever the view still says.
            _busy.UnionWith(ask);
            _busyApps.UnionWith(askApps.Select(a => a.Id));
            return (ask, askApps, _closing.View()?.Round ?? 0);
        });
        if (ask.Count > 0 || askApps.Count > 0) parts.NewRound?.Invoke(round);
        foreach (var tool in ask) _closes.Add(Task.Run(() => Close(parts, tool, round)));
        foreach (var (id, run) in askApps) _closes.Add(Task.Run(() => CloseApp(id, run, round)));
    }

    /// <summary>
    /// What the plugins say of closing their own programs, for each that may hold its own back. One that takes its time is waited
    /// for a moment and no longer, and not asked again before it is back: the other programs close when they would.
    /// </summary>
    /// <param name="of">The programs asked about.</param>
    private async Task<Dictionary<string, Core.Plugins.Contracts.ClosingWait?>> AskGuards(ClosingParts parts, IReadOnlyList<string> of, bool proven)
    {
        var said = parts.Guards.ToDictionary(g => g.Plugin.Id, _ => (Core.Plugins.Contracts.ClosingWait?)null);
        var asked = parts.Guards.Where(g => of.Contains(g.Plugin.Id) && _guardsAsked.GetValueOrDefault(g.Plugin.Id) is null or { IsCompleted: true })
            .Select(g => (g.Plugin.Id, Answer: g.AskAsync((p, ct) => p.WaitAsync(proven, ct), _stop.Token))).ToList();
        if (asked.Count == 0) return said;
        foreach (var (id, answer) in asked) _guardsAsked[id] = answer;
        var all = Task.WhenAll(asked.Select(a => a.Answer));
        // One that fails after its moment is looked at by nobody else.
        _ = all.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        using (var moment = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
        {
            await Task.WhenAny(all, Task.Delay(ClosingRules.GuardWait, parts.Clock, moment.Token));
            await moment.CancelAsync();
        }
        _stop.Token.ThrowIfCancellationRequested();
        foreach (var (id, answer) in asked)
            if (answer.IsCompletedSuccessfully) said[id] = (await answer).Is(out var wait) ? wait : ClosingRules.NoAnswer;
        return said;
    }

    private async Task Close(ClosingParts parts, string tool, int round)
    {
        ToolClosed answer;
        try
        {
            _log?.Invoke($"Asking {tool} to close.");
            answer = await parts.Closer.CloseAsync(tool, parts.Executable(tool), _stop.Token);
        }
        // Stopping: what was asked stays asked.
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
        catch (Exception e)
        {
            _log?.Invoke($"Closing {tool} failed: {e.GetType().Name}");
            answer = new(CloseResult.LeftOpen, LeftOpen.CantTell);
        }
        if (answer.Result == CloseResult.LeftOpen) _log?.Invoke($"{tool} is left open: {answer.Why}.");
        _work.Writer.TryWrite((s, _) =>
        {
            _busy.Remove(tool);
            _closing.Answered(round, tool, answer);
            SeeClosing(s);
        });
    }

    /// <summary>"Keep them open", for the countdown the page showed.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> KeepToolsOpenAsync(int round) => Command((s, _) =>
    {
        if (!_closing.Keep(round)) return CommandResult.ClosingOver;
        SeeClosing(s);
        return CommandResult.Ok;
    });

    public Task<(CommandResult Result, Snapshot Snapshot)> GoOnWithOldAsync(string id) => Command((s, _) => s.GoOnWithOld(id));

    /// <summary>"Stop for tonight". What closes after it is a question of its own.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> StopForTonightAsync(string id) => Command((s, now) =>
    {
        var result = s.StopForTonight(id, now);
        if (result != CommandResult.Ok) return result;
        _closing.Stopped();
        SeeClosing(s);
        return result;
    });

    /// <summary>"Close the apps" after it, which also disconnects.</summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> CloseToolsNowAsync(int round)
    {
        (string FlightId, Core.NetworkClient.ClientCommand Command)? off = null;
        var answer = await HandCommand((s, _) =>
        {
            // The next turn's look at the flight comes too late for the disconnect.
            if (s.OffBlocksUnfinished() != false || !_closing.CloseNow(round)) return CommandResult.ClosingOver;
            if (_plans?.Client is not null) off = s.DisconnectTonight();
            SeeClosing(s);
            return CommandResult.Ok;
        });
        if (off is { } its) _ = DisconnectNow(_plans!.Client!, its.FlightId, its.Command);
        return answer;
    }

    /// <summary>One scan of the installed aircraft, capped. It never delays Start or stopping.</summary>
    private async Task ScanInstalled()
    {
        InstalledAircraft result;
        if (_plans?.Installed is not { } installed) result = InstalledAircraft.Of(ScanState.NotFound);
        else
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            try { result = await Task.Run(() => installed.Read(cancel.Token), CancellationToken.None).WaitAsync(_plans.ScanCap, _stop.Token); }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                // The cap, or a failed read: the scan's token ends a slow read at its next file.
                await cancel.CancelAsync();
                _log?.Invoke($"The installed aircraft were not read: {e.GetType().Name}");
                result = InstalledAircraft.Of(ScanState.CantTell);
            }
        }
        _work.Writer.TryWrite((s, _) => s.InstalledSeen(result));
    }

    /// <summary>
    /// The local sources, every 5 s; the loading program also at once when it has not been asked for this flight yet.
    /// The planner is not one of them.
    /// </summary>
    private async Task Poll()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), Rounds);
        var second = 0;
        try
        {
            do await PollLocalAsync(second++ % PollSeconds == 0); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One look at the running programs and, while a plan flight waits in Prepare, at what the loading program says.</summary>
    public async Task PollLocalAsync(bool due = true)
    {
        if (_plans is not { } plans) return;
        try
        {
            if (due)
            {
                plans.Setup.Reload();
                var setup = plans.Setup.Settings;
                var ticked = plans.Setup.Programs.All.Where(t => setup.Tools.GetValueOrDefault(t)).ToList();
                var at = plans.Starting is null ? default : StartingElapsed();
                var running = ticked.Count > 0 ? plans.Watch.Running(ticked) : new Dictionary<string, bool?>();
                await Command((s, now) => { s.ToolsSeen(running, at, now); return true; });
                // Before the early return for the loading program: an airline flight follows its tracker whatever else is read.
                if (await Command((s, _) => (Of: s.TrackerId, Watch: s.TrackerWatch())) is ({ } tracker, { } watch) && plans.Tracking.FirstOrDefault(t => t.Program == tracker) is { } tracking)
                    await ReadTrackerAsync(tracking, watch);
            }
            var (ask, generation) = await Command((s, _) => (due || s.LoaderUnread ? s.LoaderToAsk() : null, s.Generation));
            if (ask is not { } to) return;
            plans.Loopback.Take(to.Sample);
            var said = await to.Loader.AskAsync((p, ct) => p.ReadAsync(ct), _stop.Token);
            await Command((s, now) => { s.LoaderArrived(generation, said, now); return true; });
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Reading the local tools failed: {e.GetType().Name}"); }
    }

    private async Task PollNetwork()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), Rounds);
        try
        {
            do await PollNetworkAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    private const int RealWeatherSeconds = 15;

    private async Task PollRealWeather()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(RealWeatherSeconds), Rounds);
        try
        {
            do await PollRealWeatherAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One read, when the plan has come in or the descent has begun. The read is made off the channel.</summary>
    public async Task PollRealWeatherAsync()
    {
        if (_plans?.RealWeather is not { } sources) return;
        try
        {
            if (await Command((s, now) => (Source: sources(s.ForecastId), Now: now)) is not ({ } source, _)) return;
            if (await Command((s, now) => (Ticket: s.ForecastId == source.Plugin.Id ? s.RealWeatherRequest(now) : null, Now: now)) is not ({ } ticket, var asked)) return;
            var said = await source.AskAsync((p, ct) => p.ReadAsync([.. ticket.Airports], asked, ct), _stop.Token, outsideCalls: Core.Plugins.Contracts.IForecast.MostCalls);
            await Command((s, now) => { s.ApplyRealWeather(ticket, WayPoint.Core.Weather.RealWeatherRead.Of(said, ticket.Airports, asked, now), now); return true; });
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Reading the forecast failed: {e.GetType().Name}"); }
    }

    private const int SkySeconds = 30;

    private async Task PollSky()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(SkySeconds), Rounds);
        try
        {
            do await PollSkyAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Why the weather was not read last; null once it was. Said once in the log, not every half minute.</summary>
    private string? _skyUnread;

    /// <summary>One look at what the weather program wrote, while it runs and a flight needs it. The read is made off the channel.</summary>
    public async Task PollSkyAsync()
    {
        if (_plans?.Sky is not { } programs) return;
        try
        {
            if (await Command((s, _) => (Program: programs(s.WeatherId), Airports: s.SkyAirports())) is not ({ } program, { Count: > 0 } airports)) return;
            var said = await program.AskAsync((p, ct) => p.ReadAsync([.. airports], ct), _stop.Token);
            // It may just not have written it yet.
            if (said.CantTell is { } why and not (nameof(FileNotFoundException) or nameof(DirectoryNotFoundException)) && why != _skyUnread)
                _log?.Invoke($"{program.Plugin.Name} weather file was not read: {why}");
            _skyUnread = said.CantTell;
            await Command((s, now) => { s.SkyRead(said.Is(out var told) ? WayPoint.Core.Weather.FlownWeather.Of(told, airports, now) : null, now); return true; });
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Reading the sim's weather failed: {e.GetType().Name}"); }
    }

    /// <summary>One look at the network of the flight, if it is flown on one and the pace allows. The read is made off the channel.</summary>
    public async Task PollNetworkAsync()
    {
        if (_plans?.Networks is not { } networks) return;
        try
        {
            var (ticket, round, filings, cancel) = await Command((s, now) =>
            {
                var t = s.NetworkRequest();
                // Given up with the flight's other reads: a cancel must not be followed by more requests for it.
                if (t is not null && networks(t.Network) is null) t = null;
                return (t, t is not null && PaceOf(t.Network).StartRound(now), t is { WantsFilings: true } && PaceOf(t.Network).StartFilings(now),
                    CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, _flightReads.Token));
            });
            using var reads = cancel;
            if (ticket is null || !(round || filings)) return;
            var source = networks(ticket.Network)!;
            var answer = new NetworkAnswer();
            var (roundRead, filingsRead) = (false, false);
            try
            {
                if (round)
                {
                    var feed = await source.ReadFeedAsync(ticket.Id, cancel.Token);
                    answer = answer with { Feed = feed };
                    cancel.Token.ThrowIfCancellationRequested();
                    // A refusal stops the reading at once, not after the round.
                    if (!feed.Refused) answer = answer with { Atis = await source.ReadAtisAsync(cancel.Token) };
                    roundRead = true;
                }
                if (filings && answer.Feed?.Refused != true && answer.Atis?.Refused != true)
                {
                    cancel.Token.ThrowIfCancellationRequested();
                    answer = answer with { Filings = await source.ReadFilingsAsync(ticket.Id, cancel.Token) };
                }
                filingsRead = filings;
            }
            finally
            {
                // Posted whatever happened, or the pace would wait for this read for ever.
                if (!_stop.IsCancellationRequested)
                    await Command((s, now) =>
                    {
                        var (pace, givenUp) = (PaceOf(ticket.Network), cancel.IsCancellationRequested);
                        if (round)
                        {
                            var refused = answer.Feed?.Refused == true || answer.Atis?.Refused == true;
                            if (givenUp && !roundRead && !refused) pace.RoundGivenUp();
                            else pace.RoundDone(now, refused);
                        }
                        if (filings)
                        {
                            var refused = answer.Filings?.Refused == true;
                            if (givenUp && !filingsRead && !refused) pace.FilingsGivenUp();
                            else pace.FilingsDone(now, refused);
                        }
                        s.ApplyNetwork(ticket, answer, now);
                        return true;
                    });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Reading the network failed: {e.GetType().Name}"); }
    }

    /// <summary>A read of a network's history by press; true when the pace lets one start.</summary>
    internal Task<bool> StartHistoryAsync(string network) => Command((_, now) => PaceOf(network).StartHistory(now));

    /// <param name="refused">Null for a read given up before it could say.</param>
    internal Task HistoryOverAsync(string network, bool? refused) => Command((_, now) =>
    {
        if (refused is { } said) PaceOf(network).HistoryDone(now, said);
        else PaceOf(network).HistoryGivenUp();
        return true;
    });

    private async Task Loop()
    {
        await foreach (var work in _work.Reader.ReadAllAsync())
        {
            try
            {
                work(_session, _source.Clock.GetUtcNow());
                SeeLists(_session);
                Reads();
                RealJobs();
                BackupJobs();
                ForgetLook();
                TakeUpLook(_session, _source.Clock.GetUtcNow());
                LookJobs(_source.Clock.GetUtcNow());
                StandingJobs(_session, _source.Clock.GetUtcNow());
                ReadAfterFault(_session);
                ReleaseHeld(_session, _source.Clock.GetUtcNow());
                SeeApps();
                SeeHand();
                FilingJobs(_session, _source.Clock.GetUtcNow());
                SeeEnd();
                _hub.Publish(_session.Snapshot(_source.Clock.GetUtcNow()));
            }
            catch (Exception e) { _log?.Invoke($"Session error: {e}"); }
            // Outside the try above: an early return or a failure must not leave an attempt wanted. A command has done it
            // already, before it answered; this is for all other work, and for what the steps after the work changed.
            finally
            {
                // A throw from here would end the loop, and every later caller would wait for ever.
                try { EndUnwanted(); }
                catch (Exception e) { _log?.Invoke($"Session error: {e}"); }
            }
        }
    }

    /// <summary>What the flight no longer wants is taken back. It may run more than once in one work item.</summary>
    private void EndUnwanted()
    {
        // Each one also when another fails.
        try { EndAttempts(); }
        finally
        {
            try { EndPresses(); }
            finally
            {
                try { EndWindows(); }
                finally
                {
                    try { EndFiling(); }
                    finally { EndSending(); }
                }
            }
        }
    }

    /// <summary>The real-world service, set before Start: the lookups and fetches the session asks for run there.</summary>
    public WayPoint.Core.RealWorld.IRealWorldJobs? RealWorld { get; set; }

    /// <summary>After each work item: a lookup of the real flight, or its full summary, if the session wants one.</summary>
    private void RealJobs()
    {
        if (RealWorld is not { } jobs) return;
        if (_session.TakeWantedTwin(_source.Clock.GetUtcNow()) is { } ticket) jobs.Look(ticket);
        if (_session.TakeWantedFull() is { } id) jobs.Full(id);
    }

    /// <summary>The copies of the flight file, set before Start. They are made and put in place off this channel.</summary>
    public IBackupJobs? Backups { get; set; }
    /// <summary>The backups were told of the newest flight in the logbook: once per run.</summary>
    private bool _newestTold;

    /// <summary>After each work item: a flight that was completed, and whether a copy may be made now.</summary>
    private void BackupJobs()
    {
        if (Backups is not { } jobs) return;
        if (_session.TakeCompleted() is { } flight) jobs.Completed(flight);
        var mayCopy = _session.NothingRecorded;
        if (mayCopy && !_newestTold)
        {
            _newestTold = true;
            if (_session.NewestCompleted(_source.Clock.GetUtcNow()) is { } newest) jobs.Newest(newest.Name, newest.EndedAt);
        }
        jobs.Turn(mayCopy, _session.StoreDamaged, _session.StoreStartedBeside);
    }

    /// <summary>After each work item: reads of an earlier state are given up, and wanted ones started.</summary>
    private void Reads()
    {
        if (_plans is not { } plans) return;
        if (_generation != _session.Generation)
        {
            _generation = _session.Generation;
            _flightReads.Cancel();
            _flightReads = new CancellationTokenSource();
            if (_reading is not null)
            {
                // Never made again by itself: the pilot presses once more.
                if (plans.Reader.Holds(_reading)) _session.PlanLost();
                plans.Reader.Release(_reading);
            }
            _reading = null;
            _held.Clear();
            // The briefing's read was given up with the rest: it is asked for again.
            if (_followUp is not null) _followUp.Reading = false;
        }
        Window();
        // A wanted read that met another one under way waits for it: it is still the pilot's action.
        if (_session.TakeWantedRead() is { } wanted) Hold(wanted.Reason);
        // Only the reason waits: what decides whether it may be made is taken from the flight as it is now.
        while (_held.Count > 0)
        {
            var reason = _held[0];
            var decision = _session.HeldRead(reason) is { } ticket ? Begin(ticket, _source.Clock.GetUtcNow()) : null;
            if (decision is Decision.Busy) return;
            // One read's answer serves everything that waited.
            if (decision is Decision.Allowed) _held.Clear();
            else
            {
                if (reason == _followUp?.Reason) FollowUpRead();
                _held.RemoveAt(0);
                if (_held.Count == 0 && (_reading is null || !plans.Reader.Holds(_reading))) _session.PlanIdle();
            }
        }
    }

    private void Hold(ReadReason reason)
    {
        if (!_held.Contains(reason)) _held.Add(reason);
    }

    private Decision Begin(ReadTicket ticket, DateTimeOffset now)
    {
        var plans = _plans!;
        var decision = plans.Reader.Claim(ticket.Reason, ticket.Context, now, ticket.Owner);
        if (decision is not Decision.Allowed) return decision;
        _reading = ticket.Owner;
        if (_followUp is not null && ticket.Reason == _followUp.Reason) _followUp.Reading = true;
        _session.PlanChecking(ticket);
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, _flightReads.Token).Token;
        _reads.RemoveAll(t => t.IsCompleted);
        _reads.Add(Task.Run(async () =>
        {
            try
            {
                var read = await plans.Reader.ReadAsync(ticket.Reason, ticket.Identity, ticket.Owner, cancel, ticket.StaticId, ticket.Planner);
                _work.Writer.TryWrite((s, at) =>
                {
                    s.PlanArrived(ticket, read, at);
                    // An answer for an earlier state was dropped, and the read is asked for again.
                    if (ticket.Reason == _followUp?.Reason && ticket.Generation == s.Generation) FollowUpRead();
                });
            }
            catch (OperationCanceledException) { }
        }));
        return decision;
    }

    public Task<(CommandResult Result, Snapshot Snapshot)> ResumeAsync(string id, ShownQuestion shown) =>
        Command((s, now) => s.Resume(id, now, shown));

    public Task<(CommandResult Result, Snapshot Snapshot)> EndAsync(string id, ShownQuestion shown) =>
        Command((s, now) => s.EndAsIncomplete(id, now, shown));

    public async Task<(CommandResult Result, Snapshot Snapshot)> StartFlightAsync(StartRequest request)
    {
        StartRemembered? remembered = null;
        var looks = false;
        var answer = await HandCommand((s, now) =>
        {
            if (Jumpseating) return CommandResult.Jumpseating;
            var asked = request with { ProfileName = ProfileName(s, request.Airframe) };
            looks = LookBeforeStart(s, asked, now, out var held);
            return looks ? held : StartNow(s, () => s.Start(asked, now), now, !string.IsNullOrEmpty(request.PlanId), out remembered);
        });
        if (answer.Item1 == CommandResult.Ok && !looks) await RememberStartAsync(request.Scenario!, remembered);
        return answer;
    }

    /// <param name="plan">A plan already made was chosen.</param>
    private CommandResult StartNow(FlightSession s, Func<CommandResult> start, DateTimeOffset now, bool plan, out StartRemembered? remembered)
    {
        remembered = null;
        var result = start();
        if (result == CommandResult.Ok) _plans?.NetworkStarted?.Invoke(now);
        if (result == CommandResult.Ok) _tookOver = false;
        if (result == CommandResult.Ok) Started(s, now);
        // The list is for picking the flight: a reading still under way is not wanted any more.
        if (result == CommandResult.Ok) StopReading();
        // A booking may be made from here on, so the list held says no more that there is none.
        if (result == CommandResult.Ok && s.OfAirline && _plans?.Lists is { } lists)
        {
            _startedOnOld = ListOld;
            lists.Happened();
        }
        if (result == CommandResult.Ok) FlightAfterJumpseat(s);
        // The airline's page opens with the accepted Start, in the same command. A refused Start opens nothing.
        if (result == CommandResult.Ok && s.OfAirline && s.FlightId is { } id
            && s.OpenPlanPage(id) is { Address: { } address })
        {
            // Nothing of an airline that is switched off opens by itself, in no window and in no browser.
            if (s.OpensAirline && !Book(s, id, address, now) && !KeptOut(s.AirlineId)) _plans?.Opener.Open(address);
        }
        // The planner's filled page opens in wayPoint's own window, or in the pilot's browser when they chose that. With a
        // plan chosen on Fly there is none to make: it is read, and the planner opens only on a press.
        else if (result == CommandResult.Ok && !plan && s.FlightId is { } started && !MakePlan(s, started, asked: false)
            && s.PlanInBrowser(started) && s.OpenPlanPage(started) is { Address: { } page })
            _plans?.Opener.Open(page);
        // Taken here, on the channel; the immutable result is what leaves it.
        if (result == CommandResult.Ok) remembered = s.TakeRemembered();
        return result;
    }

    private async Task RememberStartAsync(string scenario, StartRemembered? remembered)
    {
        if (_plans is not { } plans) return;
        if (plans.Setup.Settings.Stored) await plans.Setup.UsedAsync(scenario);
        if (remembered is not null) await RememberAsync(plans, remembered);
    }

    /// <summary>A switch of the pilot's keeps this plugin out now.</summary>
    internal bool KeptOut(string? plugin) => _plans?.Setup.Programs.KeptOut(plugin) == true;

    /// <summary>The network whose events and past the pilot has is switched off.</summary>
    internal bool NetworkOff => KeptOut(_plans?.Setup.Pilots.Network);

    private string? ProfileName(FlightSession s, string? id) => string.IsNullOrEmpty(id) ? null
        : _plans?.Profiles?.NameOf(id) ?? s.SavedAirframes.FirstOrDefault(a => a.Id == id)?.Name;

    /// <summary>What can be sent to the planner as the type of this aircraft. The public list is fetched only here, and at most once a day.</summary>
    public async Task<ProfilesView> ProfilesAsync(string type, string? registration) =>
        await ProfilesAsync(_plans?.Profiles is { } shelf ? await shelf.ReadAsync(_stop.Token) : new(null, []), type, registration);

    /// <summary>The same list read again, because the pilot pressed.</summary>
    /// <returns>No view: why it was not read.</returns>
    public async Task<(ProfilesView? View, CommandResult Result, OutsideHold? Held)> ReadProfilesAsync(string type, string? registration)
    {
        if (_plans?.Profiles is not { } shelf) return (null, CommandResult.SetupNeeded, null);
        if (await AtWorkAsync() is var busy and not CommandResult.Ok) return (null, busy, null);
        if (_plans.Outside?.Until(_plans.Reader.SiteOf(null), pressed: true) is { } held) return (null, CommandResult.ReadRefused, held);
        var kept = await shelf.ReadAsync(_stop.Token, again: true);
        return kept.Answered ? (await ProfilesAsync(kept, type, registration), CommandResult.Ok, null) : (null, CommandResult.ReadRefused, kept.Held);
    }

    private async Task<ProfilesView> ProfilesAsync(ProfilesKept kept, string type, string? registration)
    {
        var listed = AirframeProfile.For(kept.All, type).Select(p => new ProfileChoice(p.Id, p.Name)).ToList();
        return await Command((s, _) =>
        {
            // The planner's page lists the public ones too: only what they don't hold is the pilot's own.
            var saved = s.SavedAirframes.Where(a => (a.AircraftType ?? type) == type && kept.All.All(p => p.Id != a.Id)).Select(a => new ProfileChoice(a.Id, a.Name)).ToList();
            var chosen = s.ProfileFor(registration, type);
            return new ProfilesView(kept.ReadAt is null ? "cantRead" : "ready", listed, saved,
                chosen == AircraftMemory.DefaultProfile || listed.Concat(saved).Any(p => p.Id == chosen) ? chosen : null, kept.ReadAt,
                kept.ReadAt is null ? kept.Held?.Words : null, kept.ReadAt is null && kept.Held is { Why: not OutsideWhy.NotDeclared } held ? (int)Math.Ceiling(held.In.TotalSeconds) : null);
        });
    }

    /// <summary>
    /// The file is updated outside the channel. Its result, or when it could not be read or written the addition put on
    /// the session's own memory, is posted back. Nothing here can turn an accepted Start into an error.
    /// </summary>
    private async Task RememberAsync(WorkerPlans plans, StartRemembered added)
    {
        try
        {
            var written = plans.Aircraft is { } file ? await Task.Run(() => file.Update(added)) : null;
            _work.Writer.TryWrite((s, _) => { if (written is not null) s.Remember(written); else s.RememberAdded(added); });
        }
        catch (Exception e) { _log?.Invoke($"The aircraft file was not updated: {e.GetType().Name}"); }
    }

    public Task<(CommandResult Result, Snapshot Snapshot)> DoneAsync(string id, bool without = false) => Command((s, now) => s.Done(id, now, without));

    public Task<(CommandResult Result, Snapshot Snapshot)> CancelAsync(string id) => Command((s, now) => s.Cancel(id, now));

    /// <summary>"End this flight", while it is open: kept as incomplete.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> EndAsync(string id) => Command((s, now) => s.End(id, now));

    public async Task<(CommandResult Result, DebriefView? Debrief)> DebriefAsync(string id)
    {
        await LookAtLandings();
        var seen = await WithPlans((s, now) => s.Debrief(id, now));
        // Its own runway may be known only since that look.
        return await LookAtLandings() ? await WithPlans((s, now) => s.Debrief(id, now)) : seen;
    }

    /// <param name="book">The press was "Book it for me", and no other that opens the page.</param>
    public Task<(CommandResult Result, Snapshot Snapshot)> OpenPlanPageAsync(string id, bool book = false) => HandCommand((s, now) =>
    {
        if (book && s.BookForMe(id, EndBookingJob, now) is not CommandResult.Ok and var refused) return refused;
        var (result, address) = s.OpenPlanPage(id);
        if (address is not null && !MakePlan(s, id, asked: true) && !Book(s, id, address, _source.Clock.GetUtcNow(), show: true))
            _plans?.Opener.Open(address);
        return result;
    });

    /// <summary>"Use this plan" on the older plan the last press found: no read.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> UseOfferedPlanAsync(string id, string? shown) => Command((s, now) => s.UseOffered(id, shown, now));

    public Task<(CommandResult Result, Snapshot Snapshot)> TrackAsync(string id) => Command((s, now) =>
    {
        var (result, address) = s.Track(id, now);
        if (address is not null) _plans?.Opener.Open(address);
        return result;
    });

    public Task<(CommandResult Result, Snapshot Snapshot)> CheckFilingAsync(string id) => Command((s, _) => s.CheckFiling(id));

    public Task<(CommandResult Result, Snapshot Snapshot)> PlanReadAsync(string id, ReadReason reason) => Command((s, now) =>
    {
        // "I've booked it", "I've generated it" with the planner switched off: nothing is read, and the flight goes on without the plan.
        if (reason == ReadReason.MadeThePlan) SaidBooked(s, id, now);
        if (s.PlannerOff(id)) return s.DoneAsk(id, AskId.MakePlan, now);
        var (result, ticket) = s.PlanRead(id, reason);
        if (ticket is null || _plans is null) return result;
        var decision = Begin(ticket, now);
        if (decision is Decision.Refused) return CommandResult.ReadRefused;
        // Busy with this flight's own read: its answer serves this press too. Any other answer does not come here.
        if (decision is Decision.Busy && !_plans.Reader.Holds(ticket.Owner))
        {
            Hold(reason);
            s.PlanChecking(ticket);
        }
        return result;
    });

    public Task<(CommandResult Result, Snapshot Snapshot)> UsePlanAirportsAsync(string id, ShownPlan shown) =>
        Command((s, now) => s.UsePlanAirports(id, shown, now));

    public Task<(CommandResult Result, Snapshot Snapshot)> SkipAskAsync(string id, AskId ask) => Command((s, now) => s.SkipAsk(id, ask, now));

    public Task<(CommandResult Result, Snapshot Snapshot)> DoneAskAsync(string id, AskId ask) => Command((s, now) => s.DoneAsk(id, ask, now));

    private Task<(CommandResult, Snapshot)> Command(Func<FlightSession, DateTimeOffset, CommandResult> run) =>
        Command((s, now) =>
        {
            var result = run(s, now);
            // So the answer already shows a read the command started.
            Reads();
            ReleaseHeld(s, now);
            SeeApps();
            SeeHand();
            EndSending();
            SeeEnd();
            return (result, s.Snapshot(now));
        }, (s, now, answer) => (answer.Item1, s.Snapshot(now)));

    /// <summary>
    /// Runs on the session's own channel, in order with the sim's signals. What it no longer wants is ended before it
    /// answers: a pilot who is told "yes" must not see the press come after it.
    /// </summary>
    public Task<T> Command<T>(Func<FlightSession, DateTimeOffset, T> run) => Command(run, null);

    /// <param name="later">
    /// For what a pilot pressed: a command to the client that is no longer wanted and can't be taken back is waited for, and this
    /// is the answer then. Null for work that does not wait.
    /// </param>
    private Task<T> Command<T>(Func<FlightSession, DateTimeOffset, T> run, Func<FlightSession, DateTimeOffset, T, T>? later)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var queued = _work.Writer.TryWrite((s, now) =>
        {
            T result;
            try
            {
                try { result = run(s, now); }
                // Also when it throws: it may have changed the flight before that.
                finally { EndUnwanted(); }
            }
            catch (Exception e) { done.SetException(e); throw; }
            if (later is not null && _sending is { Unwanted: true, Over.Task: { IsCompleted: false } over }) _ = AnswerAfter(over, result, later, done);
            else done.SetResult(result);
        });
        if (!queued) done.SetCanceled();
        return done.Task;
    }

    /// <summary>
    /// After a saved setting: once this is over, a press the setting takes back has been ended. A setting is saved off the
    /// channel, so the page would be answered before that.
    /// </summary>
    public async Task SettingAppliedAsync()
    {
        try { await Command((_, _) => true, (_, _, applied) => applied); }
        // Stopping: nothing is pressed any more.
        catch (OperationCanceledException) { }
    }

    /// <summary>The most each part of the end is waited for. A call into Windows or the sim can't be cancelled and may never return.</summary>
    private static readonly TimeSpan EndWaitedFor = TimeSpan.FromSeconds(3);

    /// <summary>Saves all that came in before it, and blocks until that is done. The session goes on.</summary>
    public void SaveNow()
    {
        var saved = Command((s, now) =>
        {
            s.Shutdown(now);
            return true;
        });
        if (Task.WaitAny([saved], EndWaitedFor) != 0) _log?.Invoke("The save before closing takes longer.");
    }

    /// <summary>Saves all there is, and says what is lost if wayPoint ends now; null for nothing.</summary>
    public Task<string?> NotSavedAsync() => Command((s, now) =>
    {
        s.Shutdown(now);
        return s.NotSaved is { } flight ? ExitQuestion.NotSaved(flight.LastSavedAt, now) : null;
    });

    /// <summary>Which end of a flight the pilot is still asked about; null for none.</summary>
    public Task<string?> EndOpenAsync() => Command((s, now) => s.LeftOpen(now) is { } open ? ExitQuestion.EndOpen(open) : null);

    /// <summary>One that failed is told, one that hangs is left behind: neither keeps the last save from being made.</summary>
    private async Task Ended(params Task[] parts)
    {
        var all = Task.WhenAll(parts);
        if (await Task.WhenAny(all, Task.Delay(EndWaitedFor)) != all) _log?.Invoke("wayPoint closes without waiting longer for work that is still running.");
        else if (all.Exception is { } failed) _log?.Invoke($"Session error: {failed}");
    }

    /// <summary>Stops the source and the reads, then saves. The flight stays unfinished.</summary>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        // Nothing of the window is waited for.
        _plans?.HandOver?.Stop();
        _plans?.Booking?.Stop();
        _plans?.Filing?.Stop();
        _plans?.Lists?.Stop();
        _plans?.Jumpseat?.Stop();
        foreach (var (_, site) in SignIns) _plans?.Sessions?.Stop(site);
        await Ended(_sourceTask, _forward, _ticks, _polls, _network, _skyLoop, _realWeatherLoop, _closingLoop, _startingLoop, _handlingLoop, _clientLoop, _appsLoop, _handLoop);
        // The pipe closes and nothing is sent: the client stays as it is.
        _plans?.Client?.Link.Listen(false);
        await Ended(ClosingAnswered(), StartsAnswered(), AppsAnswered());
        _work.Writer.TryWrite((s, now) => s.Shutdown(now));
        _work.Writer.TryComplete();
        await _loop;
        _plans?.Hand?.Mark.Dispose();
        await Ended([.. _reads]);
    }
}
