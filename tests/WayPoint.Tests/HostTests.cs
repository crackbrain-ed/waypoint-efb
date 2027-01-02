using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using WayPoint.App;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Setup;
using WayPoint.Core.Closing;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

internal sealed class Host : IAsyncDisposable
{
    private readonly TempFolder _folder;
    private readonly bool _ownsFolder;
    private readonly IFlightStore _store;
    private readonly SessionWorker _worker;
    private readonly HistoryService _past;
    private readonly SnapshotHub _hub;
    private readonly WebApplication _web;
    private readonly ManualClock? _windows;
    private readonly TimeProvider? _listsClock;
    private readonly Func<Task>[] _looks;

    private Host(ISimSource source, string webRoot, Func<TempFolder, IFlightStore>? store, TempFolder? folder,
        WayPoint.Core.Network.INetworkSource? vatsim, WayPoint.Core.Aircraft.IInstalledAircraft? installed, TimeSpan? scanCap, string? pin,
        WayPoint.Core.Plugins.IProgramLog? pegasus, Action<string>? tee, ClosingParts? closing,
        WayPoint.Core.Pages.IPageWindowHost? pages, Action<Action>? post, string planPage, string bookPage, StartingParts? starting,
        HandlingParts? handling, IProgramWatch? watch, int history, AppsParts? apps,
        WayPoint.Core.Network.INetworkHistorySource? past, string vatsimHistory, WayPoint.Core.Network.HistoryLimits? limits,
        TimeProvider? vpilotClock, TimeProvider? filingClock, TimeProvider? listsClock, bool quick, bool booksForMe, WayPoint.Core.Events.INetworkEventsSource? events,
        WayPoint.Core.Outside.OutsideCalls? outside, WayPoint.Core.Aircraft.IProfileSource? profiles, Func<IPlanReads, IPlanReads>? simBrief,
        Func<TempFolder, StoreBackup>? backup, WayPoint.Core.Plugins.PluginRegistry? plugins, Func<WebServer.WebParts, WebServer.WebParts>? parted, TimeProvider? windows, TimeProvider? rounds, WayPoint.Core.NetworkClient.IClientLink? client,
        WayPoint.Core.Network.FlownNetwork? pastOn, HandParts? hand, bool cameBack)
    {
        void Note(string line)
        {
            Log.Enqueue(line);
            tee?.Invoke(line);
        }
        (_folder, _ownsFolder) = (folder ?? new TempFolder(), folder is null);
        // A test that brings its folder may start a second program on it: what that one finds was written as the program writes it.
        _store = store?.Invoke(_folder) ?? (_ownsFolder ? QuickStore.Open(_folder.Db) : FlightStore.Open(_folder.Db));
        HistoryFlights.Seed(_store, Path.Combine(AppContext.BaseDirectory, "fixtures", "example-flight-approach.jsonl"), history, Support.Declared, Note);
        // As the program does: the run before is read from the log's end as it was before this start.
        var log = new FileLog(_folder.Path);
        var before = WayPoint.Core.Report.LastRun.Parse(log.Tail());
        var hub = new SnapshotHub { CrashedLastTime = before.Crashed };
        var options = new AppOptions { Port = 0, Sim = SimSourceKind.Replay, Fixture = ExamplePath, Data = _folder.Path, PlanPage = planPage, BookPage = bookPage, NetworkHistory = vatsimHistory };
        var services = Services.Build(options, Example(), Note, source, post, pages, filingClock ?? windows, listsClock, quick ? new QuickClock() : windows, quick ? QuickClock.Times : 1, windows);
        // A test turns on what it is about; a test with its own settings file keeps it.
        if (!File.Exists(Path.Combine(options.DataFolder, "settings.json"))) services.Settings.Save(Plans.Off with { StartTools = true, BookForMe = booksForMe });
        (Pages, FakePage, HandOver) = (services.Pages, services.FakePage!, (WayPoint.Core.Plans.PlanWindow)services.HandOver);
        SimBrief = (FixturePlans)services.Plans;
        Opener = (RecordingUrlOpener)services.Opener;
        var reader = new PlanReader(simBrief?.Invoke(services.Plans) ?? services.Plans, Note);
        var setup = new SetupService(services.Settings, reader, services.Detector, source.Clock)
            { Wallpapers = new WallpaperStore(options.DataFolder, Note) };
        Vatsim = services.FakeNetwork!;
        services.Plugins.SwitchedOn = setup.SwitchedOn;
        // Read only for a test that brings the plugins.
        Func<string?, WayPoint.Core.Plugins.Filled<WayPoint.Core.Plugins.Contracts.ISimWeather>?>? weather = plugins is null ? null : plugins.Filler<WayPoint.Core.Plugins.Contracts.ISimWeather>;
        var session = new FlightSession(new FlightRecorder(_store), new StageRules(), new SessionRules(), source.Kind, () => setup.Settings, Note,
            WayPoint.Core.Tracking.ReportKeeperFile.For(plugins ??= Support.BuiltIns(services.Loopback), options.DataFolder, Note), source.Clock, plugins, new(options.DataFolder, Note)) { LookFile = new(options.DataFolder, Note), AircraftProfiles = plugins.Profiles };
        plugins.SwitchedOn = setup.SwitchedOn;
        var appsService = apps is null ? null : new AppsService(apps, setup, services.Detector, Note);
        Apps = appsService;
        _worker = new SessionWorker(session, source, hub, Note,
            new WorkerPlans(reader, services.Loopback, watch ?? services.Watch, services.Opener, setup)
            {
                Clock = rounds ?? TimeProvider.System,
                Networks = vatsim is null ? services.Networks : id => id == Support.OnVatsim.Id ? vatsim : null, Sky = weather, Connector = services.Connector, NetworkStarted = services.NetworkStarted,
                Installed = installed ?? services.Installed, Aircraft = services.Aircraft, Profiles = profiles is null ? services.Profiles : new(profiles, options.DataFolder, "simbrief", TimeProvider.System, Note, outside, services.Plans.Site), Airframes = services.Airframes, AirlineAirport = services.AirlineAirport, Jumpseat = services.Jumpseat, JumpseatPress = services.JumpseatPress, Outside = outside, Tracking = pegasus is null ? services.Tracking : plugins.Filler<WayPoint.Core.Plugins.Contracts.IFlightTracker>() is { } tracker ? [new(pegasus, tracker)] : [], ScanCap = scanCap ?? TimeSpan.FromSeconds(10), HandOver = services.HandOver, Filing = services.Filing,
                Client = new(client ?? services.Client, vpilotClock ?? TimeProvider.System),
                Closing = closing, Starting = starting, Handling = handling, Front = services.Front, Booking = services.Booking, Sessions = services.Sessions, OwnPages = services.OwnPages, Lists = services.Lists, Events = services.AirlineEvents, BookedWait = TimeSpan.Zero, Apps = appsService, Hand = hand, CameBack = cameBack,
            });
        _windows = windows as ManualClock;
        _listsClock = listsClock ?? windows;
        _looks =
        [
            ((WayPoint.Core.Plans.PlanWindow)services.HandOver).LookAsync, ((WayPoint.Core.Network.FilingWindow)services.Filing).LookAsync,
            services.Lists!.LookAsync, ((WayPoint.Core.Booking.BookingWindow)services.Booking!).LookAsync, services.Jumpseat!.LookAsync, services.AirlineEvents!.LookAsync,
            .. SessionSite.All.Select(site => (Func<Task>)(() => services.Sessions!.LookAsync(site))),
        ];
        FakeBooking = services.FakeBooking!;
        Front = (WayPoint.Core.Starting.ScriptedAppFront)services.Front!;
        FakeFiling = services.FakeFiling!;
        Filing = (WayPoint.Core.Network.FilingWindow)services.Filing;
        Lists = services.Lists!;
        Airframes = services.Airframes;
        VPilot = (ScriptedVPilot)services.Client;
        if (pin is not null) { PinStore.Record = Pins.Cheap(pin); PinStore.State = PinFile.Held; }
        Lock = new PinLock(PinStore, LockClock, () => OpenAsks.Count(hub.Latest), messages: () => OpenAsks.Messages(hub.Latest));
        services.Pages.MayShow = () => Lock.AnyUnlocked;
        _hub = hub;
        _worker.ScreenSeen = () => (hub.Watched && Lock.AnyUnlocked) || hub.DeviceWatched;
        _worker.Locked = () => !Lock.AnyUnlocked;
        var realStore = new WorkerRealStore(_worker, TimeProvider.System);
        Keys = new MemoryKeys(null);
        var calls = new RealWorldCalls(services.KeyedFlights, services.FreeFlights, Keys, realStore, () => setup.Loaded ? setup.Settings.CreditCeiling : null, TimeProvider.System, Note);
        var copies = backup?.Invoke(_folder) ?? new(_folder.Db, TimeProvider.System);
        RealWorld = new RealWorldService(calls, new TwinFinder(calls, realStore, TimeProvider.System), realStore, _worker, setup, Keys, copies, TimeProvider.System, Note);
        _worker.RealWorld = RealWorld;
        setup.RealWorld = RealWorld.View;
        _past = new HistoryService(past ?? services.History, pastOn ?? Support.OnVatsim, _worker, setup, TimeProvider.System, Note,
            limits ?? new() { Pause = TimeSpan.Zero });
        // The phone listener is built through the real code and bound to loopback port 0: any address the pilot picks maps there.
        if (backup is not null) _worker.Backups = Backups = new BackupService(copies, _worker, hub, setup, FoldersOpened.Enqueue, Note);
        WebServer.WebParts? parts = null;
        PhoneListener = new PhoneListener(at =>
        {
            PhoneBuilding?.Invoke(at);
            return WebServer.BuildPhone(parts!, new IPEndPoint(IPAddress.Loopback, 0));
        }, Note);
        Phone = new PhoneAccess(PhoneListener, setup, Lock, Network, Firewall, () => Address.Port, @"C:\Example\WayPoint.App.exe", Note);
        Setup = setup;
        parts = new WebServer.WebParts(_worker, hub, TimeSpan.FromMilliseconds(20), webRoot, Lock, setup, appsService, _past, Phone, RealWorld)
        {
            Events = new EventsService(new WayPoint.Core.Events.NetworkEventsCache(events ?? services.NetworkEvents!, TimeProvider.System, null), null, services.Places, _worker,
                source.Clock.GetUtcNow, TimeProvider.System, Note, outside, Support.OnVatsim.Name, services.Plugins.EventsSiteOf(Support.OnVatsim.Id)),
            Report = new("1.0.8", true, before, () => log.Tail()),
            Backups = Backups,
            Plugins = plugins,
            Own = new(new(options.DataFolder, plugins), plugins, setup, _worker, FoldersOpened.Enqueue, Note),
            // As in every example run: held in memory.
            Tablet = new TabletService(services.Tablet(() => setup.CommunityFolder), setup, Note),
            Opening = new(Opener, Note, TimeProvider.System),
        };
        parts = parted?.Invoke(parts) ?? parts;
        _web = WebServer.Build(options, parts);
    }

