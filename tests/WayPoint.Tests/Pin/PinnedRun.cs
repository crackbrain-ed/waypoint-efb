using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WayPoint.App;
using WayPoint.Core.Airports;
using WayPoint.Core.Apps;
using WayPoint.Core.Closing;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Core.Reset;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Starting;
using WayPoint.Core.Updates;
using WayPoint.Core.NetworkClient;

namespace WayPoint.Tests;

/// <summary>
/// The program put together as <c>Program</c> does, with its real HTTP clients on <see cref="PinnedWeb"/> and one clock for
/// everything: the example flight's, moved by hand. What the program does by itself every second it does here once per second
/// of the flight and at no other time, so two runs say the same.
/// </summary>
internal sealed class PinnedRun : IAsyncDisposable
{
    public const string Site = "airline.example", Pilot = "example-pilot", Options = "--marker-options";

    private readonly TempFolder _folder;
    private readonly PumpedSource _source = new();
    private readonly SessionWorker _worker;
    private readonly SnapshotHub _hub = new();
    private readonly System.Threading.Channels.Channel<Snapshot> _states;
    private readonly FlightStore _store;
    private readonly WebApplication _web;
    private readonly RealWorldService _real;
    private readonly HistoryService _history;
    private readonly BackupService _backups;
    private readonly Updater _updater;
    private readonly PhoneListener _phone;
    private readonly WorkerPlans _plans;
    private readonly TabletService _tablet;
    private readonly PinnedHands? _hands;
    private HttpClient? _http;
    private int _commands;

    public ManualClock Clock => _source.Hand;
    public DateTimeOffset Now => Clock.GetUtcNow();
    public PinnedWeb Outside { get; }
    public PinnedTools Programs { get; } = new();
    public FixedApps Pc { get; } = new(WayPoint.App.Services.KnownApps);
    /// <summary>Every window that was opened, and what was asked of the client.</summary>
    public ScriptedPages Pages { get; } = new();
    public ScriptedVPilot Client { get; }
    /// <summary>The plugins of the flight, and those behind the program's windows.</summary>
    public IReadOnlyList<PluginRegistry> Plugins { get; }
    /// <summary>The flight started last.</summary>
    public string? FlightId { get; set; }
    public string DataFolder { get; }
    /// <summary>With the data folder and all that is beside it.</summary>
    public string Folder => _folder.Path;
    /// <summary>The plugins that asked a program on this PC or the stand-in of the real flights, once for each question.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<string> Local { get; } = new();
    /// <summary>What the program wrote in its log, for a test that fails.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<string> Log { get; } = new();

