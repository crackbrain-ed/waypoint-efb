using WayPoint.Core.Outside;
using System.Reflection;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Apps;
using WayPoint.Core.Booking;
using WayPoint.Core.Closing;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Pegasus;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Replay;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;
using WayPoint.Core.VPilot;

namespace WayPoint.App;

/// <summary>The one place that chooses between the real world and fixtures. Real clients only with --sim real.</summary>
public sealed record Services(
    ISimSource Sim, ISimBriefSource SimBrief, ILoopback Loopback, IProgramDetector Detector, IProgramWatch Watch,
    IUrlOpener Opener, ISettingsStore Settings, IVatsimSource Vatsim, INetworkConnector Connector,
    IInstalledAircraft Installed, IPegasusLog Pegasus, AircraftMemoryFile Aircraft,
    IProgramWatch ClosingWatch, IToolCloser Closer, IPegasusReport PegasusReport,
    IPageWindowHost Pages, IPlanHandOver HandOver, IBookingHandOver? Booking, IProgramWatch StartingWatch, IToolStarter Starter,
    IPegasusWindow PegasusWindow, PegasusNames PegasusNames, SiteSessions Sessions)
{
    /// <summary>Told of each accepted Start; only the fixture source's script cares.</summary>
    public Action<DateTimeOffset>? VatsimStarted { get; init; }
    /// <summary>Brings Pegasus's window forward or starts it.</summary>
    public IAppFront? Front { get; init; }
    /// <summary>Told each closing round, so Windows' question for programs that run as administrator is asked once per round.</summary>
    public Action<int>? ClosingRound { get; init; }

    /// <summary>The host service of this type for this plugin alone; null for one wayPoint does not have yet.</summary>
    public static Func<PluginManifest, Type, IHostService?> HostParts(ILoopback loopback, PluginPc pc, PluginOutside outside) =>
        (plugin, service) => service == typeof(ILoopbackReader) ? loopback.For(plugin)
            : service == typeof(IOutsideClient) ? outside.For(plugin) : pc.For(plugin, service);

    /// <summary>The plugins this wayPoint was built with, the same on every source.</summary>
    public required PluginRegistry Plugins { get; init; }

    /// <summary>The pilot's own aircraft profiles, from the folder in the data folder.</summary>
    public required OwnProfiles Own { get; init; }

    /// <summary>Flightradar24, official API only: the fixture fake on a fake run, the real client only on a real sim.</summary>
    public required IFr24Source Fr24 { get; init; }

    /// <summary>SimBrief's public airframe list and its copy, and the pilot's own airframes.</summary>
    public required ProfileShelf Profiles { get; init; }
    public required SavedAirframesFile Airframes { get; init; }
    public required WayPoint.Core.Booking.AirlineAirportFile AirlineAirport { get; init; }
    public required JumpseatPressFile JumpseatPress { get; init; }

    /// <summary>The count and the limits of every call outside; null on the fake source, which makes none.</summary>
    public OutsideCalls? Outside { get; init; }

    /// <summary>Which wayPoint is the latest; nothing is read on the fake source.</summary>
    public WayPoint.Core.Updates.ILatestSource? Latest { get; init; }

    /// <summary>The free ADS-B source; the same rule.</summary>
    public required IAdsbLolSource AdsbLol { get; init; }

    /// <summary>What VATSIM publishes about the member's past: the same object as <see cref="Vatsim"/>.</summary>
    public required IVatsimHistorySource History { get; init; }

    /// <summary>The Windows parts of the pilot's apps; on the fake source, invented ones held in memory.</summary>
    public required AppsParts Apps { get; init; }

    /// <summary>Reads the airline's flights and aircraft in wayPoint's own window.</summary>
    public WayPoint.Core.Booking.Lists.AirlineListWindow? Lists { get; init; }

    /// <summary>Moves the pilot by jumpseat in wayPoint's own hidden window.</summary>
    public JumpseatWindow? Jumpseat { get; init; }

    /// <summary>Reads the airline's events and focus airports in wayPoint's own hidden window.</summary>
    public WayPoint.Core.Events.AirlineEventsWindow? AirlineEvents { get; init; }

    /// <summary>VATSIM's public events feed; invented events on the fake source.</summary>
    public WayPoint.Core.Events.IVatsimEventsSource? NetworkEvents { get; init; }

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

    /// <summary>vPilot through wayPoint's plugin; a scripted one on the fake source.</summary>
    public required IVPilotLink VPilot { get; init; }

    /// <summary>Puts wayPoint's plugin beside vPilot; none on the fake source, which writes nothing there.</summary>
    public VPilotPluginFolder? PluginFolder { get; init; }

    /// <summary>wayPoint's packages for the sim's tablet, given what names the folder the pilot chose; held in memory on the fake source.</summary>
    public required Func<Func<string?>, TabletParts> Tablet { get; init; }

    /// <summary>The weather Active Sky flies; an invented file on the fake source.</summary>
    public WayPoint.Core.Weather.IActiveSkyFile? Sky { get; init; }
    /// <summary>The forecast and the warnings of aviationweather.gov; saved answers on the fake source.</summary>
    public WayPoint.Core.Weather.IRealWeatherSource? RealWeather { get; init; }

    /// <summary>The invented myVATSIM page: on the fake source only.</summary>
    public FakeFilingPage? FakeFiling { get; init; }

    /// <summary>The invented planning page: on the fake source only.</summary>
    public FakePlanPage? FakePage { get; init; }

    /// <summary>The invented vAMSYS pages: on the fake source only.</summary>
    public FakeBookingPages? FakeBooking { get; init; }

    /// <param name="source">Stands in for the replay, for a test that holds it back.</param>
    /// <param name="post">Posts to the UI thread; without one wayPoint's own window is not available.</param>
    /// <param name="pages">Stands in for the window host, for a test without a browser.</param>
    /// <param name="listsClock">The airline lists window's clock, for a test that moves it by hand.</param>
    /// <param name="windowsClock">The clock of vAMSYS's windows and the session checks, for a test in which it runs faster.</param>
    /// <param name="planClock">The clock of SimBrief's window, for a test that moves it by hand.</param>
    /// <param name="pagesFaster">How many times faster the invented vAMSYS pages' own timers run: as many as that clock.</param>
    public static Services Build(AppOptions o, FixtureFlight? fixture, Action<string> log, ISimSource? source = null,
        Action<Action>? post = null, IPageWindowHost? pages = null, TimeProvider? filingClock = null,
        TimeProvider? listsClock = null, TimeProvider? windowsClock = null, double pagesFaster = 1, TimeProvider? planClock = null)
    {
        var clock = windowsClock ?? TimeProvider.System;
        var settings = new JsonSettingsStore(o.DataFolder, log);
        var memory = new AircraftMemoryFile(o.DataFolder, log);
        if (o.Sim == SimSourceKind.Replay)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(o.Fixture!))!;
            var sim = source ?? new ReplaySimSource(fixture!, o.Speed, TimeSpan.FromSeconds(o.From));
            var opener = new RecordingUrlOpener(log);
            var vatsim = new FixtureVatsimSource(Path.Combine(folder, "vatsim"), sim.Clock, history: o.VatsimHistory);
            TimeSpan Elapsed() => sim.Clock.GetUtcNow() - fixture!.StartUtc;
            // The handled flight needs room for two countdowns before MSFS goes.
            var closing = new ClosingScript(Path.Combine(folder, "closing", (o.Pegasus == "handled" ? "handled" : "example") + ".jsonl"), Elapsed);
            var names = PegasusNames.Shipped;
            var pegasus = Path.Combine(folder, "pegasus", o.Pegasus + ".jsonl");
            var script = new PegasusScript(pegasus, Elapsed, names);
            var began = TimeProvider.System.GetTimestamp();
            var starting = new StartingScript(Path.Combine(folder, "starting", o.Starting + ".jsonl"),
                () => TimeProvider.System.GetElapsedTime(began));
            // One watch for all, or a started tool would not be seen and an ask could never clear.
            var tools = new ScriptedToolWatch(starting, closing);
            var page = new FakePlanPage(Path.Combine(folder, "simbrief-page"), o.PlanPage, opener.PlanMade);
            var host = pages ?? new WebViewPageHost(o.DataFolder, post, opener, localOnly: true, log);
            PlanSite PlanPages()
            {
                var origin = page.Start();
                // The real host is dropped before the window sees an address.
                return new(new PageRules([origin]), address => new Uri(origin, address.PathAndQuery));
            }
            var apps = new FixedApps();
            var bookingPages = new FakeBookingPages(Path.Combine(folder, "vamsys-page"), o.BookPage, sim.Clock.GetUtcNow, opener.BookingMade, pagesFaster);
            BookingSite BookingPages(BookingSite real)
            {
                var origin = bookingPages.Start();
                return new(new PageRules([origin]), new Uri(origin, real.Start.PathAndQuery));
            }
            var filingPage = new FakeFilingPage(Path.Combine(folder, "vatsim-page"), o.FilePage, sim.Clock.GetUtcNow);
            PlanSite FilingPages()
            {
                var origin = filingPage.Start();
                // The real host is dropped before the window sees an address.
                return new(new PageRules([origin]), address => new Uri(origin, address.PathAndQuery));
            }
            var sessions = Checks(host, PlanPages, BookingPages, FilingPages, log, clock);
            var filing = new FilingWindow(host, filingClock ?? TimeProvider.System, FilingPages, log, s => sessions.Seen(SessionSite.Vatsim, s));
            var vpilot = new ScriptedVPilot();
            DateTimeOffset? connected = null, disconnected = null, back = null;
            ITimer? drop = null;
            var dropped = false;
            vpilot.Changed = () =>
            {
                if (vpilot.State is VPilotState.Connected)
                {
                    (connected, disconnected) = (connected ?? sim.Clock.GetUtcNow(), null);
                    if (dropped) back ??= sim.Clock.GetUtcNow();
                    if (o.VPilotDrop > 0) drop ??= sim.Clock.CreateTimer(_ =>
                    {
                        if (vpilot.State is not VPilotState.Connected) return;
                        dropped = true;
                        vpilot.Say(new VPilotState.Disconnected());
                    }, null, TimeSpan.FromSeconds(o.VPilotDrop / o.Speed), Timeout.InfiniteTimeSpan);
                }
                else if (connected is not null && vpilot.State is VPilotState.Disconnected) disconnected ??= sim.Clock.GetUtcNow();
            };
            // The plan asked for with --drop-plan, until wayPoint files again.
            vatsim.FeedInstead = () => back is not { } at || disconnected is not null || filingPage.PressedAt >= at ? null : o.DropPlan switch
            {
                "gone" => "connected-no-plan.json",
                "other" => "connected-other-plan.json",
                "unreadable" => FixtureVatsimSource.NoFeed,
                _ => null,
            };
            // With a switch on, the script's line waits for wayPoint's own press or command.
            vatsim.Step = step => step switch
            {
                "filed" => (settings.Load()?.FileForMe == true, filingPage.PressedAt),
                "connected" => (settings.Load()?.ConnectForMe == true, connected),
                "disconnected" => (settings.Load()?.ConnectForMe == true, disconnected),
                _ => (false, null),
            };
            var window = new PlanWindow(host, planClock ?? TimeProvider.System, PlanPages, log, a => sessions.SeenAirframes(a));
            var lists = new WayPoint.Core.Booking.Lists.AirlineListWindow(host, listsClock ?? clock, BookingPages, log, sim.Clock.GetUtcNow,
                s => sessions.Seen(SessionSite.Vamsys, s));
            var booking = new BookingWindow(host, clock, BookingPages, log, sim.Clock.GetUtcNow,
                s => sessions.Seen(SessionSite.Vamsys, s));
            var invented = new FixtureLoopback(folder, Elapsed);
            var inventedPc = PluginPc.Invented(folder, plugin => tools.Running([plugin.Id])[plugin.Id]);
            var builtIn = PluginRegistry.Start(WayPoint.Plugins.BuiltIn.All, log, HostParts(invented, inventedPc, PluginOutside.Nothing));
            var listed = builtIn.Programs;
            return new(sim,
                new FixtureSimBriefSource(Path.Combine(folder, "simbrief"), () => opener.LastStaticId, airline: () => opener.LastWasAirline,
                    unmade: () => window.Making is { } id && opener.LastMadeStaticId != id, booked: () => opener.Booking,
                    bookedFlight: () => bookingPages.BookedFlight),
                invented, new FixedProgramDetector(listed), tools, opener, settings, vatsim, new AskConnector(),
                new FixtureAircraft(Path.Combine(folder, "packages")),
                o.Pegasus == "example" ? new FixturePegasusLog(pegasus, Elapsed) : script, memory,
                tools, new ScriptedToolCloser(closing),
                o.Pegasus == "example" ? new FixturePegasusReport(pegasus, Elapsed) : script,
                host, window, booking, tools, new ScriptedToolStarter(starting, closing, listed), script, names, sessions)
            {
                Profiles = new(new FixtureProfileSource(Path.Combine(folder, "simbrief", "airframes.json")), o.DataFolder, TimeProvider.System, log),
                Airframes = new(o.DataFolder, log), AirlineAirport = new(o.DataFolder, log), JumpseatPress = new(o.DataFolder, log),
                Plugins = builtIn, Own = new(o.DataFolder, builtIn),
                Fr24 = new FixtureFr24Source(Path.Combine(folder, "fr24")), AdsbLol = new FixtureAdsbLolSource(Path.Combine(folder, "adsblol")),
                Jumpseat = new(host, clock, BookingPages, log, s => sessions.Seen(SessionSite.Vamsys, s)),
                AirlineEvents = new WayPoint.Core.Events.AirlineEventsWindow(host, clock, BookingPages, log, sim.Clock.GetUtcNow, s => sessions.Seen(SessionSite.Vamsys, s)),
                NetworkEvents = new WayPoint.Core.Events.FixtureEventsSource(Path.Combine(folder, "vatsim", "events.json"), sim.Clock.GetUtcNow),
                Places = WayPoint.Core.Events.AirportPlaces.WithFile(Path.Combine(folder, "vatsim", "places.json")),
                Sky = new WayPoint.Core.Weather.ActiveSkyFile(Path.Combine(folder, "weather", "active-sky.txt"), sim.Clock.GetUtcNow),
                RealWeather = new WayPoint.Core.Weather.FixtureRealWeather(Path.Combine(folder, "weather"), sim.Clock.GetUtcNow),
                Front = new ScriptedAppFront(), History = vatsim, VatsimStarted = vatsim.Started, FakePage = page, Lists = lists, FakeBooking = bookingPages, Filing = filing, FakeFiling = filingPage, VPilot = vpilot,
                Apps = new(apps, apps, apps, apps, apps, apps, tools, TimeProvider.System),
                Tablet = _ => { var held = new HeldTabletPackage(); return new(held, () => false, held); },
            };
        }
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0";
        var calls = new OutsideCalls(Path.Combine(o.DataFolder, OutsideCalls.FileName), TimeProvider.System, log, PluginRegistry.SitesDeclaredBy(WayPoint.Plugins.BuiltIn.All));
        var http = calls.Client(redirects: true);
        var finder = new ProgramFinder(new WindowsRegistry());
        var loopback = new LocalLoopback(LocalLoopback.ClientOf(calls));
        var plugins = PluginRegistry.Start(WayPoint.Plugins.BuiltIn.All, log, HostParts(loopback, PluginPc.Local(finder, ProcessWatch.Runs),
            PluginOutside.Through(PluginOutside.ClientOf(calls), calls.Sites, version)));
        var programs = plugins.Programs;
        var processes = new ProcessWatch(programs.ProcessName);
        var detector = new WindowsProgramDetector(plugins, finder, WindowsProgramDetector.Sim);
        string? PegasusLogs() => plugins.Find(Tools.Pegasus)?.Manifest?.Program is { } program ? finder.ReadFolder(program) : null;
        var shell = new ShellUrlOpener(log);
        var real = pages ?? new WebViewPageHost(o.DataFolder, post, shell, localOnly: false, log);
        // Every page opened by wayPoint takes its turn here; only the gated host is handed to the windows.
        var gated = new OutsidePages(real, calls, TimeProvider.System);
        var checks = Checks(gated, () => PlanSite.SimBrief, site => site, () => FilingAddress.Site, log, TimeProvider.System);
        var network = new HttpVatsimSource(calls.Client(), version);
        var elevated = new WindowsElevatedClose(o.Sim, log);
        var closer = new WindowsToolCloser(o.Sim, programs, ClosingRules.AnswerWait, TimeProvider.System, elevated);
        var starter = new WindowsToolStarter(o.Sim, programs, detector.Executable, new WindowsSimStart(o.Sim));
        var sources = new WindowsAppSources(o.Sim);
        var own = new OwnProfiles(o.DataFolder, plugins);
        return new(
            new SimLinkSource(new SimConnectLinkFactory(), () => new([.. plugins.Variables, .. own.Variables]), TimeProvider.System, new SimLinkTiming(), log),
            new SimBriefHttpSource(http, version), loopback,
            detector, processes, shell, settings,
            network, new AskConnector(),
            new CommunityAircraft(WindowsSimStart.UserConfig(SimCopy.Store)!, log),
            new PegasusLogFile(PegasusLogs, log), memory,
            processes, closer,
            new PegasusReportFile(PegasusLogs, log),
            real, new PlanWindow(gated, TimeProvider.System, () => PlanSite.SimBrief, log, a => checks.SeenAirframes(a)),
            new BookingWindow(gated, TimeProvider.System, site => site, log, session: s => checks.Seen(SessionSite.Vamsys, s)),
            processes, starter,
            new WindowsPegasusWindow(o.Sim, PegasusNames.Shipped, () => programs.ProcessName(Tools.Pegasus)), PegasusNames.Shipped, checks)
        {
            Profiles = new(new HttpProfileSource(calls.Client(), version, log), o.DataFolder, TimeProvider.System, log, calls),
            Airframes = new(o.DataFolder, log), AirlineAirport = new(o.DataFolder, log), JumpseatPress = new(o.DataFolder, log),
            Plugins = plugins, Own = own,
            Fr24 = new HttpFr24Source(calls.Client(), version, log: log),
            AdsbLol = new HttpAdsbLolSource(calls.Client(), version, log: log),
            History = network,
            Front = new WindowsAppFront(programs.ProcessName, starter),
            ClosingRound = elevated.NewRound,
            Apps = new(sources, sources, processes, starter, closer, new WindowsAppPicker(o.Sim, post), processes, TimeProvider.System),
            VPilot = new VPilotPipe(log),
            PluginFolder = new VPilotPluginFolder(o.Sim, Path.Combine(AppContext.BaseDirectory, "vpilot-plugin", VPilotPluginFolder.FileName),
                () => Path.GetDirectoryName(detector.Executable(Tools.VPilot)),
                () => processes.Running([Tools.VPilot]).GetValueOrDefault(Tools.VPilot), log: log),
            Tablet = chosen =>
            {
                bool? Msfs() => processes.Running([ProgramList.Sim]).GetValueOrDefault(ProgramList.Sim);
                return new(new TabletPackage(o.Sim, Path.Combine(AppContext.BaseDirectory, TabletPackage.SourceFolder), chosen,
                    () => WindowsSimStart.UserConfig(WindowsProgramDetector.Sim()), Msfs, log), Msfs, new WindowsCommunityPicker(o.Sim, post));
            },
            Filing = new FilingWindow(gated, TimeProvider.System, () => FilingAddress.Site, log, s => checks.Seen(SessionSite.Vatsim, s)),
            Lists = new(gated, TimeProvider.System, site => site, log, session: s => checks.Seen(SessionSite.Vamsys, s)),
            Jumpseat = new(gated, TimeProvider.System, site => site, log, s => checks.Seen(SessionSite.Vamsys, s)),
            AirlineEvents = new(gated, TimeProvider.System, site => site, log, session: s => checks.Seen(SessionSite.Vamsys, s)),
            NetworkEvents = network,
            Sky = new WayPoint.Core.Weather.ActiveSkyFile(WayPoint.Core.Weather.ActiveSkyFile.Address, log: log),
            RealWeather = new WayPoint.Core.Weather.HttpRealWeather(calls.Client(), version),
            Outside = calls,
            Latest = new WayPoint.Core.Updates.LatestFile(WayPoint.Core.Updates.LatestFile.Client(calls), version, log),
            KeepAwake = new WindowsKeepAwake(),
        };
    }

    /// <summary>The session checks look at the same pages as the two windows, through the same site functions.</summary>
    private static SiteSessions Checks(IPageWindowHost host, Func<PlanSite> plan, Func<BookingSite, BookingSite> booking,
        Func<PlanSite> filing, Action<string> log, TimeProvider clock)
    {
        SiteSessions sessions = null!;
        SessionPage? Page(SessionSite which)
        {
            if (which == SessionSite.SimBrief)
            {
                var to = plan();
                var start = to.At(SimBriefAddress.Planning);
                PageLook? Read(PageAnswer a) => a.Json is { } json ? PlanPageScript.Parse(json) : null;
                return new(PageTitles.SignInSimBrief, start, to.Rules, PlanPageScript.Source, PlanPageScript.Look([]), a =>
                {
                    if (Read(a) is not { } look) return null;
                    sessions.SeenAirframes(look.Airframes);
                    return PlanSteps.Session(look, a.Address, start);
                })
                { Lacks = a => Read(a) is { Airframes.Count: 0 } };
            }
            if (which == SessionSite.Vatsim)
            {
                var to = filing();
                // The form without any values: the button being there means signed in.
                var start = to.At(new Uri($"https://{FilingAddress.Host}/pilots/flightplan"));
                return new(PageTitles.SignInVatsim, start, to.Rules, FilingPageScript.Source, FilingPageScript.Look(),
                    a => a.Json is { } json && FilingPageScript.Parse(json) is { } look ? FilingSteps.Session(look, a.Address, start) : null);
            }
            if (sessions.Airline() is not { } airline) return null;
            var site = booking(BookingSite.For(airline));
            return new(PageTitles.SignInVamsys, site.Start, site.Rules, BookingPageScript.Source, BookingPageScript.LookOnly,
                a => a.Json is { } json && BookingPageScript.Parse(json) is { } look ? BookingSteps.Session(look, a.Address) : null);
        }
        return sessions = new SiteSessions(host, clock, Page, log);
    }
}