    /// <summary>None unless a test gives one.</summary>
    public BackupService? Backups { get; }
    public System.Collections.Concurrent.ConcurrentQueue<string> FoldersOpened { get; } = new();
    public IReadOnlyCollection<int>? BoundPorts => WebServer.BoundPorts(_web, PhoneListener);
    public Func<bool> ScreenSeen => _worker.ScreenSeen;
    public RealWorldService RealWorld { get; private set; } = null!;
    public MemoryKeys Keys { get; private set; } = null!;
    public PhoneListener PhoneListener { get; }
    public PhoneAccess Phone { get; private set; } = null!;
    public SetupService Setup { get; private set; } = null!;
    public AppsService? Apps { get; }
    public FakeHomeNetwork Network { get; } = new();
    public FakeFirewall Firewall { get; } = new();
    /// <summary>Called as the phone listener is built; a test makes it throw or hold the start.</summary>
    public Action<IPEndPoint>? PhoneBuilding { get; set; }

    /// <summary>A browser on a phone: it sends the Host and Origin of the address it opened.</summary>
    public HttpClient PhoneClient()
    {
        var serving = PhoneListener.Serving ?? throw new InvalidOperationException("The phone listener is not serving.");
        var client = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = new Uri($"http://{serving}/"), Timeout = Hung };
        client.DefaultRequestHeaders.Add("Origin", $"http://{serving}");
        return client;
    }

    public async Task<ClientWebSocket> PhoneSocket(string? token = null, string? origin = "", string? cookie = null)
    {
        var serving = PhoneListener.Serving!;
        var socket = new ClientWebSocket();
        if (origin == "") origin = $"http://{serving}";
        if (origin is not null) socket.Options.SetRequestHeader("Origin", origin);
        if (cookie is not null) socket.Options.SetRequestHeader("Cookie", cookie);
        if (token is not null) { socket.Options.AddSubProtocol("waypoint"); socket.Options.AddSubProtocol(token); }
        await socket.ConnectAsync(new Uri($"ws://{serving}/ws"), CancellationToken.None);
        return socket;
    }

    public WayPoint.Core.Pages.IPageWindowHost Pages { get; private set; } = null!;
    public FakePlanPage FakePage { get; private set; } = null!;
    public FakeBookingPages FakeBooking { get; private set; } = null!;
    public WayPoint.Core.Starting.ScriptedAppFront Front { get; private set; } = null!;
    public FakeFilingPage FakeFiling { get; private set; } = null!;
    public WayPoint.Core.Network.FilingWindow Filing { get; private set; } = null!;
    public WayPoint.Core.Booking.Lists.AirlineListWindow Lists { get; private set; } = null!;
    public WayPoint.Core.Aircraft.SavedAirframesFile Airframes { get; }
    public ScriptedVPilot VPilot { get; private set; } = null!;
    /// <summary>One turn of the connecting, as the 1 s poll takes it.</summary>
    public Task ConnectTurn() => _worker.PollClientAsync();
    public WayPoint.Core.Plans.PlanWindow HandOver { get; private set; } = null!;

    /// <summary>The lock runs on its own clock and an in-memory store: tests never reach DPAPI.</summary>
    public InMemoryPinStore PinStore { get; } = new();
    public ManualClock LockClock { get; } = new();
    public PinLock Lock { get; private set; } = null!;

    /// <summary>Every endpoint of the route table with its methods (none for the socket).</summary>
    public IReadOnlyList<(string Pattern, string[] Methods)> Routes() =>
        _web.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Select(e => (e.RoutePattern.RawText!, e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods.ToArray() ?? []))
            .ToList();
    /// <summary>"POST /api/events/read" for each route that is not for this PC only.</summary>
    public IReadOnlyList<string> OpenRoutes() =>
        _web.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(e => !e.Metadata.Any(m => m.GetType().Name == "PcOnly"))
            .SelectMany(e => (e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? ["ANY"]).Select(m => $"{m} {e.RoutePattern.RawText}"))
            .ToList();
    public IReadOnlyList<string> PcOnlyRoutes() =>
        _web.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(e => e.Metadata.Any(m => m.GetType().Name == "PcOnly"))
            .Select(e => e.RoutePattern.RawText!).ToList();
    /// <summary>The routes with the mark that a window opens on the PC.</summary>
    public IReadOnlyList<string> WindowRoutes() =>
        _web.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<OpensWindow>() is not null)
            .SelectMany(e => (e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? ["ANY"]).Select(m => $"{m} {e.RoutePattern.RawText}"))
            .ToList();
    public System.Collections.Concurrent.ConcurrentQueue<string> Log { get; } = new();
    public string DataFolder => _folder.Path;

    /// <summary>Open SimBrief, and the pilot makes the plan there: in wayPoint's window, or in their browser without one.</summary>
    public async Task PlanMade(string id)
    {
        await this.Post($"/api/flights/{id}/plan/open");
        // The press is answered before the page opens in the browser: that is work of its own behind it, done once this round is.
        await _worker.Command((_, _) => true);
        if (HandOver.Making is { } made) Opener.PlanMade(made);
    }
    /// <summary>Cancelled once the web host is told to stop.</summary>
    public CancellationToken Stopping => _web.Lifetime.ApplicationStopping;
    public Task<T> WithPlans<T>(Func<FlightSession, DateTimeOffset, T> look) => _worker.WithPlans(look);
    public Task PollApps() => _worker.PollAppsAsync();
    /// <summary>Every app started so far has been answered for, and the page's state says so.</summary>
    public async Task AppsAnswered()
    {
        await _worker.AppsAnswered();
        await _worker.Command((_, _) => true);
    }
    public Task PollSky() => _worker.PollSkyAsync();
    public Task PollLocal() => _worker.PollLocalAsync();
    public Task PollHand() => _worker.PollHandAsync();
    public Task PollPegasus() => _worker.PollTrackerAsync();
    /// <summary>A connected page, without a socket: dispose by <see cref="Unpage"/>.</summary>
    public System.Threading.Channels.Channel<Snapshot> Page() => _hub.Subscribe();
    public void Unpage(System.Threading.Channels.Channel<Snapshot> page) => _hub.Unsubscribe(page);
    public Snapshot Latest => _hub.Latest;
    public SnapshotHub Hub => _hub;
    public Task PollNetwork() => _worker.PollNetworkAsync();
    public Task PollClosing() => _worker.PollClosingAsync();
    /// <summary>Every tool asked so far has answered, and the page's state says so.</summary>
    public async Task ClosingAnswered()
    {
        await _worker.ClosingAnswered();
        await _worker.Command((_, _) => true);
    }
    /// <summary>
    /// Lets that much of the windows' time pass, to show that nothing more happens. In each step every open window has looked, and
    /// a look still at work is waited for, so no step goes by unseen on a busy PC. A closed window has nothing to look at.
    /// </summary>
    public async Task Pass(double seconds)
    {
        var clock = _windows ?? throw new InvalidOperationException("The host was not started with a clock for its windows.");
        for (var passed = TimeSpan.Zero; passed < TimeSpan.FromSeconds(seconds); passed += ManualClock.Look)
        {
            clock.Advance(ManualClock.Look);
            foreach (var look in _looks) await look();
        }
    }
    /// <summary>A Dispatch of a test that is not about the look before it: the airline's list was just read, and no booking is open.</summary>
    /// <returns>The state with the flight, which stands once the look has ended.</returns>
    /// <param name="opens">Waits for the airline's page too: in the browser it opens by a command behind the start.</param>
    public async Task<JsonElement> Dispatched(object request, bool opens = false)
    {
        var before = Opener.Opened.Count;
        // Each reading has a time of its own, also where the clock stands.
        JustRead(Lists, (_listsClock ?? TimeProvider.System).GetUtcNow().AddTicks(++_listsRead));
        await this.Ok("/api/flights", request);
        // The flight before may still stand there, completed, or one that was only seen in the sim.
        var state = await this.Until(s => s.TryGetProperty("flight", out var flight) && flight.ValueKind == JsonValueKind.Object && flight.GetProperty("status").GetString() == "open"
            && flight.TryGetProperty("start", out var start) && start.ValueKind == JsonValueKind.Object);
        for (var until = DateTime.UtcNow + Hung; opens && Pages is not ScriptedPages && Opener.Opened.Count == before; await Task.Delay(10))
            Assert.True(DateTime.UtcNow < until, "The airline's page was not opened.");
        return state;
    }

    /// <summary>The airline's list as after a reading that found no booking.</summary>
    internal static void JustRead(WayPoint.Core.Booking.Lists.AirlineListWindow lists, DateTimeOffset at)
    {
        foreach (var (field, value) in new (string, object)[] { ("_past", false), ("_at", WayPoint.Core.Booking.Lists.ListsAt.Ready), ("_readAt", at), ("_readShown", at), ("_readBegan", at) })
            typeof(WayPoint.Core.Booking.Lists.AirlineListWindow).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(lists, value);
    }

    private int _listsRead;
    /// <summary>One turn of each of the worker's rounds, as they come by themselves in the program.</summary>
    public async Task Rounds()
    {
        await PollLocal();
        await PollNetwork();
        await _worker.Command((s, now) => { s.Tick(now); return true; });
    }
    public Task PollStarting() => _worker.PollStartingAsync();
    /// <summary>Every program started so far has been answered for, and the page's state says so.</summary>
    public async Task StartsAnswered()
    {
        await _worker.StartsAnswered();
        await _worker.Command((_, _) => true);
    }
    public Task<(CommandResult Result, Snapshot Snapshot)> Cancel(string id) => _worker.CancelAsync(id);
    public Task<T> Command<T>(Func<FlightSession, DateTimeOffset, T> run) => _worker.Command(run);
    public SessionWorker Worker => _worker;
    /// <summary>Stops the worker alone, as the program does before it ends.</summary>
    public async Task StopWorker() => await _worker.DisposeAsync();
    public void SaveNow() => _worker.SaveNow();
    public FixtureNetwork Vatsim { get; private set; } = null!;
    public FixturePlans SimBrief { get; private set; } = null!;
    public RecordingUrlOpener Opener { get; private set; } = null!;

    public Uri Address { get; private set; } = null!;
    public HttpClient Http { get; private set; } = null!;

    /// <param name="folder">A folder the host does not own: it is still there for the next one.</param>
    /// <param name="parted">Changes what the web server is built from, on both listeners.</param>
    /// <param name="windows">The clock of all of wayPoint's windows, for scripted pages: a test moves it, and nothing waits for the PC's.</param>
    /// <param name="rounds">What the worker counts its own rounds on; the PC's clock without one.</param>
    /// <param name="quick">vAMSYS's windows and the invented pages run on <see cref="QuickClock"/>.</param>
    public static async Task<Host> Start(
        ISimSource? source = null, string? webRoot = null, Func<TempFolder, IFlightStore>? store = null, TempFolder? folder = null,
        WayPoint.Core.Network.INetworkSource? vatsim = null, WayPoint.Core.Aircraft.IInstalledAircraft? installed = null, TimeSpan? scanCap = null, string? pin = null,
        WayPoint.Core.Plugins.IProgramLog? pegasus = null, Action<string>? tee = null, ClosingParts? closing = null,
        WayPoint.Core.Pages.IPageWindowHost? pages = null, Action<Action>? post = null, string planPage = "ok", string bookPage = "ok",
        StartingParts? starting = null, HandlingParts? handling = null, IProgramWatch? watch = null, int history = 0,
        AppsParts? apps = null, WayPoint.Core.Network.INetworkHistorySource? past = null,
        string vatsimHistory = "normal", WayPoint.Core.Network.HistoryLimits? limits = null,
        TimeProvider? vpilotClock = null, TimeProvider? filingClock = null, TimeProvider? listsClock = null, bool quick = false, bool booksForMe = false,
        WayPoint.Core.Events.INetworkEventsSource? events = null, WayPoint.Core.Outside.OutsideCalls? outside = null,
        WayPoint.Core.Aircraft.IProfileSource? profiles = null, Func<IPlanReads, IPlanReads>? simBrief = null,
        Func<TempFolder, StoreBackup>? backup = null, WayPoint.Core.Plugins.PluginRegistry? plugins = null, Func<WebServer.WebParts, WebServer.WebParts>? parted = null,
        TimeProvider? windows = null, TimeProvider? rounds = null, WayPoint.Core.NetworkClient.IClientLink? client = null, WayPoint.Core.Network.FlownNetwork? pastOn = null, HandParts? hand = null, bool cameBack = false)
    {
        var host = new Host(source ?? new ReplaySimSource(Example(), 1, TimeSpan.Zero), webRoot ?? "none", store, folder, vatsim, installed, scanCap, pin, pegasus, tee, closing, pages, post, planPage, bookPage, starting, handling, watch, history, apps, past, vatsimHistory, limits, vpilotClock, filingClock, listsClock, quick, booksForMe, events, outside, profiles, simBrief, backup, plugins, parted, windows, rounds, client, pastOn, hand, cameBack);
        await host._web.StartAsync();
        host._worker.Start();
        host.Address = new Uri(host._web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        host.Http = new HttpClient { BaseAddress = host.Address, Timeout = Hung };
        return host;
    }

    /// <summary>The state the pages have. A press is answered just before its state goes out, so that one is waited for.</summary>
    public async Task<JsonElement> State()
    {
        await Round();
        return await Http.GetFromJsonAsync<JsonElement>("/api/state");
    }

    /// <summary>
    /// The sample of this moment is in. Asked of <see cref="Latest"/>, the snapshot /api/state writes out: a flown flight waits here
    /// some 3,000 times, and what a test asserts on it still reads as a page does.
    /// </summary>
    public async Task SampleIn(DateTimeOffset at)
    {
        var began = System.Diagnostics.Stopwatch.StartNew();
        for (var tries = 1; ; tries++)
        {
            await Round();
            if (Latest.Sim.LastSampleAt >= at) return;
            Assert.True(began.Elapsed < Hung, $"the sample at {at:o} never arrived");
            if (tries > 200) await Task.Delay(1);
        }
    }

    /// <summary>Everything asked of the worker before this is done, and its state is out.</summary>
    public async Task Round()
    {
        try { await _worker.Command((_, _) => true).WaitAsync(Hung); }
        // The worker is stopped: its last state stands.
        catch (OperationCanceledException) { }
        // Says whether the PC was starved or the worker stuck: a long thread pool queue is the first.
        catch (TimeoutException e)
        {
            throw new TimeoutException($"The worker did not answer within {Hung.TotalSeconds:0} s; thread pool: {ThreadPool.PendingWorkItemCount} work items waiting, "
                + $"{ThreadPool.ThreadCount} threads, {ThreadPool.CompletedWorkItemCount} done.", e);
        }
    }

    public async Task<ClientWebSocket> Socket(string? origin = null)
    {
        var socket = new ClientWebSocket();
        if (origin is not null) socket.Options.SetRequestHeader("Origin", origin);
        await socket.ConnectAsync(new Uri($"ws://{Address.Authority}/ws"), CancellationToken.None);
        return socket;
    }

    public static async Task<JsonElement> Read(ClientWebSocket socket)
    {
        using var message = new MemoryStream();
        var buffer = new byte[4096];
        using var timeout = new CancellationTokenSource(Hung);
        WebSocketReceiveResult part;
        do
        {
            part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
            message.Write(buffer, 0, part.Count);
        } while (!part.EndOfMessage);
        return JsonDocument.Parse(message.ToArray()).RootElement.Clone();
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await PhoneListener.DisposeAsync();
        await _past.DisposeAsync();
        await RealWorld.DisposeAsync();
        if (Backups is not null) await Backups.DisposeAsync();
        await _worker.DisposeAsync();
        Pages.Dispose();
        await FakePage.DisposeAsync();
        await FakeFiling.DisposeAsync();
        await _web.DisposeAsync();
        _store.Dispose();
        if (_ownsFolder) _folder.Dispose();
    }
}

