using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using WayPoint.App;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Airports;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Events;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Tracking;
using WayPoint.Core.Updates;
using WayPoint.Plugins;

namespace WayPoint.Tests.Net;

/// <summary>
/// The program put together on the world as <c>Program</c> does it for the real sim, each real tool replaced by its stand-in.
/// It does nothing by itself: <see cref="Second"/> gives every loop one turn.
/// </summary>
internal sealed class LiveCore : IAsyncDisposable
{
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
    private static readonly Lazy<RunwayDirectory> Runways = new(() => RunwayDirectory.Shipped(_ => { }));

    private readonly World _world;
    private readonly FlightSession _session;
    private readonly SessionWorker _worker;
    private readonly WorkerPlans _plans;
    private readonly SnapshotHub _hub = new();
    private readonly ReopeningStore _store;
    private FlightStore? _file;
    private readonly WebApplication _web;
    private readonly AppOptions _options;
    private readonly WebServer.WebParts _parts;
    private readonly Backups _backups;
    private readonly Updater _updater;
    private readonly ToastService _toasts;
    private readonly LiveSim _sim;
    private readonly SetupService _setup;
    private readonly CountedClock _clientsClock, _pluginsClock, _waitsClock;
    private readonly IReadOnlyList<Func<Task>> _windows;
    private readonly Dictionary<string, Task> _turns = [];
    private HttpClient? _http;
    private int _second, _waiting;

    public CoreSeat Seat { get; }
    public string Folder { get; }
    public Snapshot State => _hub.Latest;
    public System.Collections.Concurrent.ConcurrentQueue<string> Log { get; } = new();
    /// <summary>What it was given to reach the PC and the sites with.</summary>
    public IReadOnlyList<object> Hands { get; }
    public int? Port => _http?.BaseAddress?.Port;
    /// <summary>The page's own way to it, which is no part of the program.</summary>
    public HttpClient? Asks => _http;

