using WayPoint.Tests.Plugins;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Booking;
using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Setup;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;
using static WayPoint.Tests.StageSnapshotTests;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>
/// One snapshot of the example flight per state of the page. The web tests render these files, so the C# and
/// TypeScript shapes can't drift apart. WAYPOINT_UPDATE_FIXTURES=1 writes them anew.
/// </summary>
public sealed class StageSnapshotTests
{
    internal sealed class Drive : IDisposable
    {
        private readonly TempFolder _folder;
        private FlightStore _store;
        public FlightStore Store => _store;
        private FixtureFlight _flight = Example();
        private DateTimeOffset _now;

        private readonly bool _noStore;
        private readonly Func<SetupSettings>? _setup;

        public Drive(bool noStore = false, params StoredFlight[] held) : this(null, noStore, held) { }

        public Drive(Func<SetupSettings>? setup, bool noStore = false, params StoredFlight[] held)
        {
            // The first run is done, so the older states land on their own pages.
            (_noStore, _setup) = (noStore, setup ?? (() => Plans.Off with { Stored = true, StartTools = true }));
            _folder = new TempFolder();
            _store = QuickStore.Open(_folder.Db);
            foreach (var flight in held)
            {
                _store.Save(new FlightBatch(flight, [], flight.Stages, []));
                if (flight.Plan is { } plan) _store.SavePlan(flight.Id, plan);
            }
            Session = Open();
            _now = _flight.StartUtc;
        }

        /// <summary>Plays another fixture; before anything else is done.</summary>
        public Drive Using(FixtureFlight flight)
        {
            (_flight, _now) = (flight, flight.StartUtc);
            return this;
        }

        /// <summary>Earlier flights for the debrief to compare with, as <c>--history</c> writes them.</summary>
        public Drive History(int count)
        {
            HistoryFlights.Seed(_store, Path.Combine(AppContext.BaseDirectory, "fixtures", Approach), count, Support.Declared);
            return this;
        }

        public FlightSession Session { get; private set; }
        /// <summary>The lines the session wrote to its log.</summary>
        public List<string> Log { get; } = [];
        private FlightSession Open() => new(
            new FlightRecorder(_noStore ? new ReopeningStore(() => throw new StoreException("store-newer", "From a newer version.")) : _store),
            new StageRules(), new SessionRules(), SimSourceKind.Replay, _setup, Log.Add, plugins: BuiltIns())
            // Of invented airports: the first country has one zone, the second two, where the plan tells which.
            // A short list: the files are about the flight, not about every type SimBrief has.
            { Types = new WayPoint.Core.Aircraft.AircraftTypes(["A319", "A320", "A321", "A20N"]), LocalTimes = LocalTimesTests.Invented() };
        private DateTimeOffset At(int seconds) => _flight.StartUtc.AddSeconds(seconds);

        /// <summary>Plays the flight up to and including the second given; the pause moves later seconds on.</summary>
        public Drive Play(int to, int from = 0)
        {
            foreach (var signal in _flight.Signals(TimeSpan.FromSeconds(from)))
            {
                if (signal.At > At(to)) break;
                Session.Handle(signal);
                Session.Tick(signal.At);
            }
            _now = At(to);
            return this;
        }

        /// <summary>What the looks at the sites said.</summary>
        public Drive Apps(params AppNoticeView[] notices)
        {
            Session.AppsSeen(notices);
            return this;
        }

        public Drive Sessions(IReadOnlyDictionary<string, string> sessions)
        {
            Session.SessionsSeen(sessions);
            return this;
        }

        /// <summary>Start, pressed before the flight begins.</summary>
        public Drive Start()
        {
            Assert.Equal(CommandResult.Ok, Session.Start(new("justFly", "XEXA", "XEXB"), _flight.StartUtc));
            return this;
        }

        /// <summary>The sim connects and has not sent a sample yet.</summary>
        public Drive Connect()
        {
            Session.Handle(new SimConnected(_now, "MSFS 2024"));
            Session.Tick(_now);
            return this;
        }

        public Drive Wait(int seconds)
        {
            _now = _now.AddSeconds(seconds);
            Session.Tick(_now);
            return this;
        }

        public Drive Close()
        {
            Session.Handle(new SimClosed(_now));
            return this;
        }

        public Drive Restart()
        {
            Session.Shutdown(_now);
            _store.Dispose();
            _store = QuickStore.Open(_folder.Db);
            Session = Open();
            return this;
        }