/// <summary>A flight that flew and lost the sim, so the question is open.</summary>
internal sealed class InterruptedSource : ISimSource
{
    public SimSourceKind Kind => SimSourceKind.Replay;
    public TimeProvider Clock => TimeProvider.System;

    public async Task RunAsync(System.Threading.Channels.ChannelWriter<SimSignal> sink, CancellationToken ct)
    {
        var start = Clock.GetUtcNow().AddSeconds(-20);
        sink.TryWrite(new SimConnected(start, "Example sim"));
        for (var t = 0; t < 10; t++) sink.TryWrite(new SimSampled(start.AddSeconds(t), Air(5000 + t * 30, t)));
        sink.TryWrite(new SimClosed(start.AddSeconds(10)));
        await Task.Delay(Timeout.Infinite, ct);
    }
}

public class WebServerTests
{
    [Fact]
    public async Task A_closed_page_a_closed_sim_and_Done_leave_wayPoint_running()
    {
        var source = VamsysRunTests.AtTheStart();
        await using var host = await Host.Start(source);
        await VamsysRunTests.SetUp(host);
        async Task Running()
        {
            Assert.False(host.Stopping.IsCancellationRequested);
            using var response = await host.Http.GetAsync("/api/state");
            Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        }

        // The one page closes its socket.
        using (var socket = await host.Socket())
        {
            await Host.Read(socket);
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        }
        await Running();

        var flown = await VamsysRunTests.Fly(host, source, "vamsysOffline", (asks, _) => asks.Contains("completePegasus current"));
        await host.Ok($"/api/flights/{flown.Id}/done", new { without = true });
        await Running();

        (await source.Sink).TryWrite(new WayPoint.Core.Sim.SimClosed(source.Hand.GetUtcNow()));
        await host.Until(s => s.GetProperty("sim").GetProperty("state").GetString() == "off");
        await Running();
    }