    private LiveCore(World world, CoreSeat seat, string folder, Version version)
    {
        (_world, Seat, Folder) = (world, seat, folder);
        var clock = world.Clock;
        // A look comes by a turn alone; the gap before a request is no time an evening has.
        TimeProvider byHand = new Standing(clock), noWait = new Standing(clock, atOnce: true);
        (_clientsClock, _pluginsClock, _waitsClock) = (new(clock), new(clock), new(clock, rounds: false));
        // The program looks once while it starts, outside the turns of the evening, and is given nothing.
        void Note(string line)
        {
            if (_second > 0 || line != $"Reading the local tools failed: {nameof(InvalidOperationException)}") Log.Enqueue($"{clock.GetUtcNow():HH:mm:ss} {line}");
        }
        var db = Path.Combine(folder, Path.GetFileName(world.Pc.Folder.Db));
        var kept = new RealAnswerRules([BuiltIn.KeyedFlights, BuiltIn.FreeFlights]);
        _store = new(() => world.Pc.Store(_file = FlightStore.Open(db, Note, rules: kept)), Note);
        _store.TryOpen(clock.GetUtcNow());

        PluginRegistry plugins = null!;
        var pilots = WayPoint.App.Services.Ways.Pilots;
        var settings = new JsonSettingsStore(folder, Note, (saved, value) => plugins.Fits(saved, value));
        if (!File.Exists(Path.Combine(folder, "settings.json"))) settings.Save(world.Pc.Settings);
        var airframes = new SavedAirframesFile(folder, pilots.Planner!, Note);
        var calls = new OutsideCalls(Path.Combine(folder, OutsideCalls.FileName), clock, Note, PluginRegistry.SitesDeclaredBy(BuiltIn.All));
        var gated = new OutsidePages(seat.Pages, calls, clock);
        var own = WayPoint.App.Services.PagesOf(gated, () => plugins, airframes, Note);
        var http = new HttpClient(new OutsideHandler(calls, noWait, seat.Web));
        var outside = PluginOutside.Through(http, calls.Sites, version.ToString(3));
        var pc = PluginPc.Invented(Fixtures, p => seat.Programs.Running([p.Id])[p.Id], clock.GetUtcNow, _ => seat.Tracker);
        // The time a plugin may take in the sim's loop is the PC's, and a busy one must not switch a plugin off.
        plugins = Registries.Start(BuiltIn.All, Note, WayPoint.App.Services.HostParts(seat.Loader, pc, outside, own), new() { SimLoop = Support.Hung }, _pluginsClock);
        calls.MayUse = plugins.MayUse;

        var airports = AirportDirectory.Shipped();
        var planned = PluginPlans.Of(plugins);
        var reader = new PlanReader(planned, Note)
        {
            Seen = plan =>
            {
                airports.Learn(plan.Origin.Icao, plan.Origin.Name);
                airports.Learn(plan.Destination.Icao, plan.Destination.Name);
            },
        };
        _setup = new(settings, reader, seat.Programs, clock) { Wallpapers = new(folder, Note) };
        plugins.SwitchedOn = _setup.SwitchedOn;
        _sim = new(world.Sim, signal => _worker!.Command((s, _) => { s.Handle(signal); return true; }));
        _session = new(new FlightRecorder(_store, Note), new StageRules(), new SessionRules(), _sim.Kind, () => _setup.Settings, Note,
            ReportKeeperFile.For(plugins, folder, Note), clock, plugins, new(folder, Note)) { Directory = airports, Runways = Runways.Value, AircraftProfiles = plugins.Profiles };

        SiteSessions sessions = null!;
        void Told(string? plugin, SessionState state)
        {
            if (plugins.Find(plugin ?? pilots.Airline!)?.Manifest?.SignIn is { } signIn) sessions.Seen(signIn.Site, state);
        }
        void Airlines(SessionState state) => Told(null, state);
        sessions = new(gated, byHand, own.SignIn, Note);
        AirlineSource? At(BookingSite at) => own.Airline(at.Start, at.Airline);
        var planning = new PlanWindow(gated, byHand, job => own.Planning(job.On, job.Address), Note, airframes.Seen);
        var booking = new BookingWindow(gated, byHand, At, Note, clock.GetUtcNow, Told);
        var filing = new FilingWindow(gated, byHand, job => own.Filing(job.On, job.Address), Note, Told);
        var lists = new AirlineListWindow(gated, byHand, At, Note, clock.GetUtcNow, Airlines) { Airports = airports, File = new(folder, pilots.Airline!, Note) };
        var jumpseat = new JumpseatWindow(gated, byHand, At, Note, Airlines);
        var events = new AirlineEventsWindow(gated, byHand, At, Note, clock.GetUtcNow, Airlines, () => plugins.Find(pilots.Network!) is { } net && plugins.FactsOf(net) is { } facts ? facts.Names : []);
        var sites = BuiltIn.All.Select(p => p().Manifest.SignIn?.Site).OfType<string>().Distinct().ToList();
        _windows = [planning.LookAsync, booking.LookAsync, filing.LookAsync, lists.LookAsync, jumpseat.LookAsync, events.LookAsync, .. sites.Select(s => (Func<Task>)(() => sessions.LookAsync(s)))];

        var its = world.Programs.Apps;
        var programs = seat.Programs;
        var apps = new AppsService(new(its, its, its, programs, programs, its, its, programs, clock), _setup, programs, Note);
        var client = plugins.Pairs.FirstOrDefault(p => p.Client.Plugin.Manifest?.Pipe is not null)?.Client.Plugin;
        _worker = new(_session, _sim, _hub, Note, _plans = new(reader, new OnTurn(seat.Loader), new Asked(programs, new OnTurn(programs)), seat.Pc, _setup)
        {
            Networks = PluginNetwork.Of(plugins, clock), Sky = plugins.Filler<ISimWeather>, RealWeather = plugins.Filler<IForecast>, Connector = new AskConnector(),
            Installed = new FixtureAircraft(Path.Combine(Fixtures, "packages")), Aircraft = new(folder, Note), Profiles = new(planned, folder, pilots.Planner!, clock, Note, calls, planned.Site),
            Airframes = airframes, AirlineAirport = new(folder, pilots.Airline!, Note), JumpseatPress = new(folder, Note), Outside = calls,
            Tracking = [.. plugins.Filling<IFlightTracker>().Select(t => new FlightTracking(pc.LogOf(t.Plugin.Manifest!)!, t))], OwnPages = own,
            HandOver = planning, Booking = booking, Sessions = sessions, Lists = lists, Jumpseat = jumpseat, Events = events, Filing = filing,
            Client = new(seat.Client, _clientsClock) { Of = client?.Id, Name = client?.Name ?? "the client" }, Clock = _waitsClock,
            Closing = new(programs, programs, programs.Executable, plugins.Filling<IClosingGuard>(), _clientsClock), Starting = new(programs, programs, clock), Handling = new(seat.Tracker, clock),
            Apps = apps, Front = programs, Hand = new(seat.Hand, clock),
        });

        var pin = new PinLock(world.Pc.Pins, clock, () => OpenAsks.Count(_hub.Latest), messages: () => OpenAsks.Messages(_hub.Latest));
        // Somebody has the page open, and it is locked or not.
        _worker.ScreenSeen = () => pin.AnyUnlocked;
        _worker.Locked = () => !pin.AnyUnlocked;
        var copies = new StoreBackup(db, clock, _ => null, Note, rules: kept);
        _worker.Backups = _backups = new(new BackupService(copies, _worker, _hub, _setup, _ => { }, Note), () => _file?.StartedBeside);
        _updater = new(seat.Pc, null, new(version, 0), () => _hub.Latest.Flight is not null, clock, Note);
        // The pilot sits in the sim, where a card can be shown.
        _toasts = new(_hub, () => _setup.Settings.Notifications ?? new(), () => false, () => !pin.AnyUnlocked, Note, (_, _) => Task.CompletedTask, _ => { })
        {
            Clock = clock, Sender = seat.Pc, CardSender = seat.Pc, SimInFront = () => world.Sim.Up, CardPossible = s => s.AircraftLoaded,
        };
        _options = new() { Port = 0, Sim = SimSourceKind.Real, Data = folder };
        _parts = new(_worker, _hub, TimeSpan.FromSeconds(1), "none", pin, _setup, apps)
        {
            Airports = airports, Backups = _backups.Service, Updates = (_updater, () => { }), Plugins = plugins, Log = Note, Own = new(new(folder, plugins), plugins, _setup, _worker, _ => { }, Note),
            Opening = new(seat.Pc, Note, clock),
        };
        _web = WebServer.Build(_options, _parts);
        Hands = [seat.Pages, seat.Web, seat.Tracker, seat.Client, seat.Programs, seat.Pc, seat.Loader, world.Sim, its, world.Pc.Pins];
    }

