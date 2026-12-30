using System.Text.Json;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>How a flight ended and where, on invented airports.</summary>
public sealed class EndJudgeTests : IDisposable
{
    // The runway lies where the climb of the rig comes down again.
    private readonly Rig _rig = new(runways: RunwayDirectoryTests.Read("XEXB\t\t150\tASP\t09\t-35\t-24.93\t90\t\t27\t-35\t-24.9\t270\t"), directory: AirportDirectoryTests.Read(
        "# example\n# countries\nXA\tExampleland\n# airports\nXEXA\t\tA\tA\tXA\t-35\t-25\tM\nXEXB\t\tB\tB\tXA\t-35\t-24.9\tM\nXEXC\t\tC\tC\tXA\t-35.1\t-24.9\tM\n"));

    public void Dispose() => _rig.Dispose();

    /// <summary>From XEXA to XEXB, parked with these airports around.</summary>
    private static EndFacts At(params (string Code, double Nm)[] near) =>
        new(true, true, near, true, null, new("XEXA", (-35, -25)), new("XEXB", (-35, -21)), true, false, true);

    private static (EndKind, string?, bool) Told(FlightEnd? end) => end is null ? default : (end.Kind, end.Airport, end.Final);

    [Fact]
    public void The_right_airport_is_named_or_none()
    {
        // Two fields 6 NM apart, landed and parked at each.
        Assert.Equal((EndKind.Arrived, "XEXB", true), Told(EndJudge.Parked(At(("XEXB", 0.4), ("XEXC", 5.8)) with { LandedOn = "XEXB" })));
        Assert.Equal((EndKind.Arrived, "XEXB", true), Told(EndJudge.Parked(At(("XEXB", 0.4), ("XEXC", 5.8)))));
        Assert.Equal((EndKind.Diverted, "XEXC", false), Told(EndJudge.Parked(At(("XEXB", 5.8), ("XEXC", 0.4)) with { LandedOn = "XEXC" })));
        Assert.Equal((EndKind.Diverted, "XEXC", false), Told(EndJudge.Parked(At(("XEXB", 5.8), ("XEXC", 0.4)))));
        // A far stand with a small field nearer: the runway names the airport, and without one the nearer field is not taken for certain.
        var far = At(("XEXB", 2), ("XEXC", 1.2));
        Assert.Equal((EndKind.Arrived, "XEXB", false), Told(EndJudge.Parked(far with { LandedOn = "XEXB" })));
        Assert.Equal((EndKind.Diverted, "XEXC", false), Told(EndJudge.Parked(far with { LandedOn = "XEXC" })));
        Assert.Equal((EndKind.NotKnown, null, false), Told(EndJudge.Parked(far)));
        // Also where that field is much nearer. The departure of a short hop is no unknown field.
        var beside = At(("XEXB", 3), ("XEXC", 0.4));
        Assert.Equal((EndKind.NotKnown, null, false), Told(EndJudge.Parked(beside)));
        Assert.Equal((EndKind.NotKnown, null, true), Told(EndJudge.Parked(beside with { HasReport = false })));
        Assert.Equal((EndKind.Diverted, "XEXC", false), Told(EndJudge.Parked(beside with { LandedOn = "XEXC" })));
        Assert.Equal((EndKind.Returned, "XEXA", false), Told(EndJudge.Parked(At(("XEXB", 4.9), ("XEXA", 0.3)))));
        // A neighbour hardly nearer, or a little farther, takes nothing from a normal flight, nor does a runway the list gives to it.
        var close = At(("XEXB", 1), ("XEXC", 0.7));
        Assert.Equal((EndKind.Arrived, "XEXB", true), Told(EndJudge.Parked(close)));
        Assert.Equal((EndKind.Arrived, "XEXB", true), Told(EndJudge.Parked(close with { LandedOn = "XEXC" })));

        Assert.Equal((EndKind.Returned, "XEXA", false), Told(EndJudge.Parked(At(("XEXA", 0.3)))));
        Assert.Equal((EndKind.NotKnown, null, false), Told(EndJudge.Parked(At(("XEXA", 3), ("XEXB", 3)))));
        // A round trip has arrived.
        Assert.Equal((EndKind.Arrived, "XEXB", true), Told(EndJudge.Parked(At(("XEXB", 0.3)) with { From = new("XEXB", (-35, -21)) })));
        Assert.Equal((EndKind.EndedAt, "XEXC", true), Told(EndJudge.Parked(At(("XEXC", 0.3)) with { To = null, HasReport = false })));
        Assert.Equal((EndKind.AwayFromAirport, null, false), Told(EndJudge.Parked(At())));
        // Without a report only a destination that was missed leaves something open.
        var alone = At() with { HasReport = false };
        Assert.Equal((EndKind.AwayFromAirport, null, false), Told(EndJudge.Parked(alone)));
        Assert.Equal((EndKind.AwayFromAirport, null, true), Told(EndJudge.Parked(alone with { To = null })));
        Assert.Equal((EndKind.Diverted, "XEXC", true), Told(EndJudge.Parked(At(("XEXC", 0.3)) with { HasReport = false, LandedOn = "XEXC", To = new("XEXB", null) })));
        var unplaced = At(("XEXA", 0.3)) with { LandedOn = "XEXA", To = new("XEXB", null) };
        Assert.Equal((EndKind.Returned, "XEXA", true), Told(EndJudge.Parked(unplaced with { HasReport = false })));
        Assert.Equal((EndKind.Returned, "XEXA", false), Told(EndJudge.Parked(unplaced)));
        // No list, no position, or an airport of the flight that nobody can place: not known, and never a guess.
        Assert.Equal((EndKind.NotKnown, null, false), Told(EndJudge.Parked(At() with { Listed = false })));
        Assert.Equal((EndKind.NotKnown, null, false), Told(EndJudge.Parked(At() with { Near = null, Grounded = null })));
        Assert.Equal((EndKind.NotKnown, null, false), Told(EndJudge.Parked(At(("XEXC", 0.3)) with { To = new("XEXB", null) })));
    }