    [Fact]
    public async Task Replay_streams_all_stages_in_order()
    {
        await using var host = await Host.Start(new ReplaySimSource(Example(), 600, TimeSpan.Zero));
        using var socket = await host.Socket($"http://{host.Address.Authority}");
        var seen = new List<string>();
        var until = DateTime.UtcNow.AddSeconds(20);
        while (seen.LastOrDefault() != "onStand" && DateTime.UtcNow < until)
        {
            var flight = (await Host.Read(socket)).GetProperty("flight");
            if (flight.ValueKind == JsonValueKind.Null) continue;
            foreach (var stage in flight.GetProperty("stages").EnumerateArray().Select(s => s.GetProperty("id").GetString()!))
                if (!seen.Contains(stage)) seen.Add(stage);
        }
        Assert.Equal(["prepare", "taxiOut", "climb", "cruise", "descent", "approach", "taxiIn", "onStand"], seen);
        var state = await host.State();
        Assert.Equal("replay", state.GetProperty("source").GetString());
        Assert.Equal("completed", state.GetProperty("flight").GetProperty("status").GetString());
    }

    private static async Task<string> WaitForInterrupted(Host host)
    {
        for (var i = 0; i < 200; i++, await Task.Delay(25))
        {
            var flight = (await host.State()).GetProperty("flight");
            if (flight.ValueKind != JsonValueKind.Null && flight.GetProperty("status").GetString() == "interrupted")
                return flight.GetProperty("id").GetString()!;
        }
        throw new TimeoutException();
    }