    public static async Task<LiveCore> Start(World world, CoreSeat seat, string folder, Version version)
    {
        var core = new LiveCore(world, seat, folder, version);
        try
        {
            await core._web.StartAsync();
            core.StartWorker();
            await core._sim.Listens;
            await core.Field<Task>("_scan");
            core._http = new() { BaseAddress = new(core._web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()) };
            core._http.DefaultRequestHeaders.Add("User-Agent", DesktopWindow.UserAgent);
            await core.Settle();
            return core;
        }
        catch
        {
            await core.DisposeAsync();
            throw;
        }
    }

    /// <summary>Without the loops of the PC's own clock, as <see cref="PinnedRun"/> does it: each is started only for a part that is there.</summary>
    private void StartWorker()
    {
        string[] looped = [nameof(WorkerPlans.Networks), nameof(WorkerPlans.Sky), nameof(WorkerPlans.RealWeather), nameof(WorkerPlans.Closing),
            nameof(WorkerPlans.Starting), nameof(WorkerPlans.Client), nameof(WorkerPlans.Apps), nameof(WorkerPlans.Handling), nameof(WorkerPlans.Hand)];
        var parts = looped.Select(name => typeof(WorkerPlans).GetProperty(name)!).Select(p => (Property: p, Part: p.GetValue(_plans))).ToList();
        foreach (var (property, _) in parts) property.SetValue(_plans, null);
        _worker.Start();
        foreach (var (property, part) in parts) property.SetValue(_plans, part);
    }