    [Fact]
    public void An_impossible_end_is_refused()
    {
        var there = At(("XEXB", 0.3)) with { LandedOn = "XEXB" };
        // No arrival, return or diversion without a take-off, and none in the air.
        Assert.Null(EndJudge.Parked(there with { TakeOffSeen = false }));
        Assert.Null(EndJudge.Parked(there with { Grounded = false }));
        // Not "not flown" where wayPoint did not watch.
        Assert.Null(EndJudge.Stopped(there with { TakeOffSeen = false, Watched = false }));
        Assert.Equal((EndKind.NotFlown, null, true), Told(EndJudge.Stopped(there with { TakeOffSeen = false })));
        Assert.Equal((EndKind.StoppedInFlight, null, true), Told(EndJudge.Stopped(there with { Grounded = false })));
        Assert.Equal((EndKind.StoppedAfterLanding, "XEXB", true), Told(EndJudge.Stopped(there)));
        Assert.Equal(SaidBy.Pilot, EndJudge.Stopped(there)!.KindBy);
        // An end says nothing of a flight that goes on.
        var end = EndJudge.Parked(there);
        Assert.Equal(EndKind.Open, EndJudge.Of(Stored(FlightStatus.Open, end), false));
        Assert.Equal(EndKind.Interrupted, EndJudge.Of(Stored(FlightStatus.Interrupted, end), false));
    }

    /// <summary>Every mix of place, runway and doubt: final with a report only as planned, and as planned only where it arrived.</summary>
    [Fact]
    public void An_end_with_a_report_is_final_only_where_the_flight_arrived_as_planned()
    {
        double?[] offs = [null, 0.2, 1, 1.3, 1.7, 2.4, 4.9, 5.1, 9];
        var asPlanned = 0;
        foreach (var a in offs)
        foreach (var b in offs)
        foreach (var c in offs)
        foreach (var on in new[] { null, "XEXA", "XEXB", "XEXC" })
        foreach (var doubted in new[] { false, true })
        {
            var f = At([.. new[] { ("XEXA", a), ("XEXB", b), ("XEXC", c) }.Where(n => n.Item2 is not null).Select(n => (n.Item1, n.Item2!.Value))]) with { LandedOn = on, Doubted = doubted };
            var end = EndJudge.Parked(f)!;
            Assert.Equal(EndJudge.AsPlanned(f), end.Final);
            if (end.Final) Assert.Equal((EndKind.Arrived, "XEXB", false, true), (end.Kind, end.Airport, doubted, b <= 5));
            if (end.Final) asPlanned++;
            var alone = EndJudge.Parked(f with { HasReport = false })!;
            Assert.Equal((end.Kind, end.Airport, EndJudge.StaysOpen(end)), (alone.Kind, alone.Airport, !alone.Final));
        }
        Assert.NotEqual(0, asPlanned);
    }