    private static async Task<(HttpStatusCode, JsonElement)> Post(
        Host host, string path, string? origin = null, string? hostHeader = null, JsonElement? question = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (question is { } asked) request.Content = JsonContent.Create(asked);
        if (origin is not null) request.Headers.Add("Origin", origin);
        if (hostHeader is not null) request.Headers.Host = hostHeader;
        using var response = await host.Http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    private static string Code(JsonElement body) => body.GetProperty("error").GetProperty("code").GetString()!;

    [Theory]
    [InlineData("resume")]
    [InlineData("end")]
    public async Task The_answer_returns_the_new_snapshot_and_only_once(string answer)
    {
        await using var host = await Host.Start(new InterruptedSource());
        var id = await WaitForInterrupted(host);
        var question = (await host.State()).GetProperty("flight").GetProperty("interruption");
        var (status, body) = await Post(host, $"/api/flights/{id}/{answer}", $"http://{host.Address.Authority}", question: question);
        Assert.Equal(HttpStatusCode.OK, status);
        if (answer == "resume")
        {
            var flight = body.GetProperty("flight");
            Assert.True(flight.GetProperty("interruption").GetProperty("resumeWaiting").GetBoolean());
            Assert.True(flight.GetProperty("figures").GetProperty("readable").GetBoolean());
            Assert.NotEmpty(flight.GetProperty("profile").GetProperty("points").EnumerateArray());
            Assert.Equal(JsonValueKind.Number, flight.GetProperty("interruption").GetProperty("lastSeen").GetProperty("altitudeFt").ValueKind);
            var state = (await host.State()).GetProperty("flight");
            Assert.True(state.TryGetProperty("figures", out _) && state.TryGetProperty("profile", out _));
        }
        else Assert.Equal(JsonValueKind.Null, body.GetProperty("flight").ValueKind);

        (status, body) = await Post(host, $"/api/flights/{id}/resume", question: question);
        Assert.Equal((HttpStatusCode.Conflict, "not-interrupted"), (status, Code(body)));
    }

    [Theory]
    [InlineData("resume")]
    [InlineData("end")]
    public async Task An_answer_to_another_question_or_to_none_is_refused(string answer)
    {
        await using var host = await Host.Start(new InterruptedSource());
        var id = await WaitForInterrupted(host);
        var path = $"/api/flights/{id}/{answer}";
        var (status, body) = await Post(host, path);
        Assert.Equal((HttpStatusCode.BadRequest, "no-question"), (status, Code(body)));

        var asked = JsonNode.Parse((await host.State()).GetProperty("flight").GetProperty("interruption").GetRawText())!;
        asked["at"] = "2020-01-01T00:00:00+00:00";
        (status, body) = await Post(host, path, question: asked.Deserialize<JsonElement>());

        Assert.Equal((HttpStatusCode.Conflict, "question-changed"), (status, Code(body)));
        Assert.Equal("interrupted", (await host.State()).GetProperty("flight").GetProperty("status").GetString());
    }

    private sealed class BrokenStore(IFlightStore inner) : IFlightStore
    {
        public StoredFlight? Load(string id) => inner.Load(id);
        public IReadOnlyList<RecentFlight> LoadRecent(int count) => inner.LoadRecent(count);
        public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => inner.LoadNewest(source, count, completedOnly);
        public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => inner.LoadAirports(source, flightIds);
        public StoredFlight? LoadUnfinished() => inner.LoadUnfinished();
        public IReadOnlyList<TrackRow> LoadTrack(string id) => inner.LoadTrack(id);
        public void Save(FlightBatch batch) => throw new StoreException("store-unavailable", "full");
        public void RequestResume(string id, DateTimeOffset at) => inner.RequestResume(id, at);
        public void Resume(ResumeBatch batch) => inner.Resume(batch);
        public void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) => inner.EndAsIncomplete(id, kept);
        public void Cancel(string id, CancelledFlight cancelled) => inner.Cancel(id, cancelled);
        public IReadOnlyList<CancelledFlight> LoadCancelled() => inner.LoadCancelled();
        public void Discard(string id) => inner.Discard(id);
        public void Dispose() => inner.Dispose();
        public void SavePlan(string flightId, PlanRecord plan) => inner.SavePlan(flightId, plan);
        public PlanRecord? LoadPlan(string flightId) => inner.LoadPlan(flightId);
        public NetworkRows LoadNetwork(string flightId) => inner.LoadNetwork(flightId);
        public IReadOnlyList<EventRow> LoadEvents(string id) => inner.LoadEvents(id);
        public IReadOnlyList<WayPoint.Core.Insights.Metric> LoadMetrics(string flightId) => inner.LoadMetrics(flightId);
        public void SaveMetrics(string flightId, IReadOnlyList<WayPoint.Core.Insights.Metric> metrics) => inner.SaveMetrics(flightId, metrics);
        public IReadOnlyList<EarlierFlight> LoadEarlier(string flightId) => inner.LoadEarlier(flightId);
        public IReadOnlyList<EarlierFlight> LoadCompleted(string source) => inner.LoadCompleted(source);
        public TrackEnds LoadEnds(string id) => inner.LoadEnds(id);
        public IReadOnlyList<CoachingRow> LoadCoaching() => inner.LoadCoaching();
        public void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) => inner.SaveCoaching(kind, rows);
        public DateTimeOffset? LoadSince(string topic) => inner.LoadSince(topic);
        public IReadOnlyList<ImportedSession> LoadImported(string origin) => inner.LoadImported(origin);
        public int SaveImported(string origin, string source, IReadOnlyList<WayPoint.Core.Network.HistorySession> sessions, DateTimeOffset at) => inner.SaveImported(origin, source, sessions, at);
        public int RemoveImported(string origin) => inner.RemoveImported(origin);
        public void SaveReal(string flightId, string provider, string kind, string body, string? attribution, DateTimeOffset receivedAt) => inner.SaveReal(flightId, provider, kind, body, attribution, receivedAt);
        public WayPoint.Core.Recording.RealRow? LoadReal(string flightId, string kind) => inner.LoadReal(flightId, kind);
        public int PurgeReal(DateTimeOffset now) => inner.PurgeReal(now);
        public bool RebuildOnce() => inner.RebuildOnce();
        public void SaveTwin(string flightId, WayPoint.Core.Recording.TwinRecord twin) => inner.SaveTwin(flightId, twin);
        public WayPoint.Core.Recording.TwinRecord? LoadTwin(string flightId) => inner.LoadTwin(flightId);
        public WayPoint.Core.Recording.ApproachRecord? LoadApproach(string flightId) => inner.LoadApproach(flightId);
        public void SaveApproach(string flightId, WayPoint.Core.Recording.ApproachRecord approach) => inner.SaveApproach(flightId, approach);
        public WayPoint.Core.Recording.BriefingRecord? LoadBriefing(string flightId) => inner.LoadBriefing(flightId);
        public void SaveBriefing(string flightId, WayPoint.Core.Recording.BriefingRecord briefing) => inner.SaveBriefing(flightId, briefing);
        public IReadOnlyList<string> TwinsAwaitingFull(DateTimeOffset since) => inner.TwinsAwaitingFull(since);
        public void SaveCall(string provider, string call, int credits, DateTimeOffset at) => inner.SaveCall(provider, call, credits, at);
        public int CreditsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CreditsBetween(provider, from, to);
        public int CallsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CallsBetween(provider, from, to);
        public DateTimeOffset? HeldUntil(string provider) => inner.HeldUntil(provider);
        public void Hold(string provider, DateTimeOffset until) => inner.Hold(provider, until);
        public void Unhold(string provider) => inner.Unhold(provider);
    }

    [Fact]
    public async Task A_store_that_cannot_save_answers_503()
    {
        await using var host = await Host.Start(new InterruptedSource(), store: f => new BrokenStore(FlightStore.Open(f.Db)));
        var id = await WaitForInterrupted(host);
        var question = (await host.State()).GetProperty("flight").GetProperty("interruption");
        var (status, body) = await Post(host, $"/api/flights/{id}/end", question: question);
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "store-unavailable"), (status, Code(body)));
        Assert.Equal("failed", (await host.State()).GetProperty("recorder").GetProperty("state").GetString());
        Assert.Contains("wayPoint keeps trying", await host.Worker.NotSavedAsync());
    }

    [Fact]
    public async Task What_is_not_saved_yet_is_saved_before_an_exit_asks()
    {
        await using var host = await Host.Start();
        while (!await host.Command((s, _) => s.NotSaved is not null)) await Task.Delay(20);
        Assert.Null(await host.Worker.NotSavedAsync());
    }

    [Theory]
    [InlineData("/api/state")]
    [InlineData("/")]
    public async Task Refuses_a_foreign_host_on_get(string path)
    {
        await using var host = await Host.Start();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = $"example.com:{host.Address.Port}";
        using var response = await host.Http.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((HttpStatusCode.Forbidden, "host-refused"), (response.StatusCode, Code(body)));
    }

    [Fact]
    public async Task Refuses_a_foreign_host_on_the_socket()
    {
        await using var host = await Host.Start();
        using var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        socket.Options.SetRequestHeader("Host", $"example.com:{host.Address.Port}");
        await Assert.ThrowsAsync<WebSocketException>(() => socket.ConnectAsync(new Uri($"ws://{host.Address.Authority}/ws"), CancellationToken.None));
        Assert.Equal(HttpStatusCode.Forbidden, socket.HttpStatusCode);
    }

    [Fact]
    public async Task Refuses_a_foreign_origin_and_host()
    {
        await using var host = await Host.Start();
        var (status, body) = await Post(host, "/api/flights/x/end", origin: "http://example.com");
        Assert.Equal((HttpStatusCode.Forbidden, "origin-refused"), (status, Code(body)));
        (status, body) = await Post(host, "/api/flights/x/end", hostHeader: $"example.com:{host.Address.Port}");
        Assert.Equal((HttpStatusCode.Forbidden, "host-refused"), (status, Code(body)));
        await Assert.ThrowsAsync<WebSocketException>(() => host.Socket("http://example.com"));
        await Assert.ThrowsAsync<WebSocketException>(() => host.Socket("null"));
    }
}