    /// <summary>All five scenarios, all tools and every account; what wayPoint does in its own windows is the pilot's.</summary>
    public static SetupSettings Everything => Plans.Off with
    {
        Stored = true, Scenarios = Tools.Scenarios,
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true),
        Planner = PlannerId.Parse(Pilot), Member = MemberId.Parse(PinnedWeb.Member), Airline = AirlineSite.Parse(Site),
        StartTools = true, CloseTools = true, FileForMe = false, ConnectForMe = false, BackUp = false,
    };

    private PinnedRun(TempFolder folder, FlightStore store, SetupSettings? settings, MemoryKeys keys, PinnedHands? hands, Guests? guests)
    {
        (_folder, _store, _hands, _states) = (folder, store, hands, _hub.Subscribe());
        var fixture = Support.Example();
        Clock.Advance(fixture.StartUtc - Clock.GetUtcNow());
        Outside = new(Clock) { Reached = hands is null ? null : hands.Reached, Guests = guests?.Answers };
        void Note(string line) => Log.Enqueue(line);
        var options = new AppOptions { Port = 0, Sim = SimSourceKind.Replay, Fixture = Support.ExamplePath, Data = _folder.Path };
        DataFolder = options.DataFolder;
        var services = Services.Build(options, fixture, Note, _source, pages: Pages, filingClock: Clock, listsClock: Clock, windowsClock: Clock);
        if (settings is not null) services.Settings.Save(settings);

        const string version = "0.0.0";
        var calls = new OutsideCalls(null, Clock, Note, guests is null ? OutsideLimits.Sites : PluginRegistry.SitesDeclaredBy([.. WayPoint.Plugins.BuiltIn.All, .. guests.Plugins]));
        var http = Outside.Client(calls);
        var airports = AirportDirectory.Shipped();
        // Pegasus is read where it is pressed: the same script.
        var plugins = Support.BuiltIns(new Counted(services.Loopback, Local), PluginOutside.Through(http, calls.Sites, version).WithKeys(guests?.Keys ?? (_ => null)), _ => hands?.Pegasus ?? services.Tracking[0].Log, guests, Note);
        // The pilot's settings are read by what these plugins declare.
        IProgramDetector detector = guests is null ? services.Detector : new FixedProgramDetector(plugins.Programs);
        (Client, Plugins) = (hands?.VPilot ?? (ScriptedVPilot)services.Client, [plugins, services.Plugins]);
        var reader = new PlanReader(PluginPlans.Of(plugins), Note)
        {
            Seen = plan =>
            {
                airports.Learn(plan.Origin.Icao, plan.Origin.Name);
                airports.Learn(plan.Destination.Icao, plan.Destination.Name);
            },
        };
        var setup = new SetupService(services.Settings, reader, detector, Clock) { Wallpapers = new WallpaperStore(DataFolder, Note) };
        // As in Program: the one gate in front of the plugins and of what they ask outside.
        services.Plugins.SwitchedOn = plugins.SwitchedOn = setup.SwitchedOn;
        calls.MayUse = plugins.MayUse;
        var session = new FlightSession(new FlightRecorder(_store, Note), new StageRules(), new SessionRules(), _source.Kind, () => setup.Settings, Note,
            ReportKeeperFile.For(plugins, DataFolder, Note), Clock, plugins, new(DataFolder, Note)) { Directory = airports, AircraftProfiles = plugins.Profiles };
        Programs.Apps = Pc;
        var apps = new AppsService(new(Pc, Pc, Pc, Programs, Programs, Pc, Pc, Programs, Clock), setup, detector, Note);
        // The lists, the events and the past of the pilot are at the first plugins of the ways to fly, as in Program.
        var pilots = guests is null ? null : new PluginPages(Pages, () => plugins);
        var on = guests is null ? Support.OnVatsim : FlightNetwork.Flown(plugins, plugins.Scenarios.Pilots.Network!);
        var lists = pilots is null ? services.Lists! : new(Pages, Clock, at => pilots.Airline(at.Start, at.Airline), Note, Clock.GetUtcNow);
        var airlineEvents = pilots is null ? services.AirlineEvents! : new(Pages, Clock, at => pilots.Airline(at.Start, at.Airline), Note, Clock.GetUtcNow,
            network: () => plugins.Find(on.Id) is { } its && plugins.FactsOf(its) is { } facts ? facts.Names : []);
        hands?.TakeOver(Clock, fixture, calls, services.Sessions, Note, plugins);
        _worker = new(session, _source, _hub, Note, _plans = new(reader, new OnTurn(services.Loopback), new OnTurn(Programs), services.Opener, setup)
        {
            Networks = PluginNetwork.Of(plugins, Clock), Sky = services.Plugins.Filler<WayPoint.Core.Plugins.Contracts.ISimWeather>, RealWeather = _ => StandIns.Forecast(http, version), Connector = services.Connector,
            Installed = services.Installed, Aircraft = services.Aircraft, Profiles = services.Profiles, Airframes = services.Airframes,
            AirlineAirport = services.AirlineAirport, Jumpseat = services.Jumpseat, JumpseatPress = services.JumpseatPress, Outside = calls,
            Tracking = hands is null ? services.Tracking : [new(hands.Pegasus, plugins.Filler<WayPoint.Core.Plugins.Contracts.IFlightTracker>()!)], HandOver = services.HandOver, Booking = services.Booking, Sessions = services.Sessions, OwnPages = services.OwnPages, Lists = lists,
            Events = airlineEvents, Filing = hands?.Filing ?? services.Filing, Client = new(hands?.VPilot ?? services.Client, Clock), Clock = Clock, BookedWait = TimeSpan.Zero,
            Closing = new(Programs, Programs, detector.Executable, plugins.Filling<WayPoint.Core.Plugins.Contracts.IClosingGuard>(), Clock),
            Starting = new(Programs, Programs, Clock),
            Handling = hands is null ? null : new(hands.Pegasus, Clock),
            Apps = apps, Front = services.Front,
        });

        var realStore = new WorkerRealStore(_worker, Clock);
        var realCalls = new RealWorldCalls(new Keyed(services.KeyedFlights, Local), RealSources.Free(new RealHttp(http, version, Clock, Note), Note), keys, realStore,
            () => setup.Settings.CreditCeiling, Clock, Note);
        var copies = new StoreBackup(_folder.Db, Clock, _ => hands?.FreeBytes, Note);
        _real = new(realCalls, new TwinFinder(realCalls, realStore, Clock), realStore, _worker, setup, keys, copies, Clock, Note);
        (setup.RealWorld, _worker.RealWorld) = (_real.View, _real);
        var network = _plans.Networks!(on.Id)!;
        _history = new((INetworkHistorySource)network, on, _worker, setup, Clock, Note);
        _worker.Backups = _backups = new(copies, _worker, _hub, setup, _ => { }, Note);
        var pin = new PinLock(new InMemoryPinStore(), Clock, () => OpenAsks.Count(_hub.Latest), messages: () => OpenAsks.Messages(_hub.Latest));
        _worker.ScreenSeen = () => true;
        _phone = new(_ => throw new InvalidOperationException("No phone here."), Note);
        _updater = new(new NoUpdate(), null, new(new(1, 0, 0), 0), () => false, Clock, Note);
        _tablet = new(services.Tablet(() => setup.CommunityFolder), setup, Note);
        _web = WebServer.Build(options, new WebServer.WebParts(_worker, _hub, TimeSpan.FromSeconds(1), "none", pin, setup, apps, _history,
            new PhoneAccess(_phone, setup, pin, new FakeHomeNetwork(), new FakeFirewall(), () => 0, @"C:\Example\WayPoint.App.exe", Note), _real)
        {
            Events = new(new(guests is null ? services.NetworkEvents! : (WayPoint.Core.Events.INetworkEventsSource)network, Clock, null), network, services.Places, _worker, Clock.GetUtcNow, Clock, Note, calls, on.Name),
            Airports = airports, Backups = _backups, Updates = (_updater, () => { }), Plugins = plugins, Log = Note,
            Report = new("0.0.0", true, new([], false), () => string.Join('\n', Log.Select(line => $"2026-01-10T10:00:00Z {line}"))),
            Own = new(new(DataFolder, plugins), plugins, setup, _worker, _ => { }, Note),
            Reset = new(new FolderReset(DataFolder), new NoPlace(), () => _hub.Latest.WaitsFor(ResetService.FlightOpenReason), () => { }, Note),
            Tablet = _tablet, Opening = new(services.Opener, Note, Clock),
        });
    }

    public static async Task<PinnedRun> Start(SetupSettings? settings, MemoryKeys? keys = null, PinnedHands? hands = null, Guests? guests = null)
    {
        var folder = new TempFolder();
        FlightStore? store = null;
        PinnedRun? run = null;
        try
        {
            store = FlightStore.Open(folder.Db);
            run = new PinnedRun(folder, store, settings, keys ?? new(null), hands, guests);
            await run._web.StartAsync();
            run.StartWorker();
            run._http = new() { BaseAddress = new(run._web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()) };
            // As wayPoint's own window asks.
            run._http.DefaultRequestHeaders.Add("User-Agent", DesktopWindow.UserAgent);
            // One scan of the installed aircraft, made at the start.
            await run._worker.Command((_, _) => true);
            return run;
        }
        catch (Exception why)
        {
            // Nothing is left behind, and what went wrong is said even when tidying goes wrong as well.
            try
            {
                if (run is not null) await run.DisposeAsync();
                else
                {
                    store?.Dispose();
                    folder.Dispose();
                }
            }
            catch (Exception also) { throw new AggregateException(why, also); }
            throw;
        }
    }

    /// <summary>
    /// Without the loops that look every second of the PC's own clock: each is started only for a part that is there, and
    /// <see cref="Second"/> takes their turns. The one loop left, of the running programs, finds <see cref="OnTurn"/> closed.
    /// </summary>
    private void StartWorker()
    {
        string[] looped = [nameof(WorkerPlans.Networks), nameof(WorkerPlans.Sky), nameof(WorkerPlans.RealWeather), nameof(WorkerPlans.Closing),
            nameof(WorkerPlans.Starting), nameof(WorkerPlans.Client), nameof(WorkerPlans.Apps), nameof(WorkerPlans.Handling)];
        var parts = looped.Select(name => typeof(WorkerPlans).GetProperty(name)!).Select(p => (Property: p, Part: p.GetValue(_plans))).ToList();
        foreach (var (property, _) in parts) property.SetValue(_plans, null);
        _worker.Start();
        foreach (var (property, part) in parts) property.SetValue(_plans, part);
    }

    public async Task<JsonNode> Get(string path) => JsonNode.Parse(await _http!.GetStringAsync(path))!;

    public async Task<JsonNode> State()
    {
        await _worker.Command((_, _) => true);
        return await Get("/api/state");
    }

    public async Task<JsonNode> Post(string path, object? body = null)
    {
        using var answer = await _http!.PostAsync(path, JsonContent.Create(body ?? new { }));
        var text = await answer.Content.ReadAsStringAsync();
        Assert.True(answer.IsSuccessStatusCode, $"{path}: {text}");
        return JsonNode.Parse(text)!;
    }

    /// <summary>A Dispatch in a run that is not about the look before it: the airline's list was just read, and no booking is open.</summary>
    public async Task<string> Dispatch(object request)
    {
        if (_plans.Lists is { } lists) Host.JustRead(lists, Now);
        await Post("/api/flights", request);
        FlightId = (await Until(s => s["flight"]?["start"] is not null, "The flight"))["flight"]!["id"]!.GetValue<string>();
        return FlightId;
    }

    /// <summary>The airline's page showed the number of the flight's booking.</summary>
    public Task<bool> Booked(string number) => _worker.Command((s, now) => s.Booked(FlightId!, number, now));

    /// <summary>The flight as its file has it.</summary>
    public Task<StoredFlight?> Stored() => _worker.Command((_, _) => _store.Load(FlightId!));

    /// <summary>A press that is to be refused: the status and the code of the refusal.</summary>
    public async Task<(int Status, string? Code)> Refused(string path, object? body = null)
    {
        using var answer = await _http!.PostAsync(path, JsonContent.Create(body ?? new { }));
        return ((int)answer.StatusCode, JsonNode.Parse(await answer.Content.ReadAsStringAsync())?["error"]?["code"]?.GetValue<string>());
    }

    /// <summary>A setup step as a page sends it: with the version of the setup it has just read.</summary>
    public async Task<JsonNode> Setup(string step, object body)
    {
        var sent = JsonSerializer.SerializeToNode(body)!;
        sent["version"] = (await Get("/api/setup"))["version"]!.GetValue<string>();
        return await Post($"/api/setup/{step}", sent);
    }

    /// <summary>One app wayPoint knows, before the sim, and one the pilot adds, once it runs, with start options and closed again.</summary>
    public async Task AddApps()
    {
        await Post("/api/setup/apps/scan");
        await Setup("apps/app", new { id = "volanta", on = true, moment = "beforeSim" });
        var added = (await Get("/api/apps/choices?from=installed"))["apps"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == "Example Tool")!["id"]!.GetValue<string>();
        await Setup("apps/app", new { id = added, on = true, moment = "simRuns", close = true, options = Options });
    }

    /// <summary>Waits while the flight's time stands still, so when it comes within this wait makes no difference.</summary>
    public async Task<JsonNode> Until(Func<JsonNode, bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            var state = await State();
            if (done(state)) return state;
            Assert.True(DateTime.UtcNow < until, $"{what} never came: {state["flight"]?.ToJsonString()}\n{string.Join("\n", Log)}");
            await Task.Delay(10);
        }
    }

    /// <summary>Every signal up to and with the sample of <paramref name="at"/>, or one second without the sim.</summary>
    public async Task Feed(IEnumerable<SimSignal> signals, DateTimeOffset at)
    {
        Clock.Advance(at - Clock.GetUtcNow());
        var sink = await _source.Sink;
        var sampled = false;
        foreach (var signal in signals)
        {
            sink.TryWrite(signal);
            sampled |= signal is SimSampled;
        }
        // The state is made after each piece of work: a sample that is in, is in it.
        if (!sampled) return;
        using var limit = new CancellationTokenSource(Support.Hung);
        try
        {
            // One published between the look and the wait is in the channel by then, which keeps the newest.
            while (!(_hub.Latest.Sim.LastSampleAt >= at)) await _states.Reader.ReadAsync(limit.Token);
        }
        catch (OperationCanceledException) { Assert.Fail($"The sample of {at:o} never arrived."); }
    }

    /// <summary>SimConnect accepts wayPoint, now.</summary>
    public Task Connect() => Feed([new SimConnected(Clock.GetUtcNow(), "Example sim")], Clock.GetUtcNow());

    /// <summary>The turns of one second of the flight, one after the other.</summary>
    public async Task Second(int second)
    {
        await _worker.Command((s, now) => { s.Tick(now); return true; });
        using (OnTurn.Open()) await _worker.PollLocalAsync(second % 5 == 0);
        await _worker.PollNetworkAsync();
        if (second % 15 == 0) await _worker.PollRealWeatherAsync();
        if (second % 30 == 0) await _worker.PollSkyAsync();
        await _worker.PollStartingAsync();
        await _worker.StartsAnswered();
        await _worker.PollAppsAsync();
        await _worker.AppsAnswered();
        await _worker.PollClientAsync();
        await _worker.PollClosingAsync();
        await _worker.ClosingAnswered();
        if (_hands is not null) await Hands();
        await _worker.Command((_, _) => true);
    }

    /// <summary>What wayPoint does itself, one look each: at Pegasus's window and at the filing page. vPilot does what it was asked before the next second.</summary>
    private async Task Hands()
    {
        using (OnTurn.Open()) await _worker.PollTrackerAsync();
        await _hands!.LookAsync();
        // A command waits in the link; the plugin's answer comes here, not after a second of the PC's own clock.
        foreach (var command in _hands.VPilot.Sent.Skip(_commands).ToList())
        {
            _commands++;
            _hands.VPilot.Say(command.Connect ? new VPilotState.Connected(command.Callsign!, command.Type) : new VPilotState.Disconnected());
        }
        await _worker.Command((_, _) => true);
        // A backup runs beside the flight: it is over before the clock goes on.
        await _backups.Settled;
        await _worker.Command((_, _) => true);
        await _backups.Settled;
    }

    /// <summary>The copies of the logbook, and how many flights each holds.</summary>
    public JsonNode Backups() => new JsonObject(new StoreBackup(_folder.Db, Clock).List().Select(kept =>
    {
        using var copy = FlightStore.Open(Path.Combine(_folder.Path, StoreBackup.FolderName, kept.Name), copyFirst: false);
        return KeyValuePair.Create(kept.Name, (JsonNode?)PinnedFile.Of(copy.LoadNewest("replay", 9, completedOnly: true)
            .Select(f => new { flight = f!.Id == FlightId ? "{flight}" : "another", f.Status })));
    }));

    /// <summary>Seconds in which the sim says nothing.</summary>
    public async Task Pass(int seconds, Func<Task>? each = null)
    {
        for (var i = 0; i < seconds; i++)
        {
            await Feed([], Clock.GetUtcNow().AddSeconds(1));
            await Second((int)(Clock.GetUtcNow() - Support.Example().StartUtc).TotalSeconds);
            if (each is not null) await each();
        }
    }

    public IEnumerable<RouteEndpoint> Routes() => _web.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

    public async ValueTask DisposeAsync()
    {
        try
        {
            _http?.Dispose();
            await _updater.DisposeAsync();
            await _history.DisposeAsync();
            await _real.DisposeAsync();
            await _backups.DisposeAsync();
            await _worker.DisposeAsync();
            await _phone.DisposeAsync();
            await _tablet.DisposeAsync();
            await _web.DisposeAsync();
        }
        finally
        {
            try { _store.Dispose(); }
            finally { _folder.Dispose(); }
        }
        Assert.False(Directory.Exists(_folder.Path), "The run's folder is still there.");
    }

    /// <summary>The real flights of a key, and that they were asked. Where the plugin has no say nothing goes out, and nothing counts.</summary>
    private sealed class Keyed(IKeyedSource of, System.Collections.Concurrent.ConcurrentQueue<string> asked) : IKeyedSource
    {
        public RealSource Of => of.Of;
        public Task<RealRead<CreditUsage>> UsageAsync(SecretKey key, CancellationToken ct) => Noted(of.UsageAsync(key, ct));
        public Task<RealRead<IReadOnlyList<RealFlightSummary>>> LightAsync(SecretKey key, string origin, string destination, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct) =>
            Noted(of.LightAsync(key, origin, destination, from, to, limit, ct));
        public Task<RealRead<RealFlightSummary?>> FullAsync(SecretKey key, string id, CancellationToken ct) => Noted(of.FullAsync(key, id, ct));
        public Task<RealRead<IReadOnlyList<RealTrackPoint>>> TrackAsync(SecretKey key, string id, CancellationToken ct) => Noted(of.TrackAsync(key, id, ct));

        private async Task<RealRead<T>> Noted<T>(Task<RealRead<T>> call)
        {
            var answer = await call;
            if (answer is not RealRead<T>.NoAnswer { Why: RealReason.NotInUse }) asked.Enqueue(Of.Key);
            return answer;
        }
    }

    /// <summary>The same answers, and who asked for them.</summary>
    private sealed class Counted(ILoopback of, System.Collections.Concurrent.ConcurrentQueue<string> asked) : ILoopback
    {
        public void Take(SimSample? sample) => of.Take(sample);
        public ILoopbackReader For(PluginManifest plugin) => new Reader(of.For(plugin), () => asked.Enqueue(plugin.Id));

        private sealed class Reader(ILoopbackReader of, Action asked) : ILoopbackReader
        {
            public Task<Answer<string>> GetAsync(string path, CancellationToken ct)
            {
                asked();
                return of.GetAsync(path, ct);
            }
        }
    }

    private sealed class NoPlace : IResetCopyPlace
    {
        public Task<string?> PickAsync() => Task.FromResult<string?>(null);
    }
}

