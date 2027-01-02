using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using WayPoint.App;
using WayPoint.Core.Airports;
using WayPoint.Core.Apps;
using WayPoint.Core.Lock;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Report;
using WayPoint.Core.Reset;
using WayPoint.Core.Sim;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;

internal static class Program
{
    /// <summary>The start picture's window while it stands; none in a start that shows none.</summary>
    private static Splash? _splash;

    /// <summary>Who starts wayPoint again after a crash; none before the start is through.</summary>
    private static Comeback? _comeback;
    private static bool _quiet;

    [STAThread]
    private static int Main(string[] args)
    {
        // The second run that only waits for a crash. It has no part of the program's start.
        if (Comeback.Run(args) is { } watched) return watched;
        // Velopack first: an install, update or uninstall hook is handled here and the process ends. The shortcuts carry
        // the same app id (vpk pack --aumid), so Windows heads the notifications with "wayPoint" and the diamond. On
        // uninstall wayPoint's notification key and its entry in Windows' start list go; the data folder and the client's
        // companion stay. The entry goes before a change of version too, for an older wayPoint could not start with it.
        // A fetched update goes in only by the pilot's press, never by itself at a start; it is offered again.
        Velopack.VelopackApp.Build()
            .SetAutoApplyOnStartup(false)
            .SetAppUserModelId(WindowsToasts.AppId)
            .OnBeforeUpdateFastCallback(_ => WindowsStartEntry.Leave(UnseenWindows.Test, Environment.ProcessPath, () => new WindowsStartList()))
            .OnBeforeUninstallFastCallback(_ =>
            {
                WindowsStartEntry.Leave(UnseenWindows.Test, Environment.ProcessPath, () => new WindowsStartList());
                WindowsToasts.Unregister(_ => { });
            })
            .Run();
        AppOptions options;
        FixtureFlight? fixture = null;
        try
        {
            var settings = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            options = AppOptions.Parse(args, File.Exists(settings) ? File.ReadAllText(settings) : null);
            if (options.Sim == SimSourceKind.Replay)
            {
                using var reader = File.OpenText(options.Fixture!);
                fixture = FixtureFlight.Parse(reader, PluginRegistry.DeclaredBy(WayPoint.Plugins.BuiltIn.All));
            }
        }
        catch (Exception e) when (e is OptionsException or FixtureFormatException or IOException or UnauthorizedAccessException)
        {
            return Fail(2, e.Message, AppOptions.FailedLogFolder(args) is { } folder ? new FileLog(folder) : null);
        }

        _quiet = options.Back;
        var log = new FileLog(options.DataFolder);
        var url = $"http://{(options.Bind == "::1" ? "[::1]" : options.Bind)}:{options.Port}/";

        // One instance per data folder: a second start asks the running one to show its window.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(options.DataFolder.ToUpperInvariant())))[..16];
        using var mutex = new Mutex(true, $@"Local\wayPoint-{key}", out var first);
        // The pilot was faster: theirs stays as it is, and is not brought to the front.
        if (!first && options.Back) return 0;
        var reset = new FolderReset(options.DataFolder, WayPoint.Plugins.BuiltIn.All);
        // A restart after a reset waits for the wayPoint that asked for it to have gone.
        if (!first && reset.Pending is not null) first = WaitedFor(mutex);
        if (!first && options.Reset)
            return Fail(4, "wayPoint is running. Close it from the tray first, then start it with --reset.", log);
        using var second = new SecondStart(key);
        if (!first)
        {
            second.Ask();
            return 0;
        }
        CrashLine.Watch(log.Write, () => _splash?.End(), () => _comeback?.Leave());
        // Before any window handle exists, or it fails.
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        var moments = StartMoments.OfThisProcess();
        // On a thread of its own from here on; nothing of the start waits for it.
        using var splash = _splash = Splash.Begin(new(First: true, ShowsWindow: !options.Tray, UnseenWindows.On), options.DataFolder, options.Port, log.Write,
            () => moments.Mark(StartMoment.FirstFrame));
        return Start(args, options, fixture, log, url, reset, second, splash, moments);
    }