public class FlightRouteTests
{
    private static readonly object Typed = new { scenario = "justFly", from = "XEXA", to = "XEXB" };

    private static async Task<(HttpStatusCode, JsonElement)> Send(
        Host host, HttpMethod method, string path, object? body = null, string? origin = null, string? hostHeader = null, string? raw = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (raw is not null) request.Content = new StringContent(raw, System.Text.Encoding.UTF8, "application/json");
        if (origin is not null) request.Headers.Add("Origin", origin);
        if (hostHeader is not null) request.Headers.Host = hostHeader;
        using var response = await host.Http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    private static Task<(HttpStatusCode, JsonElement)> Post(Host host, string path, object? body = null) => Send(host, HttpMethod.Post, path, body);
    private static Task<(HttpStatusCode, JsonElement)> Get(Host host, string path) => Send(host, HttpMethod.Get, path);

    private static (HttpStatusCode, string, string) Refusal((HttpStatusCode Status, JsonElement Body) answer)
    {
        var error = answer.Body.GetProperty("error");
        return (answer.Status, error.GetProperty("code").GetString()!, error.GetProperty("message").GetString()!);
    }

    [Theory]
    [InlineData("""{"scenario":"justFly","from":"XE"}""", "bad-code", "Type a four-letter airport code.")]
    [InlineData("not json", "bad-code", "Type a four-letter airport code.")]
    [InlineData("""{"scenario":"cargo","from":"XEXA"}""", "unknown-scenario", "wayPoint can't fly that scenario yet.")]
    public async Task A_bad_Start_is_refused(string body, string code, string message)
    {
        await using var host = await Host.Start(new QuietSource());
        Assert.Equal((HttpStatusCode.BadRequest, code, message), Refusal(await Send(host, HttpMethod.Post, "/api/flights", raw: body)));
        Assert.Equal(JsonValueKind.Null, (await host.State()).GetProperty("flight").ValueKind);
    }

    private sealed class Hanging : WayPoint.Core.Aircraft.IInstalledAircraft
    {
        public CancellationToken Seen;
        public WayPoint.Core.Aircraft.InstalledAircraft Read(CancellationToken ct)
        {
            Seen = ct;
            ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
            return WayPoint.Core.Aircraft.InstalledAircraft.Of(WayPoint.Core.Aircraft.ScanState.Read);
        }
    }

    [Fact]
    public async Task The_fake_flight_offers_the_fixture_liveries_and_a_planned_Start_is_remembered()
    {
        await using var host = await Host.Start(new QuietSource());
        await host.SetUp();
        var state = await host.Until(s => s.TryGetProperty("offer", out var o) && o.GetProperty("scan").GetString() == "read");
        Assert.Equal(["X-EXMP", "X-EXMQ", "X-EXMR"],
            state.GetProperty("offer").GetProperty("aircraft").EnumerateArray().Select(a => a.GetProperty("registration").GetString()!).Order());
        Assert.Equal(HttpStatusCode.OK, (await Post(host, "/api/flights", Calls.Offline)).Item1);
        var file = Path.Combine(host.DataFolder, "replay", "aircraft.json");
        await host.Until(_ => File.Exists(file));
        var text = File.ReadAllText(file);
        Assert.Contains("X-EXMP", text);
        Assert.Contains("XMP123", text);
    }

    [Fact]
    public async Task A_refused_Start_remembers_nothing_and_an_accepted_one_does()
    {
        await using var host = await Host.Start(new QuietSource());
        await host.SetUp();
        var file = Path.Combine(host.DataFolder, "replay", "aircraft.json");
        var refused = """{"scenario":"simbriefOffline","from":"XEXA","to":"XEXB","registration":"X-EXMP","aircraftType":"XTWN","callsign":"XMP123","departureTime":"99:99"}""";
        Assert.NotEqual(HttpStatusCode.OK, (await Post(host, "/api/flights", refused)).Item1);
        await Task.Delay(300);
        Assert.False(File.Exists(file));
        Assert.Equal(HttpStatusCode.OK, (await Post(host, "/api/flights", Calls.Offline)).Item1);
        await host.Until(_ => File.Exists(file));
    }

    [Fact]
    public async Task A_hanging_scan_says_cant_tell_and_Start_works()
    {
        var hanging = new Hanging();
        await using var host = await Host.Start(new QuietSource(), installed: hanging, scanCap: TimeSpan.FromMilliseconds(200));
        var state = await host.Until(s => s.GetProperty("offer").GetProperty("scan").GetString() == "cantTell");
        Assert.Equal("cantTell", state.GetProperty("offer").GetProperty("scan").GetString());
        Assert.True(hanging.Seen.IsCancellationRequested);
        Assert.Equal(HttpStatusCode.OK, (await Post(host, "/api/flights", Typed)).Item1);
    }

    [Theory]
    [InlineData("""{"scenario":"simbriefOffline","from":"XEXA","to":"XEXB","aircraftType":"XTWN","departureTime":"10:40"}""", "setup-needed")]
    public async Task A_planned_Start_without_setup_is_answered_before_the_new_checks(string body, string code)
    {
        await using var host = await Host.Start(new QuietSource());
        Assert.Equal(code, Refusal(await Send(host, HttpMethod.Post, "/api/flights", raw: body)).Item2);
    }

    [Fact]
    public async Task Start_answers_the_snapshot_and_a_second_one_is_refused()
    {
        await using var host = await Host.Start(new QuietSource());
        var answers = await Task.WhenAll(Post(host, "/api/flights", Typed), Post(host, "/api/flights", Typed));

        var ok = Assert.Single(answers, a => a.Item1 == HttpStatusCode.OK);
        Assert.Equal("XEXA", ok.Item2.GetProperty("flight").GetProperty("start").GetProperty("from").GetString());
        var refused = Assert.Single(answers, a => a.Item1 != HttpStatusCode.OK);
        Assert.Equal((HttpStatusCode.Conflict, "flight-open", "A flight is still open. Finish it, or end it on Fly, under More."), Refusal(refused));
    }

    [Fact]
    public async Task Done_and_debrief_refuse_what_is_not_finished()
    {
        await using var host = await Host.Start(new QuietSource());
        var (_, state) = await Post(host, "/api/flights", Typed);
        var id = state.GetProperty("flight").GetProperty("id").GetString();
        var unfinished = (HttpStatusCode.Conflict, "not-completed", "The flight is not finished.");

        Assert.Equal(unfinished, Refusal(await Post(host, $"/api/flights/{id}/done")));
        Assert.Equal(unfinished, Refusal(await Post(host, "/api/flights/other/done")));
        Assert.Equal(unfinished, Refusal(await Get(host, $"/api/flights/{id}/debrief")));
        Assert.Equal((HttpStatusCode.NotFound, "no-flight", "wayPoint has no such flight."), Refusal(await Get(host, "/api/flights/other/debrief")));
    }

    [Fact]
    public async Task A_store_that_is_not_open_answers_503()
    {
        await using var host = await Host.Start(new QuietSource(),
            store: _ => new ReopeningStore(() => throw new StoreException("store-unavailable", "locked")));

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "store-unavailable", "wayPoint can't save the flight. Nothing was changed."),
            Refusal(await Post(host, "/api/flights", Typed)));
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "store-unavailable", "Your flights file was not read."),
            Refusal(await Get(host, "/api/flights/x/debrief")));
        Assert.Equal(JsonValueKind.Null, (await host.State()).GetProperty("recent").ValueKind);
    }

    [Fact]
    public async Task Cancel_answers_with_the_snapshot_and_refuses_in_words()
    {
        var source = new PumpedSource();
        await using var host = await Host.Start(source);
        var id = (await host.Ok("/api/flights", Typed)).GetProperty("flight").GetProperty("id").GetString();
        Assert.Equal((HttpStatusCode.NotFound, "no-flight", "wayPoint has no such flight."), Refusal(await Post(host, "/api/flights/x/cancel")));
        var after = await host.Ok($"/api/flights/{id}/cancel");
        Assert.Equal(JsonValueKind.Null, after.GetProperty("flight").ValueKind);
        Assert.Equal("XEXA", after.GetProperty("offer").GetProperty("kept").GetProperty("from").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Post(host, $"/api/flights/{id}/cancel")).Item1);

        // Engines running with no stage yet: wayPoint doesn't know that it has not left.
        var open = (await host.Ok("/api/flights", Typed)).GetProperty("flight").GetProperty("id").GetString();
        var sink = await source.Sink;
        sink.TryWrite(new SimConnected(source.Hand.GetUtcNow(), "MSFS 2024"));
        sink.TryWrite(new SimRunning(source.Hand.GetUtcNow(), true));
        sink.TryWrite(new SimSampled(source.Hand.GetUtcNow(), Ground(0, true)));
        var running = await Until(host, s => s.GetProperty("flight").GetProperty("active").GetBoolean());
        Assert.False(running.GetProperty("flight").TryGetProperty("canCancel", out _));
        Assert.Equal((HttpStatusCode.Conflict, "not-cancellable", "This flight can't be cancelled: it has left its stand, or wayPoint doesn't know if it has. End it instead."),
            Refusal(await Post(host, $"/api/flights/{open}/cancel")));
    }

    [Theory]
    [InlineData("/api/flights")]
    [InlineData("/api/flights/x/done")]
    [InlineData("/api/flights/x/report/send")]
    [InlineData("/api/flights/x/report/sent")]
    [InlineData("/api/flights/x/cancel")]
    public async Task The_new_posts_are_guarded(string path)
    {
        await using var host = await Host.Start(new QuietSource());
        var origin = await Send(host, HttpMethod.Post, path, Typed, origin: "http://example.com");
        Assert.Equal((HttpStatusCode.Forbidden, "origin-refused"), (origin.Item1, Refusal(origin).Item2));
        var foreign = await Send(host, HttpMethod.Post, path, Typed, hostHeader: $"example.com:{host.Address.Port}");
        Assert.Equal("host-refused", Refusal(foreign).Item2);
        var read = await Send(host, HttpMethod.Get, "/api/flights/x/debrief", hostHeader: $"example.com:{host.Address.Port}");
        Assert.Equal("host-refused", Refusal(read).Item2);
    }

    private static async Task<JsonElement> Until(Host host, Func<JsonElement, bool> done)
    {
        for (var i = 0; i < 1200; i++, await Task.Delay(25))
        {
            var state = await host.State();
            if (done(state)) return state;
        }
        throw new TimeoutException();
    }

    [Fact]
    public async Task A_flight_goes_from_Start_to_Done_and_reads_the_same_after_a_restart()
    {
        using var folder = new TempFolder();
        // Played at the pace the worker takes it: a replay at 600x floods its queue on a busy PC.
        var source = new PumpedSource();
        string id, debrief;
        await using (var host = await Host.Start(source, folder: folder))
        {
            Assert.Equal(JsonValueKind.Null, (await host.State()).GetProperty("flight").ValueKind);
            var (status, started) = await Post(host, "/api/flights", Typed);
            Assert.Equal(HttpStatusCode.OK, status);
            id = started.GetProperty("flight").GetProperty("id").GetString()!;
            await host.Fly(source, Example(), s => s.GetProperty("flight").ValueKind != JsonValueKind.Null
                && s.GetProperty("flight").GetProperty("status").GetString() == "completed"
                && s.GetProperty("recorder").GetProperty("state").GetString() == "idle");

            var (read, body) = await Get(host, $"/api/flights/{id}/debrief");
            Assert.Equal(HttpStatusCode.OK, read);
            debrief = body.GetRawText();
            DateTimeOffset Time(JsonElement e, string name) => e.GetProperty(name).GetDateTimeOffset();
            var figures = body.GetProperty("figures");
            DateTimeOffset Clock(string time) => DateTimeOffset.Parse($"2026-01-10T{time}Z");
            Assert.Equal(
                (Clock("10:03:09"), Clock("10:07:51"), Clock("10:19:56"), Clock("10:29:23"), Clock("10:44:20"), Clock("10:47:10")),
                (Time(figures, "offBlocksAt"), Time(figures, "takeOffAt"), Time(body, "topOfClimbAt"), Time(body, "topOfDescentAt"),
                    Time(figures, "landedAt"), Time(figures, "onBlocksAt")));
            var touchdown = figures.GetProperty("touchdown");
            Assert.Equal((150d, -3.2, 1.1), (touchdown.GetProperty("rateFpm").GetDouble(),
                touchdown.GetProperty("pitchDeg").GetDouble(), touchdown.GetProperty("bankDeg").GetDouble()));
            Assert.Equal("XEXB", body.GetProperty("start").GetProperty("to").GetString());
            // The stage list on the flight's screen and the debrief name one top of descent.
            var descent = Assert.Single((await host.State()).GetProperty("flight").GetProperty("stages").EnumerateArray(),
                s => s.GetProperty("id").GetString() == "descent");
            Assert.Equal(Time(body, "topOfDescentAt"), Time(descent, "at"));

            var (done, after) = await Post(host, $"/api/flights/{id}/done");
            Assert.Equal(HttpStatusCode.OK, done);
            Assert.True(after.GetProperty("flight").GetProperty("closed").GetBoolean());
            Assert.Equal(id, Assert.Single(after.GetProperty("recent").EnumerateArray()).GetProperty("id").GetString());
        }

        await using var again = await Host.Start(new QuietSource(), folder: folder);
        Assert.Equal(JsonValueKind.Null, (await again.State()).GetProperty("flight").ValueKind);
        Assert.Equal(debrief, (await Get(again, $"/api/flights/{id}/debrief")).Item2.GetRawText());
    }
}