    private static StoredFlight Stored(FlightStatus status, FlightEnd? end = null) => new()
    {
        Id = status.ToString(), Source = "real", StartedAt = Support.At(0), EndedAt = status is FlightStatus.Completed or FlightStatus.Incomplete ? Support.At(9) : null, Status = status,
        State = new() { Detector = new() { AirborneSeen = true, Grounded = true, Latitude = -35, Longitude = -24 }, End = end },
    };

    [Fact]
    public void An_older_flight_keeps_its_meaning_and_its_bytes()
    {
        // As the file has it, and with nothing of a judged end in it.
        List<object?[]> Rows() => _rig.Query("SELECT id, status, ended_at, last_saved_at, detector_state FROM flights WHERE id IN ('Completed','Incomplete','Interrupted') ORDER BY id");
        foreach (var status in new[] { FlightStatus.Completed, FlightStatus.Incomplete, FlightStatus.Interrupted }) _rig.Store.Save(new(Stored(status), [], [], []));
        var before = Rows();
        Assert.All(before, r => Assert.DoesNotContain("\"End\"", (string)r[4]!));

        EndKind Of(FlightStatus status, bool elsewhere = false) => EndJudge.Of(_rig.Store.Load(status.ToString())!, elsewhere);
        Assert.Equal((EndKind.Arrived, EndKind.EndedElsewhere), (Of(FlightStatus.Completed), Of(FlightStatus.Completed, elsewhere: true)));
        Assert.Equal((EndKind.EndedIncomplete, EndKind.Interrupted), (Of(FlightStatus.Incomplete), Of(FlightStatus.Interrupted)));
        // Another flight, with its own end, writes nothing into them.
        _rig.Connect().Parked().Taxi().Climb().Land(Stand);
        Assert.Equal(EndKind.EndedAt, Newest!.Kind);
        Assert.Equal(before, Rows());

        // A kind that only a later version knows.
        var later = JsonSerializer.Deserialize<SavedState>("""{"End":{"Kind":99,"Final":true,"Airport":"XEXB","New":1}}""")!;
        Assert.Equal(EndKind.NotKnown, EndJudge.Of(Stored(FlightStatus.Completed, later.End), false));
    }

    private const double Stand = -24.91;
    private FlightEnd? Newest => _rig.Store.LoadNewest("real", 1).Single().State.End;

    [Theory]
    [InlineData("parked", EndKind.EndedAt, "XEXB", SaidBy.WayPoint)]
    [InlineData("MSFS closed on the taxi in", EndKind.EndedAt, "XEXB", SaidBy.WayPoint)]
    [InlineData("ended in the air", EndKind.StoppedInFlight, null, SaidBy.Pilot)]
    [InlineData("ended on the taxi in", EndKind.StoppedAfterLanding, "XEXB", SaidBy.Pilot)]
    public void A_flight_is_stored_with_its_end(string how, EndKind kind, string? airport, SaidBy by)
    {
        _rig.Connect().Parked().Taxi().Climb();
        var id = _rig.Id;
        if (how != "ended in the air") _rig.Run(10, _ => Ground(30, true, lon: Stand));
        if (how.StartsWith("ended", StringComparison.Ordinal)) Assert.Equal(CommandResult.Ok, _rig.Session.End(id, Support.At(_rig.T)));
        else if (how == "parked") _rig.Run(10, _ => Ground(lon: Stand));
        else _rig.Close();
        Assert.Equal(id, _rig.Store.LoadNewest("real", 1).Single().Id);
        Assert.Equal(new FlightEnd(kind, true, airport, by, by, airport is null ? null : SaidBy.WayPoint, null), Newest);
    }