/// <summary>The programs of an invented PC: they start and close when asked, and what was asked is kept in order.</summary>
internal sealed class PinnedTools : IProgramWatch, IToolStarter, IToolCloser, IAppStarter, IAppCloser
{
    private readonly object _gate = new();
    private readonly HashSet<string> _running = [];
    private readonly List<string> _started = [], _closed = [];

    public FixedApps Apps { private get; set; } = null!;
    /// <summary>The program that stays open when it is asked to close.</summary>
    public string? Stays { get; set; }

    public IReadOnlyList<string> Started { get { lock (_gate) return _started.ToList(); } }
    /// <summary>By name: all are asked at once, so their order says nothing.</summary>
    public IReadOnlyList<string> Closed { get { lock (_gate) return _closed.Order(StringComparer.Ordinal).ToList(); } }

    public void Runs(string tool, bool running)
    {
        lock (_gate) if (running) _running.Add(tool); else _running.Remove(tool);
    }

    public IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools)
    {
        lock (_gate) return tools.ToDictionary(t => t, t => (bool?)_running.Contains(t));
    }

    public Task<StartResult> StartAsync(string tool, CancellationToken ct)
    {
        lock (_gate) (_, _) = (_running.Add(tool), Add(_started, tool));
        return Task.FromResult(StartResult.Started);
    }

    public Task<AppStarted> StartAsync(string path, string options, CancellationToken ct)
    {
        lock (_gate) Add(_started, Path.GetFileName(path));
        return Apps.StartAsync(path, options, ct);
    }

    public Task<ToolClosed> CloseAsync(string tool, string? executable, CancellationToken ct)
    {
        lock (_gate)
        {
            Add(_closed, $"{tool} {executable}");
            if (tool == Stays) return Task.FromResult(new ToolClosed(CloseResult.LeftOpen, LeftOpen.StillOpen));
            _running.Remove(tool);
            return Task.FromResult(new ToolClosed(CloseResult.Closed));
        }
    }

    public Task<ToolClosed> CloseAsync(AppRun run, CancellationToken ct)
    {
        lock (_gate) Add(_closed, Path.GetFileName(run.Path));
        return ((IAppCloser)Apps).CloseAsync(run, ct);
    }

    private static bool Add(List<string> list, string what) { list.Add(what); return true; }
}