[Collection(WebView2Tests.Shown)]
public class WindowWatchingTests
{
    [RuntimeFact]
    public async Task A_window_off_the_screen_is_nobody_watching_and_any_other_page_is()
    {
        await using var host = await Host.Start(new QuietSource(), Path.Combine(AppContext.BaseDirectory, "page"));
        using var rig = new DesktopRig();
        var window = rig.Make(host.Address);
        host.Hub.WindowShown = () => window.OnScreen;
        Assert.False(host.Hub.Watched);
        window.Open();
        await DesktopRig.Until(() => host.Hub.Watched, "the shown window to count");

        rig.Minimise(window);
        await DesktopRig.Until(() => !host.Hub.Watched, "minimised not to count");
        window.Open();
        await DesktopRig.Until(() => host.Hub.Watched, "back to count");
        await rig.PressClose(window);
        Assert.False(host.Hub.Watched);
        using var socket = await host.Socket();
        await Host.Read(socket);
        Assert.True(host.Hub.Watched);
    }
}

public class BuiltPageTests
{
    [Fact]
    public async Task The_built_page_and_its_assets_are_served()
    {
        await using var host = await Host.Start(webRoot: Path.Combine(AppContext.BaseDirectory, "page"));
        using var page = await host.Http.GetAsync("/");
        Assert.Equal("text/html", page.Content.Headers.ContentType!.MediaType);
        var assets = Regex.Matches(await page.Content.ReadAsStringAsync(), "(?:src|href)=\"(/assets/[^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Contains(assets, a => a.EndsWith(".js"));
        Assert.Contains(assets, a => a.EndsWith(".css"));
        // The two cuts of the typeface, asked for before the styles that name them.
        Assert.Equal(2, assets.Count(a => a.EndsWith(".ttf")));
        foreach (var asset in assets)
        {
            using var response = await host.Http.GetAsync(asset);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var type = Path.GetExtension(asset) switch { ".js" => "text/javascript", ".css" => "text/css", ".ttf" => "application/x-font-ttf", _ => "none expected" };
            Assert.Equal(type, response.Content.Headers.ContentType!.MediaType);
        }
    }
}

public class AppOptionsTests
{
    [Fact]
    public void Defaults()
    {
        var o = AppOptions.Parse([]);
        Assert.Equal(("127.0.0.1", 9317, SimSourceKind.Real, 1d, 0d), (o.Bind, o.Port, o.Sim, o.Speed, o.From));
        Assert.EndsWith(Path.Combine("wayPoint", "waypoint.sqlite"), o.Database);
    }