    /// <summary>
    /// The whole start and the run. A method of its own: its code is made, and what it needs loaded, while the
    /// splash is on its way, not before Main begins.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Start(string[] args, AppOptions options, FixtureFlight? fixture, FileLog log, string url, FolderReset reset, SecondStart second, Splash? splash, StartMoments moments)
    {
        if (options.Reset) reset.Ask(ResetKind.Settings);
        var startEntry = WindowsStartEntry.For(options, UnseenWindows.Test, () => new WindowsStartList(), Environment.ProcessPath, log.Write);
        // Before any store, log or window holds a file.
        if (reset.RunPending() is { } done)
        {
            // Both resets take the settings, and with them the switch.
            startEntry.Set(false);
            if (done.Kind == ResetKind.Everything && !UnseenWindows.Test) WindowsToasts.Unregister(log.Write);
            log.Write($"Reset: {done.Kind}; removed {done.Removed.Count}{(done.Failed.Count > 0 ? $", could not remove {string.Join(", ", done.Failed)}" : "")}.");
            if (done.Unread.Count > 0)
                log.Write($"Reset: what {string.Join(", ", done.Unread)} declares can't be read, so its files stayed{(done.Left.Count > 0 ? $"; one may be a saved key: {string.Join(", ", done.Left)}" : "")}.");
        }

        // Read before this start writes "Started at": it is the run before this one, for the Start screen to offer a report of.
        var lastRun = LastRun.Parse(log.Tail());
        moments.WriteTo(log.Write);

        // From the list wayPoint was built with, whether its plugins start or not: what is stored is cleared in any case.
        var kept = new RealAnswerRules([WayPoint.Plugins.BuiltIn.KeyedFlights, WayPoint.Plugins.BuiltIn.FreeFlights]);
        // A file that is only locked is tried again while running; live values work either way.
        using (var store = new ReopeningStore(() => FlightStore.Open(options.Database, log.Write, rules: kept), log.Write))
        {
            var windows = new WindowsThread(log.Write);
            Action<Action> post = action => windows.Post(_ => action(), null);
            // Every end that somebody wants goes this way.
            Action end = () =>
            {
                _comeback?.Leave();
                post(TrayIcon.End);
            };
            var services = Services.Build(options, fixture, log.Write, post: post);
            var source = services.Sim;
            store.TryOpen(source.Clock.GetUtcNow());
            // Before the session, which reads the logbook. Refused with the real sim, whose flights stay the pilot's own.
            if (options.History > 0) HistoryFlights.Seed(store, options.Fixture!, options.History, services.Plugins.Variables, log.Write);
            if (options.Logbook is { } book) ExampleLogbook.Seed(store, options.Fixture!, book, services.Plugins.Variables, log.Write);
            // The airport file, read once; the plans add their own names to it.
            var airports = AirportDirectory.Shipped();
            log.Write($"Airports: {airports.Count} from {airports.Source}");
            if (services.Lists is { } airlineLists) airlineLists.Airports = airports;
            var reader = new PlanReader(services.Plans, log.Write)
            {
                Seen = plan =>
                {
                    airports.Learn(plan.Origin.Icao, plan.Origin.Name);
                    airports.Learn(plan.Destination.Icao, plan.Destination.Name);
                },
            };
            var setup = new SetupService(services.Settings, reader, services.Detector)
                { Wallpapers = new WallpaperStore(options.DataFolder, log.Write), StartEntry = startEntry };
            setup.FollowStartEntry();
            // Before anything of a plugin is asked: the one gate goes by the pilot's switches.
            services.Plugins.SwitchedOn = setup.SwitchedOn;
            var session = new FlightSession(new FlightRecorder(store, log.Write), new StageRules(), new SessionRules(), source.Kind,
                () => setup.Settings, log.Write, WayPoint.Core.Tracking.ReportKeeperFile.For(services.Plugins, options.DataFolder, log.Write), source.Clock, services.Plugins, new(options.DataFolder, log.Write)) { LookFile = new(options.DataFolder, log.Write), Directory = airports, Runways = RunwayDirectory.Shipped(log.Write), LocalTimes = new(airports, new WindowsCountryZones(log.Write)), PassSelcal = options.PassSelcal, AircraftProfiles = services.Plugins.Profiles };

            var apps = new AppsService(services.Apps, setup, services.Detector, log.Write);
            var hub = new SnapshotHub { CrashedLastTime = lastRun.Crashed };
            var worker = new SessionWorker(session, source, hub, log.Write,
                new WorkerPlans(reader, services.Loopback, services.Watch, services.Opener, setup)
                {
                    Networks = services.Networks, Sky = services.Plugins.Filler<WayPoint.Core.Plugins.Contracts.ISimWeather>, RealWeather = services.Plugins.Filler<WayPoint.Core.Plugins.Contracts.IForecast>, Connector = services.Connector, NetworkStarted = services.NetworkStarted,
                    Installed = services.Installed, Aircraft = services.Aircraft, Profiles = services.Profiles, Airframes = services.Airframes, AirlineAirport = services.AirlineAirport, Jumpseat = services.Jumpseat, JumpseatPress = services.JumpseatPress, Outside = services.Outside, Tracking = services.Tracking, HandOver = services.HandOver,
                    Booking = services.Booking, Sessions = services.Sessions, OwnPages = services.OwnPages, Lists = services.Lists, Events = services.AirlineEvents, Filing = services.Filing,
                    Client = new(services.Client, TimeProvider.System) { Of = services.Plugins.Pairs.FirstOrDefault(p => p.Client.Plugin.Manifest?.Pipe is not null)?.Client.Plugin.Id, Folder = services.PluginFolder, Name = services.Plugins.Pairs.FirstOrDefault()?.Client.Plugin.Name ?? "the client" },
                    Closing = new(services.ClosingWatch, services.Closer, services.Detector.Executable, services.Plugins.Filling<WayPoint.Core.Plugins.Contracts.IClosingGuard>(), TimeProvider.System, services.ClosingRound),
                    Starting = new(services.StartingWatch, services.Starter, TimeProvider.System),
                    Handling = new(services.TrackerWindow, TimeProvider.System),
                    Apps = apps, CameBack = options.Back, Front = services.Front,
                    // Of the real sim's wayPoints alone: an example or a test run acts on nothing they share.
                    Hand = options.Sim == SimSourceKind.Real && !UnseenWindows.Test ? new(new HandMark(HandMark.Name), TimeProvider.System) : null,
                });
            // The network the pilot's saved id is on.
            var network = WayPoint.Core.NetworkClient.FlightNetwork.Flown(services.Plugins, services.Plugins.Scenarios.Pilots.Network ?? "");
            var history = new HistoryService(services.History, network, worker, setup, TimeProvider.System, log.Write);
            var events = services.NetworkEvents is { } eventsSource
                ? new EventsService(new WayPoint.Core.Events.NetworkEventsCache(eventsSource, TimeProvider.System, Path.Combine(options.DataFolder, network.Id + FolderReset.EventsEnd), log.Write, network.Name),
                    services.Networks(network.Id), services.Places, worker, services.Sim.Clock.GetUtcNow, TimeProvider.System, log.Write, services.Outside, network.Name, services.Plugins.EventsSiteOf(network.Id))
                : null;
            var realStore = new WorkerRealStore(worker, TimeProvider.System);
            var keys = new SecretSlots(options.DataFolder, new DpapiProtector(), log.Write);
            var realKey = keys.For(WayPoint.Plugins.BuiltIn.KeyedFlights)!;
            setup.Keys = keys.For;
            var realCalls = new RealWorldCalls(services.KeyedFlights, services.FreeFlights, realKey, realStore,
                () => setup.Loaded ? setup.CreditCeiling : null, TimeProvider.System, log.Write);
            // One object for both: a backup is not made while an old one is cleared.
            var copies = new StoreBackup(options.Database, TimeProvider.System, log: log.Write, rules: kept);
            var realWorld = new RealWorldService(realCalls, new TwinFinder(realCalls, realStore, TimeProvider.System), realStore, worker, setup,
                realKey, copies, TimeProvider.System, log.Write);
            setup.RealWorld = realWorld.View;
            worker.RealWorld = realWorld;
            // Explorer opens on the PC's own data only: an example run or a test names no folder of its own.
            Action<string> openFolder = options.Sim == SimSourceKind.Real && !UnseenWindows.On
                ? BackupService.OpenInExplorer : _ => log.Write("Would open the folder of the backups.");
            var backups = new BackupService(copies, worker, hub, setup, openFolder, log.Write);
            worker.Backups = backups;
            var ownAircraft = new OwnAircraft(services.Own, services.Plugins, setup, worker, options.Sim == SimSourceKind.Real && !UnseenWindows.On
                ? BackupService.OpenInExplorer : _ => log.Write("Would open the folder of the aircraft profiles."), log.Write);
            var tabletParts = services.Tablet(() => setup.CommunityFolder);
            var tablet = new TabletService(tabletParts, setup, log.Write);
            // After the worker: its constructor publishes the first snapshot, which the ask count reads.
            var pin = new PinLock(new FilePinStore(options.DataFolder, new DpapiProtector(), log.Write), TimeProvider.System,
                () => OpenAsks.Count(hub.Latest), new FileDeviceStore(options.DataFolder, new DpapiProtector(), log.Write),
                () => OpenAsks.Messages(hub.Latest));
            // The window shows only while a screen is unlocked, or with no PIN.
            services.Pages.MayShow = () => pin.AnyUnlocked;
            // A countdown needs a page somebody could stop it on: a window off the screen is none.
            // A phone that is signed in and connected is a screen too, whatever the PC's own screen does.
            worker.ScreenSeen = () => (hub.Watched && pin.AnyUnlocked) || hub.DeviceWatched;
            worker.Locked = () => !pin.AnyUnlocked;
            var cards = new SimCards(() => hub.Latest.AircraftLoaded, () => !pin.AnyUnlocked, TimeProvider.System);
            // Made later, with the window: until then there is nobody to send a test.
            ToastService? toasts = null;
            WebServer.WebParts? parts = null;
            var phoneListener = new PhoneListener(at => WebServer.BuildPhone(parts!, at), log.Write);
            var phone = new PhoneAccess(phoneListener, setup, pin, services.Network, services.Firewall, () => options.Port,
                Environment.ProcessPath ?? "", log.Write);
            // After the worker, whose constructor publishes the first snapshot.
            var installer = new VelopackUpdates(log.Write);
            var updater = new WayPoint.Core.Updates.Updater(installer, services.Latest, VelopackUpdates.ThisBuild(),
                () => hub.Latest.FlightOpen, TimeProvider.System, log.Write,
                () => services.Outside?.Until(WayPoint.Core.Outside.OutsideSites.Latest));
            hub.Update = updater.View;
            updater.Changed += view => hub.Update = view;
            var appVersions = AppUpdatesService.ListOf(services.AppVersions, setup, hub, options.DataFolder, TimeProvider.System, log.Write);
            // Whatever its switch in Settings says: a row shows the installed version with it off too.
            var installedVersions = new InstalledVersions(services.Apps.Versions, apps, () => Services.AppVersionWays, () => hub.Latest.FlightOpen, TimeProvider.System, log.Write);
            var appProjects = AppUpdatesService.ProjectsOf(services.AppProjects, setup, hub, installedVersions, options.DataFolder, TimeProvider.System, log.Write);
            var appUpdates = new AppUpdatesService(apps, setup, hub, appVersions, installedVersions, () => Services.AppVersionWays, options.DataFolder, TimeProvider.System, log.Write, appProjects);
            IResetCopyPlace copyPlace = options.Sim == SimSourceKind.Real && !UnseenWindows.On
                ? new WindowsResetCopyPlace(post) : new BesideResetCopyPlace(options.DataFolder);
            var resetting = new ResetService(reset, copyPlace, () => hub.Latest.WaitsFor(ResetService.FlightOpenReason),
                () => AppRestart.Restart(args, end, log.Write), log.Write);
            parts = new WebServer.WebParts(worker, hub, TimeSpan.FromMilliseconds(250),
                Path.Combine(AppContext.BaseDirectory, "wwwroot"), pin, setup, apps, history, phone, realWorld)
                { Events = events, Airports = airports, Reset = resetting, Backups = backups, Tablet = tablet, Cards = cards, NotifyTest = () => toasts?.TestAsync(), WindowsShows = () => toasts?.Sender.Shows(), Updates = (updater, end),
                    Report = new(VelopackUpdates.ThisBuild().Number.ToString(3), installer.Installed, lastRun, () => log.Tail()),
                    Opening = new(services.Opener, log.Write, TimeProvider.System), Plugins = services.Plugins, Log = log.Write, Own = ownAircraft };
            var web = WebServer.Build(options, parts);
            try { web.StartAsync().GetAwaiter().GetResult(); }
            catch (IOException e)
            {
                log.Write(e.Message);
                return Fail(3, $"Port {options.Port} is in use. Start wayPoint with another --port.", log);
            }
            moments.Mark(StartMoment.ServerListening);
            if (services.Loopback is WayPoint.Core.Plugins.LocalLoopback loopback) loopback.OwnPorts = () => WebServer.BoundPorts(web, phoneListener);
            phone.RestoreAsync().GetAwaiter().GetResult();
            worker.Start();
            realWorld.Start();
            updater.Start();
            appVersions.Start();
            installedVersions.Start();
            appProjects.Start();
            tablet.Start();
            var awake = new KeepAwakeService(hub, () => setup.Settings.KeepAwake, services.KeepAwake, log.Write);
            awake.Start();
            log.Write($"Started at {url}");
            _comeback = Comeback.Begin(options, args, log.Write);
            _ = Task.Run(worker.ReadAheadAsync);

            var exit = new ExitQuestion([worker.NotSavedAsync, worker.EndOpenAsync], ExitWindow.Ask, end, log.Write);
            DesktopWindow? window = null;
            SynchronizationContext.SetSynchronizationContext(windows);
            using (var tray = new TrayIcon(() => window?.Open(), () => exit.Press(), log.Write, pin))
            {
                window = new DesktopWindow(new Uri(url), options.DataFolder, post, services.Opener,
                    localOnly: options.Sim != SimSourceKind.Real, log.Write, tray.Tell, () => TrayIcon.OpenPage(url, log.Write)) { Splash = splash, Moments = moments, ToTray = () => setup.Settings.CloseToTray, UnderWay = worker.UnderWayAsync, Exit = () => exit.Press(kept: () => window?.Open()) };
                var shown = window;
                if (services.Apps.Picker is WindowsAppPicker picker)
                    picker.Owner = () => shown.OnScreen && shown.Handle != 0 ? new Owned(shown.Handle) : null;
                if (tabletParts.Picker is WindowsCommunityPicker folderPicker)
                    folderPicker.Owner = () => shown.OnScreen && shown.Handle != 0 ? new Owned(shown.Handle) : null;
                if (copyPlace is WindowsResetCopyPlace copyWindow)
                    copyWindow.Owner = () => shown.OnScreen && shown.Handle != 0 ? new Owned(shown.Handle) : null;
                hub.WindowShown = () => shown.OnScreen;
                if (services.Pages is WebViewPageHost pages) pages.OnTop = () => setup.Settings.KeepOnTop;
                // After the worker, whose constructor sets Changed.
                setup.Changed += () => shown.KeepOnTop(setup.Settings.KeepOnTop);
                shown.KeepOnTop(setup.Settings.KeepOnTop);
                second.Listen(shown.Open);
                // A sign-in done: back to wayPoint, not left behind the window that has closed.
                services.Sessions.SignedInByPilot += _ => shown.Open();
                // The Windows notifications, while the window is not in front. A test run only writes them to the log.
                toasts = new ToastService(hub, () => setup.Loaded ? setup.Settings.Notifications ?? new() : new(), () => splash?.Standing != true && Foreground.IsOurs(), () => !pin.AnyUnlocked, log.Write,
                    async (id, round) => await worker.StopClientAsync(id, round),
                    told =>
                    {
                        shown.Open();
                        shown.Tell(System.Text.Json.JsonSerializer.Serialize(told, System.Text.Json.JsonSerializerOptions.Web));
                    }) { Stay = async id => (await worker.StayConnectedAsync(id)).Result == CommandResult.Ok, SimInFront = Foreground.IsSim, CardPossible = cards.Possible, CardSender = UnseenWindows.Test ? new LoggedCards(log.Write) : cards, TestCards = cards };
                if (UnseenWindows.Test) toasts.Sender = new LoggedToasts(log.Write);
                else
                {
                    WindowsToasts.Register(Path.Combine(AppContext.BaseDirectory, "wayPoint.png"), log.Write);
                    toasts.Sender = new WindowsToasts(toasts.Pressed, log.Write);
                }
                tray.Way = toasts.TellAsync;
                tray.WindowsEnds = () =>
                {
                    _comeback?.Leave();
                    log.Write("Windows is closing.");
                    worker.SaveNow();
                    // The rest of the end, as far as Windows leaves time for it.
                    end();
                };
                toasts.Start();
                // In the tray no window is on its way: when the pilot opens it later, that is no part of the start.
                if (options.Tray) moments.End();
                else shown.Open();
                Application.Run();
                _comeback?.Leave();
                windows.End();
                // This thread waits for tasks from here on.
                SynchronizationContext.SetSynchronizationContext(null);
                // First: nothing that ends below can hold or lose it.
                worker.SaveNow();
                toasts.DisposeAsync().AsTask().GetAwaiter().GetResult();
                // On the thread it lives on, before the other windows.
                shown.Dispose();
            }

            // The window first, on the thread it lives on; nothing after this waits for it.
            services.Pages.Dispose();
            awake.DisposeAsync().AsTask().GetAwaiter().GetResult();
            // Before the worker, whose channel a stopping read still posts to.
            updater.DisposeAsync().AsTask().GetAwaiter().GetResult();
            appVersions.DisposeAsync().AsTask().GetAwaiter().GetResult();
            appProjects.DisposeAsync().AsTask().GetAwaiter().GetResult();
            installedVersions.DisposeAsync().AsTask().GetAwaiter().GetResult();
            appUpdates.DisposeAsync().AsTask().GetAwaiter().GetResult();
            tablet.DisposeAsync().AsTask().GetAwaiter().GetResult();
            history.DisposeAsync().AsTask().GetAwaiter().GetResult();
            RealWorldService.EndAsync(backups, realWorld).GetAwaiter().GetResult();
            worker.DisposeAsync().AsTask().GetAwaiter().GetResult();
            services.FakePage?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            services.FakeBooking?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            services.FakeFiling?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            phoneListener.DisposeAsync().AsTask().GetAwaiter().GetResult();
            web.StopAsync().GetAwaiter().GetResult();
            _comeback?.End(log.Write);
            log.Write("Stopped.");
            return 0;
        }
    }

    private sealed record Owned(IntPtr Handle) : IWin32Window;

    /// <summary>Waits for the wayPoint that is closing to let go of the data folder.</summary>
    private static bool WaitedFor(Mutex mutex)
    {
        try { return mutex.WaitOne(TimeSpan.FromSeconds(60)); }
        catch (AbandonedMutexException) { return true; }
    }

    private static int Fail(int code, string message, FileLog? log) => StartFailure.Tell(code, message, log is null ? null : log.Write, _splash, text =>
    {
        Console.Error.WriteLine(text);
        if (!Console.IsErrorRedirected && !_quiet) MessageBox.Show(text, "wayPoint", MessageBoxButtons.OK, MessageBoxIcon.Error);
    });
}