/// <summary>A source that answers in the flight's own turns alone; the look of the PC's clock finds it closed and changes nothing.</summary>
internal sealed class OnTurn(object of) : WayPoint.Core.Plugins.ILoopback, IProgramWatch
{
    private static readonly AsyncLocal<bool> Now = new();

    public static IDisposable Open()
    {
        Now.Value = true;
        return new Closing();
    }

    private sealed class Closing : IDisposable
    {
        public void Dispose() => Now.Value = false;
    }

    private T Part<T>() => Now.Value ? (T)of : throw new InvalidOperationException("Not on the flight's turn.");

    public void Take(WayPoint.Core.Sim.SimSample? sample) => Part<WayPoint.Core.Plugins.ILoopback>().Take(sample);
    public WayPoint.Core.Plugins.Contracts.ILoopbackReader For(WayPoint.Core.Plugins.Contracts.PluginManifest plugin) => Part<WayPoint.Core.Plugins.ILoopback>().For(plugin);
    public IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools) => Part<IProgramWatch>().Running(tools);
}

internal sealed class NoUpdate : IUpdateSource
{
    public bool Installed => false;
    public Task<string?> FindAsync(CancellationToken ct) => Task.FromResult<string?>(null);
    public Task DownloadAsync(Action<bool> moved, CancellationToken ct) => Task.CompletedTask;
    public void Apply() { }
}