    [Theory]
    [InlineData("taxis to the stand", EndKind.EndedAt, "XEXB", "XEXB")]
    [InlineData("flies on, seen, and parks at XEXC", EndKind.EndedAt, "XEXC", null)]
    [InlineData("flies on, hidden by a restart, and parks at XEXC", EndKind.EndedAt, "XEXC", null)]
    [InlineData("rolls on for 12 NM", EndKind.AwayFromAirport, null, null)]
    public void The_runway_counts_only_for_the_landing_that_ended_the_flight_and_near_its_airport(string then, EndKind kind, string? airport, string? landedOn)
    {
        var rig = _rig;
        rig.Connect().Parked().Taxi().Climb().Run(6, t => Ground(170, true, lon: -25 + t * 0.001));
        var (lat, lon) = (-35.0, -24.9);
        if (then.StartsWith("flies on", StringComparison.Ordinal)) lat = -35.1;
        if (then.Contains("seen")) rig.Run(1, t => Air(700, t, agl: 200));
        if (then.Contains("restart"))
        {
            var id = rig.Id;
            rig.Session.Shutdown(Support.At(rig.T));
            rig.T += 600;
            var again = new FlightSession(new FlightRecorder(rig.Store), new StageRules(), new SessionRules(), SimSourceKind.Real) { Directory = rig.Session.Directory, Runways = rig.Session.Runways };
            again.Handle(new SimConnected(Support.At(rig.T), "MSFS 2024"));
            again.Handle(new SimFlightLoaded(Support.At(rig.T), false, true));
            again.Handle(new SimRunning(Support.At(rig.T), true));
            Assert.Equal(CommandResult.Ok, again.Resume(id, Support.At(rig.T)));
            for (var i = 0; i < 15; i++, rig.T++)
            {
                again.Handle(new SimSampled(Support.At(rig.T), Ground(i < 3 ? 10 : 0, i < 3, lat, lon)));
                again.Tick(Support.At(rig.T));
            }
        }
        else
        {
            if (then.StartsWith("rolls", StringComparison.Ordinal)) rig.Run(60, _ => Ground(170, true, lon: lon += 0.0045));
            if (then.Contains("seen")) rig.T += 120;
            rig.Run(12, _ => Ground(lat: lat, lon: lon));
        }
        Assert.Equal((kind, airport, landedOn), (Newest!.Kind, Newest.Airport, Newest.LandedOn));
    }

    [Theory]
    [InlineData(false, EndKind.NotFlown)]
    [InlineData(true, null)]
    public void Not_flown_is_said_only_where_wayPoint_did_not_close_since_Dispatch(bool closed, EndKind? kind)
    {
        using var folder = new TempFolder();
        var rig = new Rig(folder);
        rig.Connect().Parked();
        Assert.Equal(CommandResult.Ok, rig.Session.Start(new("justFly", "XEXA", "XEXB"), Support.At(rig.T)));
        rig.Run(6, _ => Ground(engines: true));
        var id = rig.Id;
        if (closed)
        {
            rig.Session.Shutdown(Support.At(rig.T));
            var t = rig.T + 60;
            rig.Dispose();
            rig = new(folder) { T = t };
            rig.Connect().Run(1, _ => Ground(engines: true));
            Assert.Equal(CommandResult.Ok, rig.Session.Resume(id, Support.At(rig.T)));
            rig.Run(6, _ => Ground(engines: true));
        }
        Assert.Equal(CommandResult.Ok, rig.Session.End(id, Support.At(rig.T)));
        var ended = rig.Store.Load(id)!;
        rig.Dispose();
        Assert.False(ended.State.MovedUnseen);
        Assert.Equal(kind, ended.State.End?.Kind);
    }