    [Fact]
    public void The_command_line_wins_over_the_settings_file()
    {
        var o = AppOptions.Parse(["--port", "1234", "--speed=30"], """{"Port": 9000, "Bind": "localhost"}""");
        Assert.Equal((1234, 30d, "localhost"), (o.Port, o.Speed, o.Bind));
    }

    [Fact]
    public void The_SELCAL_is_passed_only_where_the_settings_file_says_so()
    {
        Assert.False(AppOptions.Parse([]).PassSelcal);
        Assert.False(AppOptions.Parse([], File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))).PassSelcal);
        Assert.True(AppOptions.Parse([], """{"VPilot": {"PassSelcal": true}}""").PassSelcal);
        Assert.Throws<OptionsException>(() => AppOptions.Parse([], """{"VPilot": {"PassSelcal": "ABCD"}}"""));
        Assert.Throws<OptionsException>(() => AppOptions.Parse([], """{"VPilot": {"Other": true}}"""));
    }

    [Theory]
    [InlineData("--bind", "0.0.0.0")]
    [InlineData("--bind", "192.168.1.10")]
    [InlineData("--colour", "blue")]
    [InlineData("--sim", "other")]
    [InlineData("--sim", "fake")]
    [InlineData("--port", "70000")]
    [InlineData("--speed", "NaN")]
    public void Bad_values_are_refused(string key, string value) =>
        Assert.Throws<OptionsException>(() => AppOptions.Parse([key, value]));

    [Fact]
    public void Replay_uses_its_own_folder()
    {
        var replay = AppOptions.Parse(["--sim", "fake", "--fixture", "x"]);
        Assert.EndsWith(Path.Combine("wayPoint", "replay", "waypoint.sqlite"), replay.Database);
        var chosen = AppOptions.Parse(["--sim", "fake", "--fixture", "x", "--data", @"C:\data"]);
        Assert.Equal(@"C:\data\replay\waypoint.sqlite", chosen.Database);
    }
}

public class SimConnectReadOnlyTests
{
    private static readonly string[] Allowed =
    [
        "AddToDataDefinition", "RegisterDataDefineStruct", "RequestDataOnSimObject", "SubscribeToSystemEvent", "RequestSystemState",
        "GetLastSentPacketID", "ReceiveMessage", "Dispose", "SIMCONNECT_UNUSED", "SIMCONNECT_OBJECT_ID_USER",
        // The airport's map, read: the list, the fields of a row and the rows.
        "RequestFacilitiesList_EX1", "AddToFacilityDefinition", "RegisterFacilityDataDefineStruct", "RequestFacilityData",
    ];

    [Fact]
    public void Only_reading_calls_are_used()
    {
        var code = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sources", "SimConnectLink.cs"));
        code = Regex.Replace(code, @"(?m)^using .*$|//.*$", "");
        var members = Regex.Matches(code, @"\b(?:sim|SimConnect)\s*[?!]?\.\s*(\w+)")
            .Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.Contains("ReceiveMessage", members);
        Assert.All(members, m => Assert.True(Allowed.Contains(m) || m.StartsWith("OnRecv"), $"SimConnect.{m} is not allowed"));
    }

    [Fact]
    public void No_other_file_references_simconnect()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var others = Directory.EnumerateFiles(Path.Combine(root!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && Path.GetFileName(f) != "SimConnectLink.cs")
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"Microsoft\.FlightSimulator|\bSimConnect\s+\w+\s*[;=]|new SimConnect\("));
        Assert.Empty(others);
    }
}

internal sealed class FakeHomeNetwork : WayPoint.Core.Lock.IHomeNetwork
{
    public List<WayPoint.Core.Lock.NicAddress> Nics { get; set; } =
    [
        new("Ethernet", IPAddress.Parse("10.0.0.20"), true, false, false, false),
        new("Wi-Fi", IPAddress.Parse("192.168.0.20"), true, false, false, true),
    ];

    public IReadOnlyList<WayPoint.Core.Lock.NicAddress> Read() => Nics.ToList();
}

internal sealed class FakeFirewall : WayPoint.Core.Lock.IFirewallCheck
{
    public WayPoint.Core.Lock.FirewallGuess Guess { get; set; } = WayPoint.Core.Lock.FirewallGuess.Open;
    public WayPoint.Core.Lock.FirewallGuess Check(int port, string exePath) => Guess;
}