    /// <summary>One program alone is asked for by a press; the loop of the PC's clock asks for all that are ticked.</summary>
    private sealed class Asked(IProgramWatch press, IProgramWatch turn) : IProgramWatch
    {
        public IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools) => tools.ToList() is { Count: 1 } one ? press.Running(one) : turn.Running(tools);
    }

    private const BindingFlags Inside = BindingFlags.NonPublic | BindingFlags.Instance;
    private T Field<T>(string name) => (T)typeof(SessionWorker).GetField(name, Inside)!.GetValue(_worker)!;

    /// <summary>One turn of all that the program does each second. The clock was moved before it.</summary>
    public async Task Second()
    {
        var second = _second++;
        // What waited for this second goes first, or it comes now before and now after the tick.
        if (_waitsClock.Waits != _waiting) await Settle();
        await _worker.Command((s, now) => { s.Tick(now); return true; });
        await Turn("hand", _worker.PollHandAsync);
        await Turn("local", async () => { using (OnTurn.Open()) await _worker.PollLocalAsync(second % 5 == 0); });
        await Turn("network", _worker.PollNetworkAsync);
        if (second % 15 == 0) await Turn("weather", _worker.PollRealWeatherAsync);
        if (second % 30 == 0) await Turn("sky", _worker.PollSkyAsync);
        await Turn("starting", _worker.PollStartingAsync);
        await Turn("apps", _worker.PollAppsAsync);
        await Turn("client", _worker.PollClientAsync);
        await Turn("closing", _worker.PollClosingAsync);
        await Turn("tracker", async () => { using (OnTurn.Open()) await _worker.PollTrackerAsync(); });
        // A window's look is seen by the core at once: work that is still under way would see it before the core is told of it, or after.
        await Settle();
        for (var i = 0; i < _windows.Count; i++)
        {
            await Turn($"window {i}", _windows[i]);
            await Idle();
        }
        await Settle();
        _toasts.Look(State);
    }

    /// <summary>A loop that still waits for the clock gets no second turn, as its timer gives it none.</summary>
    private async Task Turn(string name, Func<Task> turn)
    {
        if (_turns.TryGetValue(name, out var before) && !before.IsCompleted) return;
        _turns[name] = turn();
        await Over(_turns[name]);
    }

    /// <summary>Until it is over, or waits for a plugin that never answers: then only the clock ends it.</summary>
    private async Task Over(Task turn)
    {
        while (!turn.IsCompleted && _world.Is("plugin", "hangs"))
        {
            if (_world.Loader.Silent > 0 && _pluginsClock.Waits + _clientsClock.Waits > 0) return;
            await Task.WhenAny(turn, Task.Run(() => { }));
        }
        await turn;
    }

    /// <summary>Until nothing is under way any more and the hub holds what came of it.</summary>
    public async Task Settle()
    {
        while (true)
        {
            await _worker.StartsAnswered();
            await _worker.AppsAnswered();
            await _worker.ClosingAnswered();
            await _backups.Service.Settled;
            if (_session.KeptPlans.Reading is { } reading) await reading;
            foreach (var turn in _turns.Values) await Over(turn);
            await _plans.Reader.WhenFree();
            var turnFree = Field<SemaphoreSlim>("_clientTurn").CurrentCount == 1 || _turns.Values.Any(t => !t.IsCompleted);
            var quiet = await Quiet();
            // The state goes to the hub after a command has answered, and a read that is over may have left one more to be made: the second one finds both.
            if (!await Quiet() || !quiet || !turnFree) continue;
            await Idle();
            _waiting = _waitsClock.Waits;
            return;
        }

        // A read that waits for its time is none that is under way.
        Task<bool> Quiet() => _worker.Command((_, _) => Field<List<Task>>("_reads").Count(t => !t.IsCompleted) == _waitsClock.Waits && Field<Task?>("_look") is null or { IsCompleted: true });
    }

    /// <summary>Until the core stands still. A command is answered before the steps that follow all work are over; the state is told at their end.</summary>
    private async Task Idle()
    {
        using CancellationTokenSource limit = new(Support.Hung);
        var before = await _worker.Command((_, _) => State);
        // Steps that broke off tell no state, and their line makes the run wrong.
        while (ReferenceEquals(State, before) && !Log.Any(l => l.Contains("Session error", StringComparison.Ordinal)))
        {
            if (limit.IsCancellationRequested) throw new TimeoutException("the core never told its state");
            await Task.Yield();
        }
    }

    /// <summary>A press as a page sends it.</summary>
    /// <returns>Null when it was taken; what was refused otherwise.</returns>
    public async Task<string?> Post(string path, object? body)
    {
        using var answer = await _http!.PostAsync(path, JsonContent.Create(body ?? new { }));
        return answer.IsSuccessStatusCode ? null : $"{(int)answer.StatusCode} {await answer.Content.ReadAsStringAsync()}";
    }

    /// <summary>What a page that asks for the state is given, and whether that is the state itself.</summary>
    public async Task<(string Text, bool Same)> Page()
    {
        var page = await _http!.GetStringAsync("/api/state");
        return (page, page == JsonSerializer.Serialize(State, Snapshot.Json));
    }

    /// <summary>The pilot changed the settings on their page.</summary>
    public Task Saved(SetupSettings settings) =>
        (Task)typeof(SetupService).GetMethod("FromPage", Inside)!.Invoke(_setup, [_setup.View().Version, (Func<SetupSettings, SetupSettings>)(_ => settings)])!;

    /// <summary>As at Quit. Its windows are gone from the world by then.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            _http?.Dispose();
            await _updater.DisposeAsync();
            await _backups.Service.DisposeAsync();
            await _worker.DisposeAsync();
            await _web.DisposeAsync();
        }
        finally { _file?.Dispose(); }
    }

    /// <summary>The store of the world stands in front of the file, which alone knows what it was started beside.</summary>
    private sealed class Backups(BackupService of, Func<string?> beside) : IBackupJobs
    {
        public BackupService Service => of;
        public void Completed(string flight) => ((IBackupJobs)of).Completed(flight);
        public void Newest(string flight, DateTimeOffset endedAt) => ((IBackupJobs)of).Newest(flight, endedAt);
        public void Turn(bool mayCopy, bool damaged, string? _) => ((IBackupJobs)of).Turn(mayCopy, damaged, beside());
    }

    /// <summary>The sim as this core hears it: each signal is work of the session at once, in its order.</summary>
    private sealed class LiveSim(SimStand sim, Func<SimSignal, Task> hear) : ISimSource
    {
        private readonly TaskCompletionSource _listens = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Listens => _listens.Task;
        public SimSourceKind Kind => sim.Kind;
        public TimeProvider Clock => sim.Clock;

        public async Task RunAsync(ChannelWriter<SimSignal> sink, CancellationToken ct)
        {
            var running = sim.RunAsync(new Direct(hear), ct);
            _listens.SetResult();
            await running;
        }

        private sealed class Direct(Func<SimSignal, Task> hear) : ChannelWriter<SimSignal>
        {
            public override bool TryWrite(SimSignal item)
            {
                _ = hear(item);
                return true;
            }

            public override ValueTask<bool> WaitToWriteAsync(CancellationToken ct = default) => new(true);
        }
    }

    /// <summary>The evening's time, on which a wait never ends, or is over at once.</summary>
    private sealed class Standing(TimeProvider clock, bool atOnce = false) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();
        public override long GetTimestamp() => clock.GetTimestamp();
        public override long TimestampFrequency => clock.TimestampFrequency;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            System.CreateTimer(callback, state, atOnce && dueTime != Timeout.InfiniteTimeSpan ? TimeSpan.Zero : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>The evening's clock, and how many wait on it now.</summary>
    /// <param name="rounds">False: a round that comes again and again never comes, as each turn is given by hand.</param>
    private sealed class CountedClock(ManualClock clock, bool rounds = true) : TimeProvider
    {
        private int _waits;
        public int Waits => Volatile.Read(ref _waits);
        public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();
        public override long GetTimestamp() => clock.GetTimestamp();
        public override long TimestampFrequency => clock.TimestampFrequency;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            rounds || period == Timeout.InfiniteTimeSpan ? new Counted(this, callback, state, dueTime, period) : System.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, period);

        private sealed class Counted : ITimer
        {
            private readonly CountedClock _of;
            private readonly ITimer _timer;
            private int _on = 1;

            public Counted(CountedClock of, TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            {
                _of = of;
                Interlocked.Increment(ref of._waits);
                _timer = of.Clock.CreateTimer(s => { Over(); callback(s); }, state, dueTime, period);
            }

            private void Over() { if (Interlocked.Exchange(ref _on, 0) == 1) Interlocked.Decrement(ref _of._waits); }
            public bool Change(TimeSpan dueTime, TimeSpan period) => _timer.Change(dueTime, period);
            public void Dispose() { Over(); _timer.Dispose(); }
            public ValueTask DisposeAsync() { Over(); return _timer.DisposeAsync(); }
        }

        private ManualClock Clock => clock;
    }
}