    [Fact]
    public void Only_the_judge_makes_an_end_and_only_one_place_finishes_a_flight()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "WayPoint.Core"))) root = Path.GetDirectoryName(root)!;
        IEnumerable<string> With(string pattern) => Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), pattern))
            .Select(f => Path.GetFileName(f)).Order();
        Assert.Equal(["EndJudge.cs"], With(@"FlightEnd\??( \w+\([^)]*\))? =>? new\(|new [\w.]*FlightEnd\(|State\.End = new|new\((kind|EndKind\.\w+), (final|true|false)"));
        Assert.Equal(["FlightSession.End.cs"], With(@"\bFinish\([^;]*FlightStatus status"));
        // The example flights are written as an older version left them.
        Assert.Equal(["ExampleLogbook.cs", "HistoryFlights.cs"], With(@"(?<![=!<>?:])\bStatus\)? = \(?FlightStatus\.(Completed|Incomplete)|, flight\.EndedAt\) = \(FlightStatus\.(Completed|Incomplete)"));
    }

    private static readonly SetupSettings Airline = Plans.Setup with
    {
        Tools = Programs.All.ToDictionary(t => t, _ => true), Airline = Core.Setup.AirlineSite.Parse("airline.example"), HandleTracker = true,
    };

    private static Rig Booked(TempFolder folder) => new(folder, Airline, directory: AirportDirectoryTests.Read(
        "# example\n# countries\nXA\tExampleland\n# airports\nXEXA\t\tA\tA\tXA\t-35\t-25\tM\nXEXB\t\tB\tB\tXA\t-35\t-24.9\tM\nXEXC\t\tC\tC\tXA\t-35.1\t-24.9\tM\n"));

    /// <summary>From XEXA to XEXB, and landed at this latitude: -35 is XEXB, -35.1 XEXC.</summary>
    private static string Landed(Rig rig, double lat, string scenario = Tools.VamsysOffline, string? to = "XEXB")
    {
        rig.Connect().Parked();
        Assert.Equal(CommandResult.Ok, rig.Session.Start(Plans.Start(scenario) with { To = to }, Support.At(rig.T)));
        rig.Session.SkipAsk(rig.Id, AskId.LoadAtOrigin, Support.At(rig.T));
        rig.Taxi().Climb().Run(10, _ => Ground(30, true, lat, -24.9));
        return rig.Id;
    }
    private static Rig Stands(Rig rig, double lat, int seconds = 10) => rig.Run(seconds, _ => Ground(lat: lat, lon: -24.9));

    private const string Stays = "The flight stays open until you press End this flight under More. wayPoint sends, disconnects and closes nothing.";
    private const string StaysWithoutReport = "The flight stays open until you press End this flight under More. wayPoint disconnects and closes nothing.";

    [Theory]
    [InlineData("XEXB", -35, EndKind.Arrived, "XEXB")]
    [InlineData(null, -35.1, EndKind.EndedAt, "XEXC")]
    [InlineData("XEXD", -35.1, EndKind.NotKnown, null)]
    [InlineData(null, -35, EndKind.EndedAt, "XEXA", -25)]
    public void Without_an_airline_it_ends_by_itself_where_nothing_says_it_went_elsewhere(string? to, double lat, EndKind kind, string? airport, double lon = -24.9)
    {
        using var folder = new TempFolder();
        using var rig = Booked(folder);
        var id = Landed(rig, lat, Tools.JustFly, to);
        rig.Run(10, _ => Ground(lat: lat, lon: lon));
        var end = rig.Store.Load(id)!.State.End!;
        Assert.Equal((FlightStatus.Completed, kind, airport, true, false), (rig.Now.Flight!.Status, end.Kind, end.Airport, end.Final, rig.Session.EndWaits));
    }

    /// <summary>What the pilot did with it in the tracker while the flight stood open decides what is left to remember.</summary>
    [Theory]
    [InlineData("nothing", true, true, ReportIs.NotSent)]
    [InlineData("cancelled", true, false, ReportIs.None)]
    [InlineData("cancelled, and the log is not read", true, true, ReportIs.NotSent)]
    [InlineData("cancelled a moment ago", true, true, ReportIs.NotSent)]
    [InlineData("sent", true, false, ReportIs.Sent)]
    [InlineData("sent", false, true, ReportIs.MayBeSent)]
    [InlineData("sent, and the window is not read", true, false, ReportIs.MayBeSent)]
    [InlineData("cancelled, and tracked again", true, true, ReportIs.NotSent)]
    [InlineData("cancelled, and flown on", true, false, ReportIs.None)]
    public void The_report_of_a_flight_parked_elsewhere_follows_the_trackers_window(string what, bool seen, bool reminds, ReportIs value)
    {
        using var folder = new TempFolder();
        using var rig = Booked(folder);
        var id = Landed(rig, -35.1);
        void Looked(PegasusLook look, int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                Stands(rig, -35.1, 1);
                if (rig.Session.TrackerWants(Support.At(rig.T), TimeSpan.FromSeconds(rig.T)))
                    Assert.Null(rig.Session.TrackerTurn(Support.At(rig.T), TimeSpan.FromSeconds(rig.T), true, true, look.Told(), rig.Session.TrackerLogNow()));
            }
        }
        void Log(bool readable, params TrackerSign[] signs) => rig.Session.TrackerArrived(id, new(readable, signs), Support.At(rig.T));
        Log(true, TrackerSign.TrackingStarted, TrackerSign.Flying);
        var flight = Looks.Look(complete: ControlState.Enabled, cancels: 1, steps: 4, line: FlightMatch.Same);
        Looked(flight, 30);
        if (what.StartsWith("sent", StringComparison.Ordinal)) Log(true, TrackerSign.ReportSending);
        else if (what.EndsWith("not read", StringComparison.Ordinal)) Log(false);
        Looked(what == "nothing" || !seen ? flight : what == "sent" ? Looks.Empty : what.StartsWith("sent", StringComparison.Ordinal) ? new PegasusLook(WindowReach.CantRead) : Looks.Card(), what.EndsWith("ago", StringComparison.Ordinal) ? 15 : 60);
        if (what.EndsWith("tracked again", StringComparison.Ordinal)) Looked(flight, 30);
        if (what.EndsWith("flown on", StringComparison.Ordinal))
        {
            Assert.Equal(value, rig.Store.Load(id)!.State.Report!.Is);
            // Its report is still to come.
            rig.Run(30, _ => Ground(10, true, -35.1, -24.9));
            Assert.Null(rig.Store.Load(id)!.State.Report);
            return;
        }
        Assert.Equal(CommandResult.Ok, rig.Session.End(id, Support.At(rig.T)));
        Assert.Equal(value, rig.Store.Load(id)!.State.Report!.Is);
        // One that may be sent is to be looked at, not to be finished.
        Assert.Equal((reminds ? id : null, reminds && value == ReportIs.NotSent), (rig.Now.UnsentReportFlight, rig.Now.UnsentReportElsewhere));
    }

    [Theory]
    [InlineData(-35.1, -24.9, EndKind.Diverted, "XEXC", "Parked at XEXC, not XEXB. ")]
    [InlineData(-35, -25, EndKind.Returned, "XEXA", "Parked at XEXA, not XEXB. ")]
    [InlineData(-35, -24.63, EndKind.AwayFromAirport, null, "Parked away from any airport. ")]
    [InlineData(-35.1, -24.9, EndKind.Diverted, "XEXC", "Parked at XEXC, not XEXB. ", Tools.SimBriefOffline)]
    [InlineData(-35, -25, EndKind.Returned, "XEXA", "Parked at XEXA, not XEXB. ", Tools.JustFly)]
    [InlineData(-35, -24.63, EndKind.AwayFromAirport, null, "Parked away from any airport. ", Tools.JustFly)]
    public void Parked_elsewhere_the_flight_stays_open_until_the_pilot_ends_it(double lat, double lon, EndKind kind, string? airport, string says, string scenario = Tools.VamsysOffline)
    {
        using var folder = new TempFolder();
        using var rig = Booked(folder);
        var (id, reports) = (Landed(rig, lat, scenario), Tools.Airline(scenario));
        var at = -24.9;
        while (kind == EndKind.AwayFromAirport && at < lon) rig.Run(1, _ => Ground(170, true, lon: at += 0.0045));
        var parked = Support.At(rig.T);
        rig.Run(3700, _ => Ground(lat: lat, lon: lon));
        var flight = rig.Now.Flight!;
        Assert.Equal((id, FlightStatus.Open, says + (reports ? Stays : StaysWithoutReport)), (flight.Id, flight.Status, flight.StaysOpen));
        Assert.Equal((FlightStage.OnStand, false), (rig.Now.Stage.Id, flight.DisconnectsOnNext));
        Assert.Null(rig.Now.Closing);
        Assert.False(KeepAwakeRule.Wanted(rig.Now, true, Support.At(rig.T)));
        Assert.Equal(CommandResult.FlightOpen, rig.Session.Start(Plans.Start(Tools.VamsysOffline), Support.At(rig.T)));

        Assert.Null(rig.Session.TakeCompleted());

        Assert.Equal(CommandResult.Ok, rig.Session.End(id, Support.At(rig.T)));
        Assert.Equal((reports ? id : null, reports), (rig.Now.UnsentReportFlight, rig.Now.UnsentReportElsewhere));
        Assert.NotNull(rig.Session.TakeCompleted());
        Assert.NotEmpty(rig.Store.LoadMetrics(id));
        var stored = rig.Store.Load(id)!;
        Assert.Equal((FlightStatus.Completed, parked), (stored.Status, stored.EndedAt));
        Assert.Equal((kind, airport, true, SaidBy.WayPoint, SaidBy.Pilot), (stored.State.End!.Kind, stored.State.End.Airport, stored.State.End.Final, stored.State.End.KindBy, stored.State.End.FinalBy));
        Assert.Equal(CommandResult.Ok, rig.Session.Start(Plans.Start(Tools.VamsysOffline), Support.At(rig.T)));
    }

    [Theory]
    [InlineData("flies on to the destination", false)]
    [InlineData("flies on to the destination", true)]
    [InlineData("taxis to another stand", false)]
    [InlineData("flies on to the destination", false, Tools.JustFly)]
    [InlineData("flies on to the destination", true, Tools.SimBriefOffline)]
    public void From_there_the_same_flight_goes_on(string then, bool restarted, string scenario = Tools.VamsysOffline)
    {
        using var folder = new TempFolder();
        var rig = Booked(folder);
        var id = Landed(rig, -35.1, scenario);
        var landed = Support.At(rig.T - 10);
        Stands(rig, -35.1);
        if (restarted)
        {
            rig.Session.Shutdown(Support.At(rig.T));
            var t = rig.T + 600;
            rig.Dispose();
            rig = Booked(folder);
            rig.T = t;
            Stands(rig.Connect(), -35.1);
            Assert.Equal((id, FlightStatus.Open), (rig.Id, rig.Now.Flight!.Status));
        }
        rig.Run(15, _ => Ground(10, true, -35.1, -24.9));
        Assert.Equal((id, FlightStage.TaxiOut, null), (rig.Id, rig.Now.Stage.Id, rig.Now.Flight!.StaysOpen));
        var on = then.StartsWith("flies", StringComparison.Ordinal);
        var off = rig.T;
        if (on) rig.Run(60, t => Air(5000, 0) with { Latitude = -35.1 + (t - off) * 0.1 / 60, Longitude = -24.9 }).Run(10, _ => Ground(30, true, lon: -24.9));
        Stands(rig, on ? -35 : -35.1, 100);
        var stored = rig.Store.Load(id)!;
        rig.Dispose();
        Assert.Equal((on ? FlightStatus.Completed : FlightStatus.Open, on ? EndKind.Arrived : EndKind.Diverted), (stored.Status, stored.State.End!.Kind));
        Assert.Equal(new LandedBefore("XEXC", landed, FlownOn: on), stored.State.FirstLanding);
    }

    [Theory]
    [InlineData("another aircraft moves elsewhere", false)]
    [InlineData("another aircraft moves elsewhere", true)]
    [InlineData("another aircraft moves on the same stand", false)]
    [InlineData("another aircraft moves elsewhere", true, Tools.JustFly)]
    public void Flown_on_another_day_it_is_in_the_logbook_as_judged_and_the_new_flight_is_its_own(string then, bool restarted, string scenario = Tools.VamsysOffline)
    {
        using var folder = new TempFolder();
        var rig = Booked(folder);
        var (id, reports) = (Landed(rig, -35.1, scenario), Tools.Airline(scenario));
        Stands(rig, -35.1).Close();
        Assert.Equal(FlightStatus.Open, rig.Now.Flight!.Status);
        rig.T += 80000;
        if (restarted)
        {
            rig.Session.Shutdown(Support.At(rig.T));
            var t = rig.T;
            rig.Dispose();
            rig = Booked(folder);
            rig.T = t;
        }
        var (lat, lon) = then.EndsWith("same stand", StringComparison.Ordinal) ? (-35.1, -24.9) : (-35, -25);
        SimSample Other(double speed) => Ground(speed, speed > 0, lat, lon) with { AircraftTitle = "Example Propliner" };
        rig.Connect().Run(6, _ => Other(0));
        Assert.Equal((id, FlightStatus.Open), (rig.Id, rig.Now.Flight!.Status));
        rig.Run(10, _ => Other(10));
        var next = rig.Id;
        Assert.Equal((reports ? id : null, reports), (rig.Now.UnsentReportFlight, rig.Now.UnsentReportElsewhere));
        var stored = rig.Store.Load(id)!;
        rig.Dispose();
        Assert.NotEqual(id, next);
        Assert.Equal((FlightStatus.Completed, EndKind.Diverted, false), (stored.Status, stored.State.End!.Kind, stored.State.End.Final));
        Assert.DoesNotContain(stored.Stages, s => s.At > stored.EndedAt);
    }

    [Theory]
    [InlineData(-35, true, FlightStatus.Completed, EndKind.Arrived)]
    [InlineData(-35, false, FlightStatus.Completed, EndKind.Arrived)]
    [InlineData(-35.1, true, FlightStatus.Open, EndKind.Diverted)]
    [InlineData(-35.1, false, FlightStatus.Open, EndKind.Diverted)]
    public void MSFS_closed_after_the_landing_the_flight_is_judged_where_it_was_last_seen(double lat, bool parked, FlightStatus status, EndKind kind)
    {
        using var folder = new TempFolder();
        using var rig = Booked(folder);
        var id = Landed(rig, lat);
        if (parked) Stands(rig, lat, 1);
        rig.Close();
        var stored = rig.Store.Load(id)!;
        Assert.Equal((status, kind, !parked), (stored.Status, stored.State.End!.Kind, stored.State.ReportMarks?.Interrupted ?? false));
        Assert.Equal(parked, stored.Stages.Any(s => s.Stage == FlightStage.OnStand));
        Assert.Null(rig.Now.Flight!.Interruption);
        // One that stays open holds the programs until the pilot ended it. Here no report is asked about, and still rolling none is closed.
        Assert.Equal((status == FlightStatus.Open || !parked, status == FlightStatus.Open), (rig.Session.OffBlocksUnfinished(), rig.Session.EndWaits));
        Assert.Equal(CommandResult.Ok, status == FlightStatus.Open ? rig.Session.End(id, Support.At(rig.T)) : rig.Session.Done(id, Support.At(rig.T), without: true));
        Assert.Equal((status != FlightStatus.Open && !parked, false), (rig.Session.OffBlocksUnfinished(), rig.Session.EndWaits));
    }

    [Theory]
    [InlineData(-35, FlightStatus.Completed)]
    [InlineData(-35.1, FlightStatus.Open)]
    public void MSFS_closed_while_rolling_closes_no_program_after_a_flight_without_a_report(double lat, FlightStatus status)
    {
        using var folder = new TempFolder();
        using var rig = Booked(folder);
        var (id, stays) = (Landed(rig, lat, Tools.JustFly), status == FlightStatus.Open);
        rig.Close();
        Assert.Equal((status, true, stays), (rig.Now.Flight!.Status, rig.Session.OffBlocksUnfinished(), rig.Session.EndWaits));
        if (!stays) return;
        Assert.Equal(CommandResult.Ok, rig.Session.End(id, Support.At(rig.T)));
        Assert.Equal((false, false), (rig.Session.OffBlocksUnfinished(), rig.Session.EndWaits));
    }

    [Theory]
    [InlineData(-35, FlightStatus.Completed, EndKind.Arrived)]
    [InlineData(-35.1, FlightStatus.Open, EndKind.Diverted)]
    public void Parked_under_the_question_Resume_judges_it(double lat, FlightStatus status, EndKind kind)
    {
        using var folder = new TempFolder();
        var rig = Booked(folder);
        var id = Landed(rig, lat);
        rig.Session.Shutdown(Support.At(rig.T));
        var t = rig.T + 30;
        rig.Dispose();
        rig = Booked(folder);
        rig.T = t;
        Stands(rig.Connect(), lat);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(id, Support.At(rig.T)));
        var stored = rig.Store.Load(id)!;
        rig.Dispose();
        Assert.Equal((status, kind), (stored.Status, stored.State.End?.Kind));
    }

    [Fact]
    public void A_flight_split_off_or_ended_under_the_question_has_its_end_too()
    {
        using var folder = new TempFolder();
        var rig = Booked(folder);
        var id = Landed(rig, -35);
        // Its plan is its own: the next flight is not judged by it.
        var got = Plans.Read("vamsys.json", SimBriefAddress.StaticId(id));
        rig.Session.PlanArrived(rig.Session.PlanRead(id, ReadReason.MadeThePlan).Ticket!,
            got with { Plan = got.Plan with { Origin = got.Plan.Origin with { Icao = "XEXA", Lat = -35, Lon = -25 }, Destination = got.Plan.Destination with { Icao = "XEXB", Lat = -35, Lon = -24.9 } } }, Support.At(rig.T));
        Assert.NotNull(rig.Now.Flight!.Plan);
        rig.Climb().Load();
        // Another one, flown and parked at XEXC under the question, and a third on its way.
        rig.Parked().Taxi().Climb().Run(10, _ => Ground(30, true, -35.1, -24.9));
        Stands(rig, -35.1).Load().Run(6, _ => Ground(lat: -35, lon: -24.9)).Run(10, _ => Ground(10, true, -35, -24.9));
        var now = Support.At(rig.T);
        Assert.Equal(CommandResult.Ok, rig.Session.EndAsIncomplete(id, now));
        rig.Run(3, _ => Ground(10, true, -35, -24.9));
        var all = rig.Store.LoadNewest("real", 5);
        rig.Dispose();
        Assert.True(all.Count >= 2, string.Join(", ", all.Select(f => f.Status)));
        Assert.All(all.Where(f => f.Status is FlightStatus.Completed or FlightStatus.Incomplete), f => Assert.True(f.State.End is not null, $"{f.Id == id} {f.Status}"));
        Assert.Equal(EndKind.StoppedInFlight, all.Single(f => f.Id == id).State.End!.Kind);
        Assert.Contains(all, f => f.Id != id && f.State.End is { Kind: EndKind.EndedAt, Airport: "XEXC" });
    }
}
