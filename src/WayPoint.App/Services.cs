using WayPoint.Core.Outside;
using System.Reflection;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Apps;
using WayPoint.Core.Booking;
using WayPoint.Core.Closing;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Replay;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Tracking;

namespace WayPoint.App;

/// <summary>The one place that chooses between the real world and fixtures. Real clients only with --sim real.</summary>
public sealed record Services(
    ISimSource Sim, IPlanReads Plans, ILoopback Loopback, IProgramDetector Detector, IProgramWatch Watch,
    IUrlOpener Opener, ISettingsStore Settings, Func<string, INetworkSource?> Networks, INetworkConnector Connector,
    IInstalledAircraft Installed, IReadOnlyList<FlightTracking> Tracking, AircraftMemoryFile Aircraft,
    IProgramWatch ClosingWatch, IToolCloser Closer,
    IPageWindowHost Pages, IPlanHandOver HandOver, IBookingHandOver? Booking, IProgramWatch StartingWatch, IToolStarter Starter,
    ITrackerWindow TrackerWindow, SiteSessions Sessions)
{
    /// <summary>Told of each accepted Start; only the fixture source's script cares.</summary>
    public Action<DateTimeOffset>? NetworkStarted { get; init; }
    /// <summary>Brings the tracker's window forward or starts it.</summary>
    public IAppFront? Front { get; init; }
    /// <summary>Told each closing round, so Windows' question for programs that run as administrator is asked once per round.</summary>
    public Action<int>? ClosingRound { get; init; }

    /// <summary>The host service of this type for this plugin alone; null for one wayPoint does not have yet.</summary>
    public static Func<PluginManifest, Type, IHostService?> HostParts(ILoopback loopback, PluginPc pc, PluginOutside outside, PluginPages pages,
        ClientPipe? pipe = null, OwnWindows? windows = null) =>
        (plugin, service) => service == typeof(ILoopbackReader) ? loopback.For(plugin)
            : service == typeof(IOutsideClient) ? outside.For(plugin)
            : service == typeof(IOwnPages) ? pages.For(plugin) : service == typeof(ICompanionPipe) ? pipe?.For(plugin)
            : pc.For(plugin, service) ?? windows?.For(plugin, service);

    /// <summary>The windows of the plugins. The worker gives them the airline's address of the settings it holds.</summary>
    public required PluginPages OwnPages { get; init; }

    /// <summary>The plugins this wayPoint was built with, the same on every source.</summary>
    public required PluginRegistry Plugins { get; init; }

    /// <summary>The pilot's own aircraft profiles, from the folder in the data folder.</summary>
    public required OwnProfiles Own { get; init; }

    /// <summary>The real flight's source with a key: invented answers on a fake run, the service itself only on a real sim.</summary>
    public required IKeyedSource KeyedFlights { get; init; }

    /// <summary>The planner's public airframe list and its copy, and the pilot's own airframes.</summary>
    public required ProfileShelf Profiles { get; init; }
    public required SavedAirframesFile Airframes { get; init; }
    public required WayPoint.Core.Booking.AirlineAirportFile AirlineAirport { get; init; }
    public required JumpseatPressFile JumpseatPress { get; init; }

    /// <summary>The count and the limits of every call outside; null on the fake source, which makes none.</summary>
    public OutsideCalls? Outside { get; init; }

    /// <summary>Which wayPoint is the latest; nothing is read on the fake source.</summary>
    public WayPoint.Core.Updates.ILatestSource? Latest { get; init; }

    /// <summary>The list of the apps' newest versions; an invented one on the fake source, which fetches nothing.</summary>
    public WayPoint.Core.Updates.IAppVersionsSource? AppVersions { get; init; }

    /// <summary>The latest releases of the projects the pilot named; null on the fake source, which asks nothing.</summary>
    public WayPoint.Core.Apps.IProjectReleases? AppProjects { get; init; }

    /// <summary>The one without a key; the same rule.</summary>
    public required IFreeSource FreeFlights { get; init; }

    /// <summary>What the pilot's network publishes about the member's past.</summary>
    public required INetworkHistorySource History { get; init; }

    /// <summary>The Windows parts of the pilot's apps; on the fake source, invented ones held in memory.</summary>
    public required AppsParts Apps { get; init; }

    /// <summary>Reads the airline's flights and aircraft in wayPoint's own window.</summary>
    public WayPoint.Core.Booking.Lists.AirlineListWindow? Lists { get; init; }

    /// <summary>Moves the pilot by jumpseat in wayPoint's own hidden window.</summary>
    public JumpseatWindow? Jumpseat { get; init; }

    /// <summary>Reads the airline's events and focus airports in wayPoint's own hidden window.</summary>
    public WayPoint.Core.Events.AirlineEventsWindow? AirlineEvents { get; init; }

    /// <summary>The public events of the pilot's network; invented events on the fake source.</summary>
    public WayPoint.Core.Events.INetworkEventsSource? NetworkEvents { get; init; }

    /// <summary>Where airports lie, for the events map.</summary>
    public WayPoint.Core.Events.AirportPlaces Places { get; init; } = new();

    /// <summary>Keeps the PC from falling asleep; holds nothing on the fake source.</summary>
    public IKeepAwake KeepAwake { get; init; } = new FakeKeepAwake();

    /// <summary>Files the plan in a window of wayPoint's own.</summary>
    public required IFilingHandOver Filing { get; init; }

    /// <summary>This PC's home-network addresses, read from its interfaces. Reading only, so the fake source reads them too.</summary>
    public IHomeNetwork Network { get; init; } = new WindowsHomeNetwork();

    /// <summary>A read-only look at Windows Firewall's rules.</summary>
    public IFirewallCheck Firewall { get; init; } = new WindowsFirewallCheck();

    /// <summary>The client through wayPoint's plugin; a scripted one on the fake source.</summary>
    public required IClientLink Client { get; init; }

    /// <summary>Puts wayPoint's plugin beside the client; none on the fake source, which writes nothing there.</summary>
    public CompanionFolder? PluginFolder { get; init; }

    /// <summary>wayPoint's packages for the sim's tablet, given what names the folder the pilot chose; held in memory on the fake source.</summary>
    public required Func<Func<string?>, TabletParts> Tablet { get; init; }

    /// <summary>What stands for the network's sites: on the fake source only.</summary>
    public FixtureNetwork? FakeNetwork { get; init; }

    /// <summary>The network's invented page: on the fake source only.</summary>
    public FakeFilingPage? FakeFiling { get; init; }

    /// <summary>The invented planning page: on the fake source only.</summary>
    public FakePlanPage? FakePage { get; init; }

    /// <summary>The airline's invented pages: on the fake source only.</summary>
    public FakeBookingPages? FakeBooking { get; init; }

    /// <summary>The ways to fly this wayPoint was built with.</summary>
    public static ScenarioTable Ways { get; } = new(WayPoint.Plugins.Scenarios.All) { RealFlights = WayPoint.Plugins.BuiltIn.KeyedFlights.Id };

    /// <summary>The apps this wayPoint knows without a plugin: built in, and read from no file beside it.</summary>
    public static KnownApps KnownApps { get; } = KnownApps.Read(WayPoint.Plugins.BuiltIn.KnownApps);

    /// <summary>The apps whose version this wayPoint can compare: built in too, and made at the first comparison, not at the start.</summary>
    public static AppVersionWays AppVersionWays => VersionWays.Value;
    private static readonly Lazy<AppVersionWays> VersionWays = new(() => AppVersionWays.Read(WayPoint.Plugins.BuiltIn.AppVersionWays));

    /// <summary>What free text may pass into a report, with the names of the products this wayPoint has plugins for.</summary>
    public static WayPoint.Core.Report.ReportWords ReportWords { get; } = new(WayPoint.Plugins.BuiltIn.ReportWords);

    /// <param name="source">Stands in for the replay, for a test that holds it back.</param>
    /// <param name="post">Posts to the UI thread; without one wayPoint's own window is not available.</param>
    /// <param name="pages">Stands in for the window host, for a test without a browser.</param>
    /// <param name="listsClock">The airline lists window's clock, for a test that moves it by hand.</param>
    /// <param name="windowsClock">The clock of the airline's windows and the session checks, for a test in which it runs faster.</param>
    /// <param name="planClock">The clock of the planner's window, for a test that moves it by hand.</param>
    /// <param name="pagesFaster">How many times faster the airline's invented pages' own timers run: as many as that clock.</param>
    public static Services Build(AppOptions o, FixtureFlight? fixture, Action<string> log, ISimSource? source = null,
        Action<Action>? post = null, IPageWindowHost? pages = null, TimeProvider? filingClock = null,
        TimeProvider? listsClock = null, TimeProvider? windowsClock = null, double pagesFaster = 1, TimeProvider? planClock = null)
    {
        var clock = windowsClock ?? TimeProvider.System;
        var memory = new AircraftMemoryFile(o.DataFolder, log);
        // Whose accounts, pages and lists the pilot has while no flight says it.
        var ways = Ways;
        var pilots = ways.Pilots;
        var (planner, airline, network) = (pilots.Planner ?? "planner", pilots.Airline ?? "airline", pilots.Network ?? "network");
        var airframes = new SavedAirframesFile(o.DataFolder, planner, log);
        // The windows stand before the plugins start, and ask for them only when one opens.
        PluginRegistry plugins = null!;
        var settings = new JsonSettingsStore(o.DataFolder, log, (saved, value) => plugins.Fits(saved, value), () => plugins.Careful);
        if (o.Sim == SimSourceKind.Replay)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(o.Fixture!))!;
            var sim = source ?? new ReplaySimSource(fixture!, o.Speed, TimeSpan.FromSeconds(o.From));
            var opener = new RecordingUrlOpener(log) { Plugins = () => plugins };
            var flown = new FixtureNetwork(Path.Combine(folder, network), sim.Clock, history: o.NetworkHistory);
            TimeSpan Elapsed() => sim.Clock.GetUtcNow() - fixture!.StartUtc;
            // The handled flight needs room for two countdowns before MSFS goes.
            var closing = new ClosingScript(Path.Combine(folder, "closing", (o.TrackerScript == "handled" ? "handled" : "example") + ".jsonl"), Elapsed);
            var tracked = Path.Combine(folder, pilots.Tracker ?? "tracker", o.TrackerScript + ".jsonl");
            var script = new ScriptedTracker(tracked, Elapsed);
            IProgramLog trackerLog = o.TrackerScript == "example" ? new FixtureProgramLog(tracked, Elapsed) : script;
            var began = TimeProvider.System.GetTimestamp();
            var starting = new StartingScript(Path.Combine(folder, "starting", o.Starting + ".jsonl"),
                () => TimeProvider.System.GetElapsedTime(began));
            // One watch for all, or a started tool would not be seen and an ask could never clear.
            var tools = new ScriptedToolWatch(starting, closing, () => plugins.Programs);
            var page = new FakePlanPage(Path.Combine(folder, planner + "-page"), o.PlanPage, opener.PlanMade);
            var host = pages ?? new WebViewPageHost(o.DataFolder, post, opener, localOnly: true, log);
            var apps = new FixedApps(KnownApps);
            var versions = new ExampleVersions(folder, TimeProvider.System);
            var bookingPages = new FakeBookingPages(Path.Combine(folder, airline + "-page"), o.BookPage, sim.Clock.GetUtcNow, opener.BookingMade, pagesFaster);
            var filingPage = new FakeFilingPage(Path.Combine(folder, network + "-page"), o.FilePage, sim.Clock.GetUtcNow);
            // Every window of a plugin shows the invented pages that stand for its site.
            var standIns = PagesOf(host, () => plugins, airframes, log, plugin =>
                plugin == planner ? page.Start() : plugin == airline ? bookingPages.Start() : plugin == network ? filingPage.Start() : null);
            var sessions = new SiteSessions(host, clock, standIns.SignIn, log);
            var (seen, listsSeen) = SeenBy(() => plugins, () => sessions);
            var filing = new FilingWindow(host, filingClock ?? TimeProvider.System, job => standIns.Filing(job.On, job.Address), log, seen);
            var client = new ScriptedClient();
            DateTimeOffset? connected = null, disconnected = null, back = null;
            ITimer? drop = null;
            var dropped = false;
            client.Changed = () =>
            {
                if (client.State is ClientState.Connected)
                {
                    (connected, disconnected) = (connected ?? sim.Clock.GetUtcNow(), null);
                    if (dropped) back ??= sim.Clock.GetUtcNow();
                    if (o.ClientDrop > 0) drop ??= sim.Clock.CreateTimer(_ =>
                    {
                        if (client.State is not ClientState.Connected) return;
                        dropped = true;
                        client.Say(new ClientState.Disconnected());
                    }, null, TimeSpan.FromSeconds(o.ClientDrop / o.Speed), Timeout.InfiniteTimeSpan);
                }
                else if (connected is not null && client.State is ClientState.Disconnected) disconnected ??= sim.Clock.GetUtcNow();
            };
            // The plan asked for with --drop-plan, until wayPoint files again.
            flown.FeedInstead = () => back is not { } at || disconnected is not null || filingPage.PressedAt >= at ? null : o.DropPlan switch
            {
                "gone" => "connected-no-plan.json",
                "other" => "connected-other-plan.json",
                "unreadable" => FixtureNetwork.NoFeed,
                _ => null,
            };
            // With a switch on, the script's line waits for wayPoint's own press or command.
            flown.Step = step => step switch
            {
                "filed" => (settings.Load()?.FileForMe == true, filingPage.PressedAt),
                "connected" => (settings.Load()?.ConnectForMe == true, connected),
                "disconnected" => (settings.Load()?.ConnectForMe == true, disconnected),
                _ => (false, null),
            };
            var window = new PlanWindow(host, planClock ?? TimeProvider.System, job => standIns.Planning(job.On, job.Address), log, airframes.Seen);
            var lists = new WayPoint.Core.Booking.Lists.AirlineListWindow(host, listsClock ?? clock, at => standIns.Airline(at.Start, at.Airline), log, sim.Clock.GetUtcNow, listsSeen) { File = new(o.DataFolder, ways.Pilots.Airline ?? "airline", log) };
            var booking = new BookingWindow(host, clock, at => standIns.Airline(at.Start, at.Airline), log, sim.Clock.GetUtcNow, seen);
            var plans = new FixturePlans(Path.Combine(folder, planner), () => opener.LastStaticId, airline: () => opener.LastWasAirline,
                unmade: () => window.Making is { } id && opener.LastMadeStaticId != id, booked: () => opener.Booking,
                bookedFlight: () => bookingPages.BookedFlight, airlineScript: $"script-{airline}.json");
            var invented = new FixtureLoopback(folder, Elapsed);
            var inventedPc = PluginPc.Invented(folder, plugin => tools.Running([plugin.Id])[plugin.Id], sim.Clock.GetUtcNow, _ => trackerLog);
            plugins = PluginRegistry.Start(WayPoint.Plugins.BuiltIn.All, log, HostParts(invented, inventedPc, PluginOutside.Saved(folder, PluginRegistry.SitesDeclaredBy(WayPoint.Plugins.BuiltIn.All)).With(network, flown).With(planner, plans), standIns), scenarios: ways, known: KnownApps);
            var planned = PluginPlans.Of(plugins);
            plans.Plans = planned;
            var tooled = new FixedProgramDetector(plugins.Programs);
            apps.Say(KnownApps, tooled.Executable, versions.Installed);
            var invents = PluginNetwork.Of(plugins, sim.Clock);
            var played = invents(network);
            var listed = plugins.Programs;
            var savedFlights = new SavedAnswers(folder);
            return new(sim,
                plans, invented, tooled, tools, opener, settings, invents, new AskConnector(),
                new FixtureAircraft(Path.Combine(folder, "packages")),
                TrackingOf(plugins, inventedPc), memory,
                tools, new ScriptedToolCloser(closing),
                host, window, booking, tools, new ScriptedToolStarter(starting, closing, listed), script, sessions)
            {
                Profiles = new(planned, o.DataFolder, planner, TimeProvider.System, log),
                Airframes = airframes, AirlineAirport = new(o.DataFolder, ways.Pilots.Airline ?? "airline", log), JumpseatPress = new(o.DataFolder, log),
                Plugins = plugins, OwnPages = standIns, Own = new(o.DataFolder, plugins),
                KeyedFlights = new KeyedPluginSource(WayPoint.Plugins.BuiltIn.KeyedFlights, plugins, savedFlights, log),
                FreeFlights = new FreePluginSource(WayPoint.Plugins.BuiltIn.FreeFlights, plugins, savedFlights, log),
                Jumpseat = new(host, clock, at => standIns.Airline(at.Start, at.Airline), log, listsSeen),
                AirlineEvents = new WayPoint.Core.Events.AirlineEventsWindow(host, clock, at => standIns.Airline(at.Start, at.Airline), log, sim.Clock.GetUtcNow, listsSeen, () => NamesOf(plugins)),
                NetworkEvents = played is null ? new NoNetwork() : played,
                Places = WayPoint.Core.Events.AirportPlaces.WithFile(Path.Combine(folder, network, "places.json")),
                Front = new ScriptedAppFront(), History = played is null ? new NoNetwork() : flown.PastOf(played), FakeNetwork = flown, NetworkStarted = flown.Started, FakePage = page, Lists = lists, FakeBooking = bookingPages, Filing = filing, FakeFiling = filingPage, Client = client,
                Apps = new(apps, apps, apps, apps, apps, apps, apps, tools, TimeProvider.System), AppVersions = versions,
                Tablet = _ => { var held = new HeldTabletPackage(); return new(held, () => false, held); },
            };
        }
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0";
        var calls = new OutsideCalls(Path.Combine(o.DataFolder, OutsideCalls.FileName), TimeProvider.System, log, PluginRegistry.SitesDeclaredBy(WayPoint.Plugins.BuiltIn.All));
        var finder = new ProgramFinder(new WindowsRegistry());
        var loopback = new LocalLoopback(LocalLoopback.ClientOf(calls));
        var shell = new ShellUrlOpener(log) { Plugins = () => plugins };
        var real = pages ?? new WebViewPageHost(o.DataFolder, post, shell, localOnly: false, log);
        // Every page opened by wayPoint takes its turn here; only the gated host is handed to the windows.
        var gated = new OutsidePages(real, calls, TimeProvider.System);
        var pipe = new ClientPipe(() => plugins, log);
        var presses = new WindowPresses();
        IProgramDetector? installed = null;
        var windows = new OwnWindows(o.Sim, presses, id => installed?.Executable(id));
        var own = PagesOf(gated, () => plugins, airframes, log);
        var pc = PluginPc.Local(finder, ProcessWatch.Runs, log);
        var keys = new SecretSlots(o.DataFolder, new DpapiProtector(), log);
        plugins = PluginRegistry.Start(WayPoint.Plugins.BuiltIn.All, log, HostParts(loopback, pc,
            PluginOutside.Through(PluginOutside.ClientOf(calls), calls.Sites, version).WithKeys(m => keys.OfAirline(plugins, m)), own, pipe, windows), scenarios: ways, known: KnownApps);
        // Beside the guard of each plugin: a request on its way through several questions stops here too.
        calls.MayUse = plugins.MayUse;
        var flights = new RealHttp(PluginOutside.ClientOf(calls), version, log: log);
        var programs = plugins.Programs;
        var processes = new ProcessWatch(programs.ProcessName);
        var detector = new WindowsProgramDetector(plugins, finder, WindowsProgramDetector.Sim);
        installed = detector;
        var checks = new SiteSessions(gated, TimeProvider.System, own.SignIn, log);
        var (told, listsTold) = SeenBy(() => plugins, () => checks);
        var networks = PluginNetwork.Of(plugins, TimeProvider.System);
        var reads = PluginPlans.Of(plugins);
        var member = networks(network);
        var elevated = new WindowsElevatedClose(o.Sim, WindowsElevatedClose.AllowedBy(settings), log);
        var closer = new WindowsToolCloser(o.Sim, programs, ClosingRules.AnswerWait, TimeProvider.System, elevated);
        var starter = new WindowsToolStarter(o.Sim, programs, detector.Executable, new WindowsSimStart(o.Sim));
        var sources = new WindowsAppSources(o.Sim);
        var ownProfiles = new OwnProfiles(o.DataFolder, plugins);
        return new(
            new SimLinkSource(new SimConnectLinkFactory(), () => new([.. plugins.Variables, .. ownProfiles.Variables]), TimeProvider.System, new SimLinkTiming(), log) { Counts = plugins.Reads, SimStarted = () => processes.StartedAt(ProgramList.Sim) },
            reads, loopback,
            detector, processes, shell, settings,
            networks, new AskConnector(),
            new CommunityAircraft(WindowsSimStart.UserConfig(SimCopy.Store)!, log),
            TrackingOf(plugins, pc), memory,
            processes, closer,
            real, new PlanWindow(gated, TimeProvider.System, job => own.Planning(job.On, job.Address), log, airframes.Seen),
            new BookingWindow(gated, TimeProvider.System, at => own.Airline(at.Start, at.Airline), log, session: told),
            processes, starter,
            new PluginTrackerWindow(presses, show: windows.ShowAsync), checks)
        {
            Profiles = new(reads, o.DataFolder, planner, TimeProvider.System, log, calls, reads.Site),
            Airframes = airframes, AirlineAirport = new(o.DataFolder, ways.Pilots.Airline ?? "airline", log), JumpseatPress = new(o.DataFolder, log),
            Plugins = plugins, OwnPages = own, Own = ownProfiles,
            KeyedFlights = new KeyedPluginSource(WayPoint.Plugins.BuiltIn.KeyedFlights, plugins, flights, log),
            FreeFlights = new FreePluginSource(WayPoint.Plugins.BuiltIn.FreeFlights, plugins, flights, log),
            History = member is null ? new NoNetwork() : member,
            Front = new WindowsAppFront(programs.ProcessName, starter),
            ClosingRound = elevated.NewRound,
            Apps = new(sources, sources, processes, starter, closer, new WindowsAppPicker(o.Sim, post), new WindowsAppVersions(o.Sim), processes, TimeProvider.System),
            Client = pipe,
            PluginFolder = CompanionOf(o.Sim, plugins, detector, processes, log),
            Tablet = chosen =>
            {
                bool? Msfs() => processes.Running([ProgramList.Sim]).GetValueOrDefault(ProgramList.Sim);
                return new(new TabletPackage(o.Sim, Path.Combine(AppContext.BaseDirectory, TabletPackage.SourceFolder), chosen,
                    () => WindowsSimStart.UserConfig(WindowsProgramDetector.Sim()), Msfs, log), Msfs, new WindowsCommunityPicker(o.Sim, post));
            },
            Filing = new FilingWindow(gated, TimeProvider.System, job => own.Filing(job.On, job.Address), log, told),
            Lists = new(gated, TimeProvider.System, at => own.Airline(at.Start, at.Airline), log, session: listsTold) { File = new(o.DataFolder, ways.Pilots.Airline ?? "airline", log) },
            Jumpseat = new(gated, TimeProvider.System, at => own.Airline(at.Start, at.Airline), log, listsTold),
            AirlineEvents = new(gated, TimeProvider.System, at => own.Airline(at.Start, at.Airline), log, session: listsTold, network: () => NamesOf(plugins)),
            NetworkEvents = member is null ? new NoNetwork() : member,
            Outside = calls,
            Latest = new WayPoint.Core.Updates.LatestFile(WayPoint.Core.Updates.LatestFile.Client(calls), version, log),
            AppVersions = new WayPoint.Core.Updates.AppVersionsFile(WayPoint.Core.Updates.AppVersionsFile.Client(calls), version, log),
            AppProjects = new WayPoint.Core.Apps.ProjectReleases(WayPoint.Core.Apps.ProjectReleases.Client(calls), version, log),
            KeepAwake = new WindowsKeepAwake(),
        };
    }

    /// <summary>What others, such as the airline's list of events, call the pilot's network.</summary>
    private static IReadOnlyCollection<string> NamesOf(PluginRegistry plugins) => plugins.Find(plugins.Scenarios.Pilots.Network ?? "") is { } network && plugins.FactsOf(network) is { } facts ? facts.Names : [];

    /// <summary>Each flight tracker with the log it declares.</summary>
    private static IReadOnlyList<FlightTracking> TrackingOf(PluginRegistry plugins, PluginPc pc) =>
        [.. plugins.Filling<IFlightTracker>().Select(t => pc.LogOf(t.Plugin.Manifest!) is { } log ? new FlightTracking(log, t) : null).OfType<FlightTracking>()];

    /// <summary>A window says how the sign-in stands at its own plugin's site; the lists, the events and the jumpseat are of the pilot's airline.</summary>
    private static (Action<string?, SessionState> Of, Action<SessionState> Pilots) SeenBy(Func<PluginRegistry> plugins, Func<SiteSessions> sessions)
    {
        void Seen(string? plugin, SessionState state)
        {
            if (plugins() is var all && all.Find(plugin ?? all.Scenarios.Pilots.Airline ?? "")?.Manifest?.SignIn is { } signIn) sessions().Seen(signIn.Site, state);
        }
        return (Seen, state => Seen(null, state));
    }

    /// <summary>For the client in use that declares a file beside its program; null without one.</summary>
    private static CompanionFolder? CompanionOf(SimSourceKind sim, PluginRegistry plugins, IProgramDetector detector, IProgramWatch processes, Action<string> log)
    {
        if (plugins.Pairs.Select(p => p.Client.Plugin).FirstOrDefault(c => c.Manifest?.File is not null) is not { Manifest.File: { } file } client
            || plugins.Programs.Find(client.Id) is not { } program) return null;
        return new(sim, program, file, Path.Combine(AppContext.BaseDirectory, file.ShippedIn, file.File), () => Path.GetDirectoryName(detector.Executable(client.Id)),
            () => processes.Running([client.Id]).GetValueOrDefault(client.Id), log: log);
    }

    /// <summary>The windows of the plugins, among them those the pilot signs in at.</summary>
    internal static PluginPages PagesOf(IPageWindowHost host, Func<PluginRegistry> plugins, SavedAirframesFile airframes, Action<string> log,
        Func<string, Uri?>? standIn = null) =>
        new(host, plugins, standIn, (site, listed) =>
        {
            if (site == plugins().Programs.SignInOf(plugins().Scenarios.Pilots.Planner)) airframes.Seen([.. listed.Select(a => new RawAirframe(a.Value, a.Text))]);
        }, log);
}