        /// <summary>A restart as the program makes it: what is on this PC is known, and the programs given run.</summary>
        public Drive Back(params string[] up)
        {
            Restart();
            _up.Clear();
            _up.UnionWith(up);
            Session.ToolsFound(Support.Programs.All.ToDictionary(t => t, _ => true));
            Session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, t => (bool?)_up.Contains(t)));
            return LetGo().Look();
        }

        public Drive Resume()
        {
            Assert.Equal(CommandResult.Ok, Session.Resume(Snapshot.Flight!.Id, _now));
            return this;
        }

        /// <summary>Start on a SimBrief offline flight, with every tool found, ticked and running.</summary>
        public Drive StartOffline(string callsign = "XMP123")
        {
            var tools = Support.Programs.All.ToDictionary(t => t, _ => true);
            Session.ToolsFound(tools);
            Session.ToolsSeen(tools.ToDictionary(t => t.Key, t => (bool?)t.Value));
            Assert.Equal(CommandResult.Ok, Session.Start(Plans.Start(Tools.SimBriefOffline, callsign), _flight.StartUtc));
            return this;
        }

        /// <summary>The answer to the read now wanted, or to one pressed by hand.</summary>
        public Drive Read(string file)
        {
            var id = Session.FlightId!;
            var ticket = Session.TakeWantedRead() ?? Session.PlanRead(id, ReadReason.MadeThePlan).Ticket!;
            Session.PlanArrived(ticket, Plans.Read(file, SimBriefAddress.StaticId(id)), _now);
            return Real();
        }

        /// <summary>The forecast and the warnings, when they are due, from the invented answers.</summary>
        public Drive Real()
        {
            if (Session.RealWeatherRequest(_now) is { } due)
                Session.ApplyRealWeather(due, (Weather ?? new FixtureRealWeather(Path.Combine(AppContext.BaseDirectory, "fixtures"), () => _now)).ReadAsync(due.Airports, default).Result, _now);
            return this;
        }

        /// <summary>In the place of the invented answers.</summary>
        public IRealWeatherSource? Weather { get; init; }

        /// <summary>The answer of the lookup of the real flight, as the finder would give it.</summary>
        public Drive Twin(string source, string outcome, string? why = null, string? number = null, string? type = null, int? dayOfJan = null,
            bool offKnown = false, string? attribution = null)
        {
            var ticket = Session.TakeWantedTwin(_now)!;
            var planned = new DateOnly(2026, 1, 10);
            var record = new TwinRecord(_now, source, outcome, why, number, type, dayOfJan is { } d ? new DateOnly(2026, 1, d) : null,
                "XEXA-XEXB", false, false, false, 0, null, planned);
            Session.TwinArrived(ticket, new TwinFound(record, offKnown ? new DateTimeOffset(2026, 1, dayOfJan ?? 10, 6, 41, 0, TimeSpan.Zero) : null, attribution), _now);
            return this;
        }

        public Drive Making(MakingStep step)
        {
            Session.Making(Session.FlightId!, step);
            return this;
        }

        public Drive Window(BookingAt at)
        {
            Session.Booking(Session.FlightId!, new(at), _now);
            return this;
        }

        public Drive BookedInWindow()
        {
            Assert.True(Session.Booked(Session.FlightId!, "778899", _now));
            return this;
        }

        public Drive Any2Gsx(long ofpId, string phase = "Preparation")
        {
            Session.LoaderArrived(Session.Generation, WayPoint.Core.Plugins.Contracts.Answer.Of(new WayPoint.Core.Plugins.Contracts.LoadingStatus(phase, ofpId == 0 ? null : $"{ofpId}")), _now);
            return this;
        }

        /// <summary>A loaded flight standing at another place.</summary>
        public Drive StandAt(double lat, double lon)
        {
            foreach (var signal in _flight.Signals().TakeWhile(s => s.At <= At(10)))
            {
                Session.Handle(signal is SimSampled s ? s with { Sample = s.Sample with { Latitude = lat, Longitude = lon } } : signal);
                Session.Tick(signal.At);
            }
            _now = At(10);
            return this;
        }

        /// <summary>Start on a SimBrief and VATSIM flight, with every tool found, ticked and running.</summary>
        public Drive StartVatsim()
        {
            var tools = Support.Programs.All.ToDictionary(t => t, _ => true);
            Session.ToolsFound(tools);
            Session.ToolsSeen(tools.ToDictionary(t => t.Key, t => (bool?)t.Value));
            Assert.Equal(CommandResult.Ok, Session.Start(Plans.Start(Tools.SimBriefVatsim), _flight.StartUtc));
            return this;
        }

        /// <summary>Start on a vAMSYS flight with every tool found, ticked and running.</summary>
        public Drive StartAirline(bool online)
        {
            var tools = Support.Programs.All.ToDictionary(t => t, _ => true);
            Session.ToolsFound(tools);
            Session.ToolsSeen(tools.ToDictionary(t => t.Key, t => (bool?)t.Value));
            Assert.Equal(CommandResult.Ok, Session.Start(Plans.Start(online ? Tools.VamsysVatsim : Tools.VamsysOffline), _flight.StartUtc));
            return this;
        }

        /// <summary>What Pegasus's log said, as a readable log.</summary>
        public Drive Pegasus(params TrackerSign[] signs)
        {
            Session.TrackerArrived(Session.FlightId!, new TrackerRead(true, signs), _now);
            return this;
        }

        private readonly HashSet<string> _up = [];
        private int _turn;

        private TimeSpan _handling;

        /// <summary>Turns of the handling as the worker makes them, one a second of its own clock; a press given is made.</summary>
        /// <summary>Pegasus's refresh and start buttons are not known, as before they were seen.</summary>
        public Drive Unproven()
        {
            Session.TrackerPresses = (PegasusNames.Shipped with
            {
                Controls = [.. PegasusNames.Shipped.Controls.Where(c => c.Control is PegasusControl.CompleteFlight or PegasusControl.Submit),
                    new(PegasusControl.Refresh, null, false), new(PegasusControl.Start, null, false),
                    new(PegasusControl.Continue, null, false), new(PegasusControl.Next, null, false)],
            }).Steps();
            return this;
        }

        public Drive Handle(PegasusLook look, int turns = 1)
        {
            for (var i = 0; i < turns; i++)
            {
                _handling += TimeSpan.FromSeconds(1);
                if (Session.TrackerTurn(_now, _handling, true, true, look.Told(), Session.TrackerLogNow()) is { } press)
                    Session.TrackerAnswered(press.FlightId, press.Step, new(PressResult.Pressed), _handling);
            }
            return this;
        }

        /// <summary>Start as the program does it: the run of starting is made, with nothing running yet.</summary>
        /// <param name="held">Nothing of it starts before <see cref="LetGo"/> finds what it waits for.</param>
        public Drive StartTheTools(StartRequest request, bool held = false)
        {
            Session.ToolsFound(Support.Programs.All.ToDictionary(t => t, _ => true));
            Session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)false));
            Assert.Equal(CommandResult.Ok, Session.Start(request, _flight.StartUtc));
            Session.BeginStarts(_now, TimeSpan.Zero, held);
            return this;
        }

        public Drive LetGo()
        {
            Session.ReleaseStarts(_now, TimeSpan.FromSeconds(_turn));
            return this;
        }

        /// <summary>SimConnect takes wayPoint.</summary>
        public Drive Linked()
        {
            Session.Handle(new SimConnected(_now, "Example sim"));
            return this;
        }

        /// <summary>The programs given are gone.</summary>
        public Drive Gone(params string[] tools)
        {
            _up.ExceptWith(tools);
            return Look().Look();
        }

        public Drive AppAnswer(string id, WayPoint.Core.Apps.AppStartResult result)
        {
            Session.AppStartAnswered(Session.FlightId!, id, result, _now);
            return this;
        }

        public Drive After(int seconds)
        {
            _turn += seconds;
            return Look();
        }

        /// <summary>One look of the run, after the programs given have come up.</summary>
        public Drive Look(params string[] up)
        {
            _up.UnionWith(up);
            var elapsed = TimeSpan.FromSeconds(++_turn);
            var look = Session.StartLook(elapsed);
            Session.StartStep(look.ToDictionary(t => t, t => (bool?)_up.Contains(t)), new HashSet<string>(), elapsed, elapsed, _now);
            return this;
        }

        public Drive Answer(string tool, StartResult result)
        {
            Session.StartAnswered(Session.FlightId!, tool, result, TimeSpan.FromSeconds(_turn), _now);
            return this;
        }

        public Drive Skip(AskId ask)
        {
            Assert.Equal(CommandResult.Ok, Session.SkipAsk(Session.FlightId!, ask, _now));
            return this;
        }

        public Drive DoneAsk(AskId ask)
        {
            Assert.Equal(CommandResult.Ok, Session.DoneAsk(Session.FlightId!, ask, _now));
            return this;
        }

        /// <summary>Tonight's plan with something taken out or changed.</summary>
        public Drive ReadChanged(Action<JsonNode> change)
        {
            var ticket = Session.PressedTicket();
            var json = JsonNode.Parse(Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId)).Raw)!;
            change(json);
            var raw = json.ToJsonString();
            Session.PlanArrived(ticket, new PlanAnswer.Got(SimBriefPlugged.Plan(raw), raw), _now);
            return this;
        }

        /// <summary>One answer from VATSIM, made of the invented fixtures, with the feed stamped now.</summary>
        public Drive Net(string? feed = null, string? atis = "atis-both", string? filings = null)
        {
            static string Text(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim", name + ".json"));
            var answer = new NetworkAnswer();
            if (feed is not null)
                answer = answer with { Feed = new NetworkRead<NetworkFeed>.Got(Plugins.VatsimPlugged.Feed(Text(feed)) with { UpdatedAt = _now }, _now) };
            if (atis is not null) answer = answer with { Atis = new NetworkRead<AtisList>.Got(Plugins.VatsimPlugged.Atis(Text(atis)), _now) };
            if (filings is not null) answer = answer with { Filings = new NetworkRead<FilingList>.Got(Plugins.VatsimPlugged.Filings(Text(filings)), _now) };
            Session.ApplyNetwork(Session.NetworkRequest()!, answer, _now);
            return this;
        }

        /// <summary>A second of the worker with the network's client connected as this flight, or not at all. No command goes anywhere.</summary>
        public Drive Client(bool connected)
        {
            Session.ClientTurn(_now, TimeSpan.Zero, true, connected ? new ClientState.Connected("XAMPLE1", "XTWN") : new ClientState.Disconnected());
            return this;
        }

        /// <summary>The same, second by second of the worker's own clock.</summary>
        public Drive Clients(int turns, bool screen = true)
        {
            for (var i = 0; i < turns; i++)
                Session.ClientTurn(_now, _handling += TimeSpan.FromSeconds(1), screen, new ClientState.Disconnected());
            return this;
        }

        private sealed class NotTold : IFilingJobTold
        {
            public void Step(FilingStep step) { }
            public Task<bool> MayPressAsync() => Task.FromResult(false);
            public bool SwitchedOn => false;
            public void NoWindow() { }
        }

        /// <summary>A look of the worker's at what is to be filed. The job it gives goes nowhere.</summary>
        public Drive FilingLooked()
        {
            Session.FilingDue(new NotTold(), _now);
            return this;
        }

        public Drive FilingPressed()
        {
            Assert.True(Session.MayFile(Session.FlightId!, Session.FilingRecordOf!.PlanId, _now));
            Session.FilingStepped(Session.FlightId!, new(FilingAt.Pressed));
            return this;
        }

        public Drive PlanPressed()
        {
            Assert.True(Session.MayPress(Session.FlightId!, _now));
            return Making(new(MakingAt.Pressed));
        }

        /// <summary>The page is told, and looks again some seconds later.</summary>
        public Drive Seen(int seconds)
        {
            _ = Snapshot;
            return Wait(seconds);
        }

        public Drive Press(AwayPress press)
        {
            Assert.Equal(CommandResult.Ok, Session.PressAway(Session.FlightId!, press, _now));
            return this;
        }

        public Drive Done()
        {
            Assert.Equal(CommandResult.Ok, Session.Done(Snapshot.Flight!.Id, _now));
            return this;
        }

        /// <summary>Plays on from where the flight now is.</summary>
        public Drive On(int to) => Play(to, from: (int)(_now - _flight.StartUtc).TotalSeconds + 1);

        public Snapshot Snapshot => Session.Snapshot(_now);

        /// <summary>What the file has of the briefing.</summary>
        public BriefingRecord? Briefing => _store.LoadBriefing(Session.FlightId!);

        /// <summary>The bytes of the file and of those beside it.</summary>
        public string Written()
        {
            _store.Dispose();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            return string.Concat(Directory.GetFiles(Path.GetDirectoryName(_folder.Db)!, "*", SearchOption.AllDirectories).Select(f => System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(f))));
        }

        /// <summary>The ATIS of the destination, read now, with these words.</summary>
        public Drive Atis(string words)
        {
            var list = new JsonArray(new JsonObject { ["callsign"] = "XEXB_ATIS", ["frequency"] = "127.000", ["atis_code"] = "K", ["text_atis"] = new JsonArray(words) });
            Session.ApplyNetwork(Session.NetworkRequest()!, new NetworkAnswer { Atis = new NetworkRead<AtisList>.Got(Plugins.VatsimPlugged.Atis(list.ToJsonString()), _now) }, _now);
            return this;
        }

        /// <summary>What the sim's weather program wrote now.</summary>
        public Drive Sky(string airport, string metar)
        {
            Session.SkyRead(FlownWeather.Of(new(_now, System.Collections.Immutable.ImmutableDictionary<string, string>.Empty.Add(airport, metar)), Session.SkyAirports(), _now), _now);
            return this;
        }

        public void Dispose()
        {
            _store.Dispose();
            _folder.Dispose();
        }
    }

    internal const string Approach = "example-flight-approach.jsonl";

    internal static Drive Started() => new Drive().Start();

    private static Drive Offline() => new Drive(() => Plans.Setup).StartOffline();
    private static Drive Planned() => Offline().Read("older.json").Read("matching.json").Any2Gsx(0);
    internal static Drive Flying(int to) => Planned().Play(30).Any2Gsx(900000002).Play(to, from: 31);

    /// <summary>A finished flight as the list shows it, in made-up data.</summary>
    internal static StoredFlight Held(string id, FlightStatus status, int day, StartInfo? start, FlightStage lastStage)
    {
        var at = new DateTimeOffset(2026, 1, day, 18, 0, 0, TimeSpan.Zero);
        var flight = new StoredFlight
        {
            Id = id, Source = "replay", Status = status, AircraftTitle = "Example Twinjet", StartedAt = at,
            EndedAt = at.AddHours(2), Start = start,
        };
        flight.Stages.Add(new StageRow(0, lastStage, at.AddMinutes(95), StageBasis.Observed, at.AddMinutes(95), 0));
        flight.NextStageSeq = 1;
        return flight;
    }

    private static StoredFlight Stopped(StoredFlight flight)
    {
        var at = Plans.Read("matching.json").Plan.Destination;
        flight.State.Detector = new DetectorState { Latitude = at.Lat, Longitude = at.Lon, LastAt = flight.EndedAt, Stage = FlightStage.OnStand };
        return flight;
    }

    private static StartInfo Typed(int day, string from, string? to) =>
        new("justFly", from, to, new DateTimeOffset(2026, 1, day, 17, 55, 0, TimeSpan.Zero));

    private static SetupSettings VatsimSetup => Plans.Setup with
    {
        Tools = new Dictionary<string, bool>(Plans.Setup.Tools) { ["vpilot"] = true }, Member = MemberId.Parse("9000001"),
    };

    private static SetupSettings AirlineSetup => VatsimSetup with
    {
        Tools = new Dictionary<string, bool>(VatsimSetup.Tools) { ["pegasus"] = true }, Airline = AirlineSite.Parse("airline.example"),
    };

    private static Drive Vamsys(bool online = true, params StoredFlight[] held) => new Drive(() => AirlineSetup, false, held).StartAirline(online);
    private static Drive VamsysWindow() => new Drive(() => AirlineSetup with { BookForMe = true }).StartAirline(true);
    private static Drive VamsysBooked(bool online = false) => Vamsys(online).Read("vamsys.json");

    /// <summary>Offline, booked, refreshed and loaded: Pegasus is to be started.</summary>
    private static Drive VamsysLoaded() => VamsysBooked().DoneAsk(AskId.TrackerRefresh).Any2Gsx(0).Play(30).Pegasus();

    /// <summary>A booked flight whose Pegasus wayPoint handles.</summary>
    private static Drive Handled(bool submit = true) =>
        new Drive(() => AirlineSetup with { HandleTracker = true, SubmitReport = submit }).StartAirline(false).Read("vamsys.json");

    /// <summary>The same flight on the stand, with the report still to be completed in Pegasus.</summary>
    private static Drive HandledStand(bool submit = true) => Handled(submit).DoneAsk(AskId.TrackerRefresh).Any2Gsx(0).Play(30)
        .Pegasus().Pegasus(TrackerSign.TrackingStarted).On(2860).Pegasus(TrackerSign.Completed);

    /// <summary>The booking picked up, MSFS up, vPilot and Pegasus on their way.</summary>
    private static Drive Starting() => new Drive(() => AirlineSetup).StartTheTools(Plans.Start(Tools.VamsysVatsim))
        .Read("vamsys.json").Look().Look(ProgramId.ActiveSky).Linked().Look(ProgramId.Msfs2024);

    /// <summary>A free flight with an app on each side of MSFS, MSFS on its way up.</summary>
    private static Drive WaitsForSim() => new Drive(() => AirlineSetup with
        {
            Apps = [AnApp("volanta", "Volanta"), AnApp("rex-atmos-core", "REX Atmos Core"), AnApp("beyondatc", "BeyondATC")],
        }).StartTheTools(new("justFly", "XEXA", "XEXB")).Look().Look(ProgramId.ActiveSky)
        .AppAnswer("volanta", WayPoint.Core.Apps.AppStartResult.Started).Look().Look(ProgramId.Msfs2024);

    private static WayPoint.Core.Apps.PilotApp AnApp(string id, string name) =>
        new(id, name, $@"C:\ExampleApps\{id}.exe", "hash", true, WayPoint.Core.Apps.AppMoment.OnStart, false);

    private static StoredFlight HeldArrival()
    {
        var destination = Plans.Read("matching.json").Plan.Destination;
        var flight = Held("last", FlightStatus.Completed, 9, null, FlightStage.OnStand);
        flight.State.Detector = new DetectorState { Latitude = destination.Lat, Longitude = destination.Lon, LastAt = flight.EndedAt, Stage = FlightStage.OnStand };
        flight.Plan = new PlanRecord("900000009", "wp-x", flight.StartedAt, flight.StartedAt, Plans.Text("matching.json", "vamsys-900001"));
        return flight;
    }

    internal static Drive Vatsim() => new Drive(() => VatsimSetup).StartVatsim();
    private static Drive Submit() => Vatsim().Read("matching.json").Net("feed-none", filings: "none");
    private static Drive Files() => new Drive(() => VatsimSetup with { FileForMe = true }).StartVatsim().Read("matching.json").Net("feed-none", filings: "none");
    private static Drive Connects() => Loaded(filed: new Drive(() => VatsimSetup with { ConnectForMe = true }).StartVatsim().Read("matching.json")
        .Net("feed-none", filings: "none").Net("feed-filed", filings: "filed"));
    private static Drive MakesPlan() => new Drive(() => Plans.Setup with { MakePlan = true }).StartOffline();
    private static Drive Filed(string filing = "filed") => Submit().Net("feed-filed", filings: filing);
    /// <summary>Filed, imported and loaded: the connect ask is open.</summary>
    private static Drive Loaded(string atis = "atis-both", Drive? filed = null) =>
        (filed ?? Filed()).Any2Gsx(0).Play(30).Any2Gsx(900000002).On(115).Net("feed-filed", atis);
    // A later second: a feed with the same stamp as the last one says nothing new.
    private static Drive Connected(string feed = "connected") => Loaded().Wait(5).Net(feed);
    // A minute after connecting the briefing gives way to the checks. The sim keeps sampling: a silent one ages every value.
    private static Drive Ready(string feed = "connected") => Connected(feed).On(182).Net(feed);
    internal static Drive Airborne(int to) => Ready().On(to).Net("connected");
    /// <summary>Stepped away in cruise, off the network, with a feed read since.</summary>
    private static Drive SteppedAway() => Airborne(1450).Client(true).Press(AwayPress.Leave).Press(AwayPress.Now).Client(true).Client(false).On(1480).Net("disconnected").Client(false);
    /// <summary>Back again before the descent, and flown to the stand.</summary>
    internal static Drive WasAway() => SteppedAway().On(1700).Client(true).Net("connected").Client(true).On(2860).Client(true);
    private static Drive Disconnecting() => Airborne(2860).Wait(620).Net("connected");

    /// <summary>A landed flight with something said about closing the tools, as the worker puts it there.</summary>
    private static Drive Told(WayPoint.Core.Closing.ClosingView view)
    {
        var drive = Started().Play(2860);
        drive.Session.ClosingSeen(view);
        return drive;
    }

    internal static Drive State(string name) => name switch
    {
        "prepare" => Started().Play(60),
        "taxi-out" => Started().Play(300),
        "climb" => Started().Play(900),
        "climb-by-itself" => new Drive().Play(900),
        "cruise" => Started().Play(1450),
        "descent" => Started().Play(2000),
        "approach" => Started().Play(2560),
        "taxi-in" => Started().Play(2700),
        "on-stand" => Started().Play(2860),
        "app-changed" => Started().Play(60).Apps(new AppNoticeView("n1", "volanta", "Volanta", "changed")),
        "app-changed-start" => new Drive().Apps(new AppNoticeView("n1", "volanta", "Volanta", "changed")),
        "closing-countdown" => Told(new("countdown", 1, 30, [])),
        "closing-left-open" => Told(new("left", 1, null, [new("pegasus", "waiting", "notReported"), new("activeSky", "leftOpen", "stillOpen")])),
        "on-stand-sim-closed" => new Drive().Play(2860).Close().Wait(5),
        "sim-silent" => new Drive().Play(1450).Wait(40),
        "sim-off" => new Drive(),
        "start-empty" => new Drive().Play(60),
        "start-recent" => new Drive(held:
        [
            // It stopped somewhere: with nothing to compare the place with, the typed XEXB is suggested as From.
            Stopped(Held("completed", FlightStatus.Completed, 9, Typed(9, "XEXA", "XEXB"), FlightStage.OnStand)),
            Held("incomplete", FlightStatus.Incomplete, 8, Typed(8, "XEXC", null), FlightStage.Cruise),
            Held("by-itself", FlightStatus.Completed, 7, null, FlightStage.OnStand),
        ]),
        "start-no-store" => new Drive(noStore: true),
        "started-sim-off" => Started(),
        "connected-no-sample" => Started().Connect(),
        "ambiguous" => new Drive().Play(1400, from: 1360),
        "interrupted-sim-closed" => new Drive().Play(1450).Close().Wait(20),
        "interrupted-restart" => new Drive().Play(1450).Restart().Play(1600, from: 1580),
        "resume-waiting" => new Drive().Play(1450).Close().Wait(20).Resume(),
        "vatsim-make-plan" => Vatsim(),
        "vatsim-submit" => Submit(),
        "vatsim-submit-no-link" => Vatsim().ReadChanged(plan => plan.AsObject().Remove("prefile")).Net("feed-none", filings: "none"),
        "vatsim-file-checking" => Files().Wait(2).FilingLooked().Seen(7),
        "vatsim-file-working" => Files().Wait(2).FilingLooked().Wait(2).Net("feed-none", filings: "none").FilingLooked().Seen(7),
        "vatsim-file-pressed" => Files().Wait(2).FilingLooked().Wait(2).Net("feed-none", filings: "none").FilingLooked().FilingPressed().Seen(7),
        "vatsim-connect-countdown" => Connects().Clients(4),
        "vatsim-connect-sent" => Connects().Clients(12),
        "vatsim-filed" => Filed(),
        "vatsim-differs" => Filed("filed-other-level"),
        "vatsim-briefing" => Loaded(),
        "vatsim-briefing-no-atis" => Loaded("atis-none"),
        "vatsim-connect" => Loaded("atis-no-plain-runway"),
        "vatsim-connect-no-callsign" => Loaded(filed: Vatsim().ReadChanged(plan => plan["atc"]!.AsObject().Remove("callsign"))
            .Net("feed-none", filings: "none")).Net("feed-none", filings: null),
        "vatsim-connected" => Connected(),
        "vatsim-other-callsign" => Ready("connected-other-callsign"),
        "vatsim-ready" => Ready(),
        "vatsim-unknown" => Ready().Wait(90),
        "vatsim-taxi-out" => Airborne(300),
        "vatsim-taxi-out-connect" => Loaded().On(300).Net("feed-filed"),
        "vatsim-climb-low-connect" => Loaded().On(500).Net("feed-filed"),
        "vatsim-climb" => Airborne(900),
        "vatsim-cruise" => Airborne(1450),
        "vatsim-away" => SteppedAway(),
        "vatsim-descent" => Airborne(2000),
        "vatsim-approach" => Airborne(2560),
        "vatsim-taxi-in" => Airborne(2700),
        "vatsim-on-stand" => Airborne(2500).Net("connected").On(2860).Net("connected"),
        "vatsim-disconnect" => Disconnecting(),
        "vatsim-debrief" => Disconnecting().Wait(15).Net("disconnected").Done(),
        "vamsys-book" => Vamsys(),
        "vamsys-book-offline" => Vamsys(false),
        "vamsys-jumpseat" => Vamsys(false, HeldArrival()),
        "vamsys-submit" => Vamsys().Read("vamsys.json").Net("feed-none", filings: "none"),
        "vamsys-refresh" => VamsysBooked(),
        "vamsys-aircraft-differs" => Vamsys(false).ReadChanged(plan => plan["params"]!["static_id"] = "vamsys-900001"),
        "vamsys-pegasus-start" => VamsysLoaded(),
        "vamsys-pegasus-amber" => VamsysLoaded().On(300),
        "vamsys-complete" => VamsysLoaded().Pegasus(TrackerSign.TrackingStarted).On(2860),
        "vamsys-window-working" => VamsysWindow().Window(BookingAt.Aircraft),
        "vamsys-window-opening" => VamsysWindow().Window(BookingAt.Opening).Seen(7),
        "vamsys-window-finding" => VamsysWindow().Window(BookingAt.Finding).Seen(7),
        "vamsys-window-form-opening" => VamsysWindow().Window(BookingAt.FormOpening).Seen(7),
        "vamsys-window-setting" => VamsysWindow().Window(BookingAt.Setting).Seen(7),
        "vamsys-window-checking" => VamsysWindow().Window(BookingAt.Checking).Seen(7),
        "vamsys-window-pressed" => VamsysWindow().Window(BookingAt.Pressed).Seen(7),
        "vamsys-window-stopped" => VamsysWindow().Window(BookingAt.SignedOut),
        "vamsys-window-booked" => VamsysWindow().BookedInWindow(),
        "pegasus-unproven" => Handled().Unproven().Handle(Looks.Empty),
        "pegasus-complete-countdown" => HandledStand().Handle(Looks.Completed),
        "pegasus-complete-pressed" => HandledStand().Handle(Looks.Completed, 12).Seen(2),
        "pegasus-submit-countdown" => HandledStand().Handle(Looks.Completed, 12).Handle(Looks.Summary),
        "pegasus-send" => HandledStand(false).Handle(Looks.Completed, 12).Handle(Looks.Summary),
        "pegasus-cant-tell" => HandledStand().Handle(Looks.Completed, 12).Handle(Looks.Summary, 60),
        "starting-tools" => Starting(),
        "starting-one-failed" => Starting().Answer(ProgramId.VPilot, StartResult.NeedsAdmin),
        "starting-ask" => Starting().Answer(ProgramId.VPilot, StartResult.NeedsAdmin).Look(ProgramId.Pegasus),
        "starting-held-booking" => new Drive(() => AirlineSetup).StartTheTools(Plans.Start(Tools.VamsysVatsim), held: true).LetGo(),
        "starting-held-filing" => new Drive(() => AirlineSetup).StartTheTools(Plans.Start(Tools.VamsysVatsim), held: true).Read("vamsys.json").LetGo(),
        "starting-held-skipped" => new Drive(() => AirlineSetup).StartTheTools(Plans.Start(Tools.SimBriefOffline), held: true).Skip(AskId.MakePlan).LetGo(),
        "starting-waits-sim" => WaitsForSim(),
        "starting-sim-not-ready" => WaitsForSim().After(900),
        "starting-sim-closed" => WaitsForSim().Gone(ProgramId.Msfs2024),
        // Closed for an update while the filing was still to be seen.
        "starting-held-after-restart" => new Drive(() => AirlineSetup).StartTheTools(Plans.Start(Tools.VamsysVatsim), held: true).Read("vamsys.json").LetGo().Back(),
        // Closed while MSFS was on its way; the PC was restarted too.
        "starting-stopped-halfway" => new Drive(() => AirlineSetup).StartTheTools(Plans.Start(Tools.VamsysVatsim))
            .Read("vamsys.json").Look().Look(ProgramId.ActiveSky).Back(),
        // All of it ran, the PC was restarted, and Active Sky is back.
        "starting-gone" => Starting().Look(ProgramId.VPilot).Look(ProgramId.Pegasus).Back(ProgramId.ActiveSky),
        // MSFS is the pilot's to start, and the others follow it.
        "starting-sim-admin" => new Drive(() => AirlineSetup).StartTheTools(Plans.Start(Tools.VamsysVatsim))
            .Read("vamsys.json").Look().Look(ProgramId.ActiveSky).Answer(ProgramId.Msfs2024, StartResult.NeedsAdmin).Look(),
        "starting-one-refused" => Starting().Answer(ProgramId.VPilot, StartResult.Refused).Look(ProgramId.Pegasus),
        // Active Sky never came, and then MSFS closed under what waits for it.
        "starting-failed-sim-closed" => new Drive(() => AirlineSetup with { Apps = [AnApp("rex-atmos-core", "REX Atmos Core")] })
            .StartTheTools(new("justFly", "XEXA", "XEXB")).Look().Answer(ProgramId.ActiveSky, StartResult.Refused)
            .After(30).Look(ProgramId.Msfs2024).Gone(ProgramId.Msfs2024),
        "starting-just-fly" => new Drive(() => AirlineSetup).StartTheTools(new("justFly", "XEXA", "XEXB")).Look(),
        "plan-make" => Offline(),
        "plan-make-values" => Offline().Play(10),
        "vatsim-make-plan-values" => Vatsim().Play(10),
        "plan-make-cant-tell" => new Drive(() => Plans.Setup).Using(ExampleCantTell()).StartOffline("").Play(10),
        "plan-picked" => Offline().Read("matching.json"),
        "plan-differs" => Offline().Read("differs.json"),
        "plan-load-ask" => Offline().Read("matching.json").Any2Gsx(0).Connect(),
        "plan-wrong-airport" => Planned().StandAt(-35.0, -22.0),
        "plan-status-current" => Planned().Play(10),
        "plan-status-other-flight" => Planned().Play(10).Read("made-again.json"),
        "plan-window-working" => MakesPlan().Making(new(MakingAt.Working)).Seen(7),
        "plan-window-pressed" => MakesPlan().PlanPressed().Seen(7),
        "plan-window-reading" => MakesPlan().PlanPressed().Making(new(MakingAt.Reading)).Seen(7),
        "plan-window-differs" => new Drive(() => Plans.Setup with { MakePlan = true }).StartOffline()
            .Making(new(MakingAt.Differs, "Reg", "X-EXMP", "X-EXMQ")),
        "plan-status-any2gsx-other" => Planned().Any2Gsx(900000009).Play(10),
        "start-signed-out" => new Drive(() => Plans.Setup with { MakePlan = true }).Sessions(new Dictionary<string, string> { [SessionSite.SimBrief] = "signedOut" }),
        "plan-sign-in" => new Drive(() => Plans.Setup with { MakePlan = true }).StartOffline().Making(new(MakingAt.SignedOut))
            .Sessions(new Dictionary<string, string> { [SessionSite.SimBrief] = "signedOut" }),
        "twin-found" => Offline().Read("matching.json").Twin("fr24", "found", number: "XX972", type: "XTWN", dayOfJan: 10, offKnown: true),
        "twin-earlier-day" => Offline().Read("matching.json").Twin("fr24", "found", number: "XX972", type: "XTWN", dayOfJan: 8, offKnown: true),
        "twin-none" => Offline().Read("matching.json").Twin("fr24", "none"),
        "twin-cant-tell" => Offline().Read("matching.json").Twin("fr24", "cantTell", why: "ceiling"),
        "twin-adsblol" => Offline().Read("matching.json").Twin("adsblol", "route", number: "XAMPLE1", attribution: "Data: adsb.lol (ODbL)"),
        "twin-taxi-out" => Flying(300).Twin("fr24", "found", number: "XX972", type: "XTWN", dayOfJan: 10, offKnown: true),
        "plan-loading" => Flying(60),
        "plan-ready" => Flying(115),
        "plan-taxi-out" => Flying(300),
        "plan-climb" => Flying(900),
        "plan-cruise" => Flying(1450),
        "plan-descent" => Flying(2000),
        "plan-approach" => Flying(2560),
        "plan-taxi-in" => Flying(2700),
        "plan-on-stand" => Flying(2860),
        _ => throw new ArgumentException(name),
    };

    [Fact]
    public void The_example_flight_loading_gives_fuel_cargo_and_passengers()
    {
        // GSX's refuel begins at 4500 kg and ends at 6500 kg; boarding runs from 45 s to 100 s with cargo read.
        using (var loading = Flying(60))
        {
            var view = loading.Snapshot.Flight!.Loading!;
            Assert.Equal(("running", "running"), (view.Refuel.State, view.Boarding.State));
            Assert.InRange(view.FuelNowKg!.Value, 4550, 6500);
            Assert.NotNull(view.FuelPlanKg);
            Assert.Equal((int?)40, view.CargoPercent);
            Assert.Equal(((int?)10, (int?)120), (view.Boarded, view.PaxPlanned));
        }
        using var loaded = Flying(115);
        var done = loaded.Snapshot.Flight!.Loading!;
        Assert.Equal(("done", "done"), (done.Refuel.State, done.Boarding.State));
        Assert.Equal(((int?)100, (int?)120), (done.CargoPercent, done.Boarded));
        // After the refuel the sim's figure is still the aircraft's own: the APU burns a little of it.
        Assert.InRange(done.FuelNowKg!.Value, 6490, 6500);
    }

    [Fact]
    public void The_connect_ask_closes_after_engine_start_when_the_pilot_connects()
    {
        using var drive = State("vatsim-taxi-out-connect").Wait(5).Net("connected");
        var flight = drive.Snapshot.Flight!;
        Assert.Equal("seen", flight.Asks.Single(a => a.Id == "connect").State);
        Assert.Equal(("online", "matches"), (flight.Network!.State, flight.Checks.Single(c => c.Id == "callsign").State));
    }

    [Theory]
    [InlineData("vatsim-taxi-out-connect", false)]
    [InlineData("vatsim-climb-low-connect", true)]
    public void The_connect_ask_is_current_after_engine_start_and_quiet_only_in_a_critical_phase(string name, bool quiet)
    {
        using var drive = State(name);
        var flight = drive.Snapshot.Flight!;
        Assert.True(flight.Active);
        Assert.Equal("current", flight.Asks.Single(a => a.Id == "connect").State);
        Assert.Equal(quiet, flight.Quiet);
    }

    [Theory]
    [InlineData("prepare", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("taxi-out", FlightStage.TaxiOut, FlightStatus.Open)]
    [InlineData("climb", FlightStage.Climb, FlightStatus.Open)]
    [InlineData("cruise", FlightStage.Cruise, FlightStatus.Open)]
    [InlineData("descent", FlightStage.Descent, FlightStatus.Open)]
    [InlineData("approach", FlightStage.Approach, FlightStatus.Open)]
    [InlineData("taxi-in", FlightStage.TaxiIn, FlightStatus.Open)]
    [InlineData("on-stand", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("closing-countdown", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("closing-left-open", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("app-changed", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("app-changed-start", null, null)]
    [InlineData("on-stand-sim-closed", null, FlightStatus.Completed)]
    [InlineData("sim-silent", FlightStage.Cruise, FlightStatus.Open)]
    [InlineData("sim-off", null, null)]
    [InlineData("start-empty", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("connected-no-sample", null, FlightStatus.Open)]
    [InlineData("climb-by-itself", FlightStage.Climb, FlightStatus.Open)]
    [InlineData("start-recent", null, null)]
    [InlineData("start-no-store", null, null)]
    [InlineData("started-sim-off", null, FlightStatus.Open)]
    [InlineData("ambiguous", null, FlightStatus.Open)]
    [InlineData("interrupted-sim-closed", null, FlightStatus.Interrupted)]
    [InlineData("interrupted-restart", null, FlightStatus.Interrupted)]
    [InlineData("resume-waiting", null, FlightStatus.Interrupted)]
    [InlineData("pegasus-unproven", null, FlightStatus.Open)]
    [InlineData("pegasus-complete-countdown", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("pegasus-complete-pressed", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("pegasus-submit-countdown", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("pegasus-send", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("pegasus-cant-tell", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("starting-tools", null, FlightStatus.Open)]
    [InlineData("starting-one-failed", null, FlightStatus.Open)]
    [InlineData("starting-ask", null, FlightStatus.Open)]
    [InlineData("starting-just-fly", null, FlightStatus.Open)]
    [InlineData("starting-held-booking", null, FlightStatus.Open)]
    [InlineData("starting-held-filing", null, FlightStatus.Open)]
    [InlineData("starting-held-skipped", null, FlightStatus.Open)]
    [InlineData("starting-waits-sim", null, FlightStatus.Open)]
    [InlineData("starting-sim-not-ready", null, FlightStatus.Open)]
    [InlineData("starting-sim-closed", null, FlightStatus.Open)]
    [InlineData("starting-held-after-restart", null, FlightStatus.Open)]
    [InlineData("starting-stopped-halfway", null, FlightStatus.Open)]
    [InlineData("starting-gone", null, FlightStatus.Open)]
    [InlineData("starting-sim-admin", null, FlightStatus.Open)]
    [InlineData("starting-one-refused", null, FlightStatus.Open)]
    [InlineData("starting-failed-sim-closed", null, FlightStatus.Open)]
    [InlineData("plan-make", null, FlightStatus.Open)]
    [InlineData("plan-make-values", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("plan-make-cant-tell", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-make-plan-values", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("plan-picked", null, FlightStatus.Open)]
    [InlineData("plan-differs", null, FlightStatus.Open)]
    [InlineData("plan-load-ask", null, FlightStatus.Open)]
    [InlineData("plan-wrong-airport", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("plan-status-current", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("plan-status-other-flight", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("plan-window-working", null, FlightStatus.Open)]
    [InlineData("plan-window-pressed", null, FlightStatus.Open)]
    [InlineData("plan-window-reading", null, FlightStatus.Open)]
    [InlineData("plan-window-differs", null, FlightStatus.Open)]
    [InlineData("plan-status-any2gsx-other", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("start-signed-out", null, null)]
    [InlineData("plan-sign-in", null, FlightStatus.Open)]
    [InlineData("twin-found", null, FlightStatus.Open)]
    [InlineData("twin-earlier-day", null, FlightStatus.Open)]
    [InlineData("twin-none", null, FlightStatus.Open)]
    [InlineData("twin-cant-tell", null, FlightStatus.Open)]
    [InlineData("twin-adsblol", null, FlightStatus.Open)]
    [InlineData("twin-taxi-out", FlightStage.TaxiOut, FlightStatus.Open)]
    [InlineData("plan-loading", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("plan-ready", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("plan-taxi-out", FlightStage.TaxiOut, FlightStatus.Open)]
    [InlineData("plan-climb", FlightStage.Climb, FlightStatus.Open)]
    [InlineData("plan-cruise", FlightStage.Cruise, FlightStatus.Open)]
    [InlineData("plan-descent", FlightStage.Descent, FlightStatus.Open)]
    [InlineData("plan-approach", FlightStage.Approach, FlightStatus.Open)]
    [InlineData("plan-taxi-in", FlightStage.TaxiIn, FlightStatus.Open)]
    [InlineData("plan-on-stand", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("vamsys-book", null, FlightStatus.Open)]
    [InlineData("vamsys-book-offline", null, FlightStatus.Open)]
    [InlineData("vamsys-jumpseat", null, FlightStatus.Open)]
    [InlineData("vamsys-submit", null, FlightStatus.Open)]
    [InlineData("vamsys-refresh", null, FlightStatus.Open)]
    [InlineData("vamsys-aircraft-differs", null, FlightStatus.Open)]
    [InlineData("vamsys-pegasus-start", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vamsys-pegasus-amber", FlightStage.TaxiOut, FlightStatus.Open)]
    [InlineData("vamsys-complete", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("vamsys-window-working", null, FlightStatus.Open)]
    [InlineData("vamsys-window-opening", null, FlightStatus.Open)]
    [InlineData("vamsys-window-finding", null, FlightStatus.Open)]
    [InlineData("vamsys-window-form-opening", null, FlightStatus.Open)]
    [InlineData("vamsys-window-setting", null, FlightStatus.Open)]
    [InlineData("vamsys-window-checking", null, FlightStatus.Open)]
    [InlineData("vamsys-window-pressed", null, FlightStatus.Open)]
    [InlineData("vamsys-window-stopped", null, FlightStatus.Open)]
    [InlineData("vamsys-window-booked", null, FlightStatus.Open)]
    [InlineData("vatsim-make-plan", null, FlightStatus.Open)]
    [InlineData("vatsim-submit", null, FlightStatus.Open)]
    [InlineData("vatsim-submit-no-link", null, FlightStatus.Open)]
    [InlineData("vatsim-file-checking", null, FlightStatus.Open)]
    [InlineData("vatsim-file-working", null, FlightStatus.Open)]
    [InlineData("vatsim-file-pressed", null, FlightStatus.Open)]
    [InlineData("vatsim-connect-countdown", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-connect-sent", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-filed", null, FlightStatus.Open)]
    [InlineData("vatsim-differs", null, FlightStatus.Open)]
    [InlineData("vatsim-briefing", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-briefing-no-atis", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-connect", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-connect-no-callsign", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-connected", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-other-callsign", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-ready", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-unknown", FlightStage.Prepare, FlightStatus.Open)]
    [InlineData("vatsim-taxi-out", FlightStage.TaxiOut, FlightStatus.Open)]
    [InlineData("vatsim-taxi-out-connect", FlightStage.TaxiOut, FlightStatus.Open)]
    [InlineData("vatsim-climb-low-connect", FlightStage.Climb, FlightStatus.Open)]
    [InlineData("vatsim-climb", FlightStage.Climb, FlightStatus.Open)]
    [InlineData("vatsim-cruise", FlightStage.Cruise, FlightStatus.Open)]
    [InlineData("vatsim-away", FlightStage.Cruise, FlightStatus.Open)]
    [InlineData("vatsim-descent", FlightStage.Descent, FlightStatus.Open)]
    [InlineData("vatsim-approach", FlightStage.Approach, FlightStatus.Open)]
    [InlineData("vatsim-taxi-in", FlightStage.TaxiIn, FlightStatus.Open)]
    [InlineData("vatsim-on-stand", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("vatsim-disconnect", FlightStage.OnStand, FlightStatus.Completed)]
    [InlineData("vatsim-debrief", FlightStage.OnStand, FlightStatus.Completed)]
    public void The_snapshot_matches_the_file(string name, FlightStage? stage, FlightStatus? status)
    {
        using var drive = State(name);
        var snapshot = drive.Snapshot;
        if (name != "interrupted-restart") Assert.Equal(stage, snapshot.Stage.Id);
        Assert.Equal(status, snapshot.Flight?.Status);

        var node = JsonSerializer.SerializeToNode(snapshot, Snapshot.Json)!;
        if (node["flight"] is JsonObject flight)
        {
            flight["id"] = "example";
            if (flight["staticId"] is not null) flight["staticId"] = "wp-example";
        }
        if (node["pegasus"] is JsonObject pegasus) pegasus["flightId"] = "example";
        // Recent flights made here have their own ids already; only a flight the session made has a random one.
        if (node["recent"] is JsonArray recent && name != "start-recent")
            foreach (var entry in recent) entry!["id"] = "example";
        Matches("snapshots", name, node);
    }

    internal static void Matches(string folder, string name, JsonNode node)
    {
        if (Environment.GetEnvironmentVariable("WAYPOINT_UPDATE_FIXTURES") == "1")
        {
            Directory.CreateDirectory(Source(folder));
            File.WriteAllText(Path.Combine(Source(folder), name + ".json"),
                node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).ReplaceLineEndings("\n") + "\n");
            return;
        }
        var file = Path.Combine(AppContext.BaseDirectory, "fixtures", folder, name + ".json");
        Assert.True(File.Exists(file), $"{name}.json is missing: run with WAYPOINT_UPDATE_FIXTURES=1.");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(file)), node),
            $"{name}.json differs from what the core sends now:\n{node.ToJsonString()}");
    }

    internal static string Source(string folder) => Path.Combine(Root(), "tests", "fixtures", folder);

    /// <summary>The repository, found from the test's own folder: a Release build writes no real path into the program.</summary>
    internal static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        return root.FullName;
    }
}

/// <summary>The debrief, the insights and what is told on the way, of the same flights: in a class of their own, so they run beside the snapshots.</summary>
public sealed class StageBriefTests
{
    [Theory]
    [InlineData("example")]
    [InlineData("cant-tell")]
    [InlineData("example-plan")]
    [InlineData("example-vatsim")]
    [InlineData("example-away")]
    [InlineData("scored")]
    [InlineData("first")]
    public void The_debrief_matches_the_file(string name)
    {
        // "cant-tell": a flight with no recorded samples and no times, so nothing but its start can be told.
        // "scored" and "first": the flight with a whole approach in it, after five flights and as the first one.
        using var drive = name == "example" ? Started().Play(2860)
            : name == "example-plan" ? Flying(2860)
            : name == "example-vatsim" ? State("vatsim-on-stand")
            : name == "example-away" ? WasAway()
            : name == "scored" ? new Drive(() => Plans.Setup).Using(Flown.Fixture(Approach)).StartOffline()
                .Read("older.json").Read("matching.json").Any2Gsx(0).Play(30).Any2Gsx(900000002).Play(2860, from: 31).History(5)
            : name == "first" ? new Drive().Using(Flown.Fixture(Approach)).Start().Play(2860)
            : new Drive(held: Held("bare", FlightStatus.Completed, 7, null, FlightStage.OnStand));
        // The flights before it are worked out, as the background has done by then.
        drive.Session.WorkOutBook();
        var (result, debrief) = drive.Session.Debrief(name == "cant-tell" ? "bare" : drive.Snapshot.Flight!.Id, Support.At(3000));
        Assert.Equal(CommandResult.Ok, result);
        var node = JsonSerializer.SerializeToNode(debrief, Snapshot.Json)!;
        node["id"] = "example";
        Matches("debriefs", name, node);
    }

    [Theory]
    [InlineData("none", null, 0)]
    [InlineData("one", "one", 1)]
    [InlineData("four", "full", 4)]
    [InlineData("full", "full", 41)]
    [InlineData("imported", null, 0, true)]
    [InlineData("full-imported", "full", 41, true)]
    public async Task The_insights_view_matches_the_file(string name, string? set, int lines, bool imported = false)
    {
        // The example logbook as `--logbook` writes it; "four" is its first four flights.
        using var folder = new TempFolder();
        var fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
        using var store = QuickStore.Open(folder.Db);
        if (set is not null)
        {
            Directory.CreateDirectory(Path.Combine(folder.Path, "logbook"));
            foreach (var file in new[] { "example-flight-approach.jsonl", "example-flight-steady.jsonl" })
                File.Copy(Path.Combine(fixtures, file), Path.Combine(folder.Path, file));
            File.Copy(Path.Combine(fixtures, "logbook", "plan.json"), Path.Combine(folder.Path, "logbook", "plan.json"));
            File.WriteAllLines(Path.Combine(folder.Path, "logbook", set + ".jsonl"),
                File.ReadLines(Path.Combine(fixtures, "logbook", set + ".jsonl")).Take(lines));
            ExampleLogbook.Seed(store, Path.Combine(folder.Path, "example-flight-approach.jsonl"), set, Support.Declared);
        }
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Replay, plugins: SimBriefPlugged.Quiet);
        if (imported)
        {
            // The "normal" invented history, as a bring-in stores it.
            var source = new WayPoint.Core.Network.FixtureNetwork(Path.Combine(fixtures, "vatsim"), TimeProvider.System);
            var read = await new WayPoint.Core.Network.HistoryReader(source.PastOf(Plugins.VatsimPlugged.Over(WayPoint.Core.Plugins.PluginOutside.Nothing.With("vatsim", source))), TimeProvider.System, new() { Pause = TimeSpan.Zero })
                .ReadAsync(new("9000001"), new HashSet<string>(), (_, _) => { }, CancellationToken.None);
            session.BringIn("VATSIM", read.Sessions, new(2026, 1, 10, 9, 0, 0, TimeSpan.Zero));
        }

        session.WorkOutBook();
        var (result, view) = session.Insights(new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);

        Assert.Equal(CommandResult.Ok, result);
        Assert.Equal(set is null ? 0 : Math.Min(lines, 40), view!.Flights);
        var sent = JsonSerializer.SerializeToNode(view, Snapshot.Json)!;
        Matches("insights", name, sent);
        // Which flights stand behind each of its numbers, by their place in it: the page presses every one of them (sets.test.ts).
        var places = view.Logbook.Select((r, i) => (r.Id, i)).ToDictionary(r => r.Id, r => r.i);
        Matches("insights-sets", name, new JsonObject(SetsIn(sent).Distinct().Order(StringComparer.Ordinal).Select(s =>
            KeyValuePair.Create<string, JsonNode?>(s, string.Join(' ', session.FlightsOf(FlightSet.Read(s)!, TimeZoneInfo.Utc).View!.Ids.Select(id => places[id]))))));
    }

    private static IEnumerable<string> SetsIn(JsonNode? node) => node switch
    {
        JsonArray list => list.SelectMany(SetsIn),
        JsonObject body => body.SelectMany(p => p.Key == "sets" && p.Value is JsonObject sets ? sets.Select(s => s.Value!.GetValue<string>()) : SetsIn(p.Value)),
        _ => [],
    };

    /// <summary>What a state shows, when nothing more is done with it.</summary>
    internal static Snapshot Seen(string name)
    {
        using var drive = State(name);
        return drive.Snapshot;
    }

    private static string[] BriefOf(string name)
    {
        using var drive = State(name);
        return Brief(drive);
    }

    private static string[] Brief(Drive drive) => drive.Snapshot.Flight!.Brief is not { } brief ? [] : [brief.Kind, .. brief.Lines.Select(l => $"{l.Before}{l.Strong}{l.Text}")];

    [Fact]
    public void Each_stage_has_its_brief_and_taxi_out_climb_and_cruise_have_none()
    {
        Assert.Equal(["flight", "arrival", "arrival", "summary"], new[] { "vatsim-ready", "vatsim-descent", "vatsim-approach", "vatsim-on-stand" }.Select(n => BriefOf(n)[0]));
        foreach (var none in new[] { "vatsim-taxi-out", "vatsim-climb", "vatsim-cruise", "vatsim-taxi-in", "taxi-out" }) Assert.Empty(BriefOf(none));
    }

    [Fact]
    public void What_the_briefing_told_of_is_answered_after_landing_also_after_a_restart()
    {
        using var drive = Airborne(1600).Restart().Resume();
        drive.On(2500).Net("connected");
        drive.On(2860);
        Assert.True(Brief(drive).Contains("No thunderstorms in the last ATIS. Light rain, gusts 22 kt."), string.Join(" | ", Brief(drive)));
        Assert.Equal("Recorded flight, plan, last ATIS", drive.Snapshot.Flight!.Brief!.Foot);
    }

    [Fact]
    public void Below_a_thousand_feet_the_arrival_brief_does_not_change_at_all()
    {
        using var drive = Airborne(2500).Net("connected");
        var before = Brief(drive);
        Assert.Contains(before, l => l.StartsWith("Runway 34", StringComparison.Ordinal));
        drive.On(2640).Net("connected", atis: null);
        Assert.Equal(FlightStage.Approach, drive.Snapshot.Stage.Id);
        Assert.Equal(before, Brief(drive));
    }

    [Fact]
    public void The_weather_to_come_is_asked_for_once_at_the_plan_and_once_at_the_top_of_descent()
    {
        using var drive = Vatsim();
        Assert.Null(drive.Session.RealWeatherRequest(At(0)));
        drive.Read("matching.json");
        Assert.Null(drive.Session.RealWeatherRequest(At(5000)));
        using var flown = Airborne(1900);
        var due = flown.Session.RealWeatherRequest(At(1900))!;
        Assert.True(due.AtDescent);
        Assert.Equal(["XEXB"], due.Airports);
        // Not read: tried again after five minutes, three times at most, and what was read before stays.
        var nothing = new RealWeatherRead(null, null, false, At(1900));
        flown.Session.ApplyRealWeather(due, nothing, At(1900));
        Assert.Null(flown.Session.RealWeatherRequest(At(2100)));
        flown.Session.ApplyRealWeather(flown.Session.RealWeatherRequest(At(2201))!, nothing, At(2201));
        flown.Session.ApplyRealWeather(flown.Session.RealWeatherRequest(At(2502))!, nothing, At(2502));
        Assert.Null(flown.Session.RealWeatherRequest(At(9000)));
        Assert.StartsWith("Thunderstorms at times", Brief(flown)[1]);
    }

    private sealed class Given(RealWeatherRead read) : IRealWeatherSource
    {
        public Task<RealWeatherRead> ReadAsync(IReadOnlyList<string> airports, CancellationToken ct) => Task.FromResult(read);
    }

    private static Drive Cruising(IRealWeatherSource weather) => new Drive(() => Plans.Setup) { Weather = weather }.StartOffline().Read("matching.json").Play(1450);

    private static AreaWarning Rough(DateTimeOffset until, double top = 30000) =>
        new("turbulence", 20000, top, At(0), until, [(-36, -23.2), (-36, -22.8), (-34, -22.8), (-34, -23.2)]);

    /// <summary>V11, risk 4.</summary>
    [Fact]
    public void A_warning_whose_time_is_over_is_not_shown()
    {
        using var drive = Cruising(new Given(new(null, [Rough(At(1460)), Rough(At(1500), 31000)], true, At(0))));
        (int, string, bool, bool) Told(int second)
        {
            var flight = drive.Session.Snapshot(At(second)).Flight!;
            return (flight.Sector!.Warnings.Count, flight.Sector.Read, flight.Sector.Warnings.All(w => w.Until > At(second)), flight.Warning is not null);
        }
        Assert.Equal((2, "whole", true, true), Told(1459));
        Assert.Equal((1, "whole", true, true), Told(1460));
        Assert.Equal((1, "whole", true, true), Told(1499));
        // Then nothing that was read holds any more: "none" would be a guess.
        Assert.Equal((0, "over", true, false), Told(1500));
    }

    [Fact]
    public void Those_read_are_over_is_said_of_the_warnings_on_the_stretch()
    {
        string Read(DateTimeOffset now, params AreaWarning[] warnings)
        {
            using var drive = Cruising(new Given(new(null, warnings, true, At(0))));
            var sector = drive.Session.Snapshot(now).Flight!.Sector!;
            return $"{sector.Warnings.Count} {sector.Read}";
        }
        // Another one, half a world away, holds on: it says nothing of this stretch.
        var far = Rough(At(90000)) with { Area = [(40, 100), (40, 110), (50, 110), (50, 100)] };
        Assert.Equal("1 whole", Read(At(1459), Rough(At(1460)), far));
        Assert.Equal("0 over", Read(At(1460), Rough(At(1460)), far));
        // None was on it: that far ones are over takes nothing from "none".
        Assert.Equal("0 whole", Read(At(1460), far));
        Assert.Equal("0 whole", Read(At(1460), far with { To = At(1400) }));
        // One that was over before it was read is not one that ended since.
        Assert.Equal("0 whole", Read(At(1460), Rough(At(-60)) with { From = At(-7200) }));
    }

    [Fact]
    public void A_warning_that_ends_after_midnight_stands_until_then()
    {
        var end = new DateTimeOffset(2026, 1, 11, 0, 30, 0, TimeSpan.Zero);
        using var drive = Cruising(new Given(new(null, [Rough(end)], true, At(0))));
        int Shown(DateTimeOffset now) => drive.Session.Snapshot(now).Flight!.Sector!.Warnings.Count;
        Assert.Equal([1, 1, 0], new[] { end.AddMinutes(-40), end.AddMinutes(-1), end }.Select(Shown));
    }

    [Fact]
    public void Only_warnings_read_in_whole_let_none_be_said_and_only_those_on_the_stretch_are_told()
    {
        string Read(RealWeatherRead read) { using var d = Cruising(new Given(read)); return d.Snapshot.Flight!.Sector!.Read; }
        Assert.Equal(["none", "whole", "part"], new[] { new RealWeatherRead(null, null, false, At(0)), new(null, [], true, At(0)), new(null, [], false, At(0)) }.Select(Read));
        // Storms lie on the way down: they belong to the next stretch.
        var sector = Seen("plan-cruise").Flight!.Sector!;
        Assert.Equal(("topOfDescent", "turbulence"), (sector.Gate, Assert.Single(sector.Warnings).Kind));
        Assert.Equal("topOfClimb", Seen("plan-climb").Flight!.Sector!.Gate);
        foreach (var other in new[] { "plan-taxi-out", "plan-descent", "cruise", "interrupted-restart" }) Assert.Null(Seen(other).Flight!.Sector);
    }

    private sealed class Broken : IRealWeatherSource
    {
        public int Asked;
        public Task<RealWeatherRead> ReadAsync(IReadOnlyList<string> airports, CancellationToken ct)
        {
            Asked++;
            return Task.FromResult(RealWeatherRead.Of(WayPoint.Core.Plugins.Contracts.Answer.Of(new WayPoint.Core.Plugins.Contracts.WeatherToCome([null!], [null!], true)), airports, At(0), At(0)));
        }
    }

    /// <summary>An answer with nothing in its lists is one that was not read: three tries, five minutes apart.</summary>
    [Fact]
    public void A_broken_answer_is_tried_as_often_as_none()
    {
        var weather = new Broken();
        using var drive = new Drive(() => Plans.Setup) { Weather = weather }.StartOffline().Read("matching.json");
        drive.Play(0);
        List<int> tries = [];
        for (var second = 15; second <= 1450; second += 15)
        {
            var before = weather.Asked;
            drive.On(second).Real();
            if (weather.Asked > before) tries.Add(second);
        }
        Assert.Equal(3, weather.Asked);
        Assert.All(tries.Zip(tries.Skip(1)), t => Assert.InRange(t.Second - t.First, 300, 315));
    }

    private sealed class Counted : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var what = request.RequestUri!.Segments[^1];
            Asked.Add(what);
            var file = Path.Combine(AppContext.BaseDirectory, "fixtures", "forecast", what == "taf" ? "taf.json" : "isigmet.json");
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(File.ReadAllText(file)) });
        }
    }

    /// <summary>V11, risk 2: three reads when the plan comes in and three at the top of descent, as before the sector's weather.</summary>
    [Fact]
    public void One_example_flight_asks_the_weather_service_six_times()
    {
        var server = new Counted();
        using var drive = new Drive(() => Plans.Setup) { Weather = new HttpRealWeather(new(server), "1.0.12", new ManualClock()) }.StartOffline().Read("matching.json");
        HashSet<FlightStage?> told = [];
        drive.Play(0);
        for (var second = 10; second <= 2860; second += 10)
        {
            var flight = drive.On(second).Real().Snapshot.Flight!;
            if (flight.Sector is { Winds.Count: > 0 }) told.Add(drive.Snapshot.Stage.Id);
        }
        Assert.Equal([FlightStage.Climb, FlightStage.Cruise], told.Order());
        Assert.Equal(["taf", "isigmet", "airsigmet", "taf", "isigmet", "airsigmet"], server.Asked);
        // And nothing else in the program asks it: the service is one plugin's, and one place reads.
        Assert.Equal("forecast", OutsideLimits.Sites.Of(new("https://aviationweather.gov/"))!.Plugin);
        var sources = Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains("obj", StringComparison.Ordinal) && !f.Contains("node_modules", StringComparison.Ordinal)).Select(File.ReadAllText).ToList();
        Assert.NotEmpty(sources);
        Assert.Equal(1, sources.Sum(s => s.Split(".RealWeatherRequest(").Length - 1));
    }
}
