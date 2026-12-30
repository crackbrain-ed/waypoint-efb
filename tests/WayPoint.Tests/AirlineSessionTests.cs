using WayPoint.Tests.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plans;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>An airline flight on a real store: Start, the jumpseat from the logbook, and the Pegasus log.</summary>
public sealed class AirlineSessionTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FlightStore _store;
    private readonly FlightSession _session;
    private SetupSettings _setup = Plans.Setup with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), Member = MemberId.Parse("9000001"),
    };

    public AirlineSessionTests()
    {
        _store = QuickStore.Open(_folder.Db);
        _session = new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: BuiltIns());
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private static StartRequest Airline(string scenario = Tools.VamsysOffline, string callsign = "XMP123") =>
        Plans.Start(scenario, callsign) with { };

    private FlightView Flight(int t = 10) => _session.Snapshot(At(t)).Flight!;

    /// <summary>A finished flight in the logbook, with the plan of <paramref name="file"/>, last seen at (lat, lon).</summary>
    private void Logbook(string id, FlightStatus status, double lat, double lon, bool plan = true, string source = "real", int endedAt = -100)
    {
        var flight = new StoredFlight
        {
            Id = id, Status = status, Source = source, StartedAt = At(endedAt - 600), EndedAt = At(endedAt), LastSavedAt = At(endedAt),
            State = new SavedState { Detector = new DetectorState { Latitude = lat, Longitude = lon, LastAt = At(endedAt), Stage = FlightStage.OnStand } },
            Start = new StartInfo(Tools.SimBriefOffline, "XEXC", "XEXB", At(endedAt - 600)),
        };
        _store.Save(new FlightBatch(flight, [], [], []));
        if (plan) _store.SavePlan(id, new PlanRecord("900000009", "wp-x", At(endedAt - 700), At(endedAt - 650), Plans.Text("matching.json", "vamsys-900001")));
    }

    private static (double Lat, double Lon) Xexb()
    {
        var p = Plans.Read("matching.json").Plan.Destination;
        return (p.Lat!.Value, p.Lon!.Value);
    }

    [Fact]
    public void An_airline_start_without_a_saved_site_is_refused_before_anything_else()
    {
        _setup = _setup with { Airline = null, AirlineSkipped = true };
        Assert.Equal(CommandResult.SetupNeeded, _session.Start(Airline(), At(1)));
        Assert.Null(_session.Snapshot(At(2)).Flight);
        Assert.Equal("skipped", _session.Snapshot(At(2)).Setup.Airline);
    }

    [Fact]
    public void The_site_opens_for_the_booking_page_and_the_filing_and_is_in_no_snapshot()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(Tools.VamsysVatsim), At(1)));
        var id = Flight().Id;
        Assert.Equal(("https://airline.example/", CommandResult.Ok), (_session.OpenPlanPage(id).Address!.AbsoluteUri, _session.OpenPlanPage(id).Result));
        _setup = _setup with { Airline = null };
        Assert.Equal((CommandResult.SetupNeeded, null), (_session.OpenPlanPage(id).Result, _session.OpenPlanPage(id).Address));
        _setup = _setup with { Airline = AirlineSite.Parse("airline.example") };
        Assert.DoesNotContain("airline.example", System.Text.Json.JsonSerializer.Serialize(_session.Snapshot(At(3)), Snapshot.Json));
    }

    [Fact]
    public void A_callsign_in_the_request_is_ignored_and_the_remembered_one_is_kept()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(callsign: "NOPE99"), At(1)));
        var remembered = _session.TakeRemembered()!;
        Assert.True(remembered.KeepCallsign);
        var before = new WayPoint.Core.Aircraft.AircraftMemory("ABC123", new Dictionary<string, string>(), new Dictionary<string, string>());
        Assert.Equal("ABC123", remembered.AddTo(before).Callsign);
        Assert.DoesNotContain("NOPE99", System.Text.Json.JsonSerializer.Serialize(_session.Snapshot(At(2)), Snapshot.Json));
        // Another scenario still replaces it.
        Assert.Equal("NEW777", (remembered with { KeepCallsign = false, Callsign = "NEW777" }).AddTo(before).Callsign);
    }

    [Fact]
    public void The_filing_of_an_airline_flight_opens_the_saved_site_only_while_its_ask_is_open()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(Tools.VamsysVatsim), At(1)));
        var id = Flight().Id;
        _session.PlanArrived(new ReadTicket(id, _session.Generation, ReadReason.Start, new ReadContext(true), _setup.Planner!),
            Plans.Read("vamsys.json"), At(2));
        Assert.Equal(("https://airline.example/", CommandResult.Ok), (_session.OpenFiling(id).Address!.AbsoluteUri, _session.OpenFiling(id).Result));
        Assert.Equal(CommandResult.NoFlight, _session.OpenFiling("other").Result);
        _setup = _setup with { Airline = null };
        Assert.Equal(CommandResult.SetupNeeded, _session.OpenFiling(id).Result);
        _setup = _setup with { Airline = AirlineSite.Parse("airline.example") };
        _session.SkipAsk(id, AskId.SubmitFiling, At(3));
        Assert.Equal(CommandResult.AskClosed, _session.OpenFiling(id).Result);
    }

    [Fact]
    public void A_cancelled_airline_flight_is_not_followed_and_not_in_the_logbook()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(1)));
        var id = Flight().Id;
        _session.PlanArrived(new ReadTicket(id, _session.Generation, ReadReason.Start, new ReadContext(true), _setup.Planner!),
            Plans.Read("vamsys.json"), At(2));
        _setup = _setup with { Tools = new Dictionary<string, bool>(_setup.Tools) { ["pegasus"] = true } };
        Assert.Equal(id, _session.TrackerWatch());
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(3)));
        Assert.Null(_session.TrackerWatch());
        Assert.Empty(_session.Snapshot(At(4)).Recent!);
    }

    /// <summary>A completed flight to <paramref name="to"/>, stopped at (lat, lon); with a plan when a raw one is given.</summary>
    private void Ended(string? to, (double Lat, double Lon)? stop, string? raw = null, string id = "end", int endedAt = -100,
        FlightStatus status = FlightStatus.Completed, bool emptyDetector = false)
    {
        var flight = new StoredFlight
        {
            Id = id, Status = status, Source = "real", StartedAt = At(endedAt - 600), EndedAt = At(endedAt),
            State = new SavedState
            {
                Detector = emptyDetector || stop is null ? new DetectorState() : new DetectorState { Latitude = stop.Value.Lat, Longitude = stop.Value.Lon },
            },
            Start = new StartInfo(Tools.JustFly, "XEXC", to, At(endedAt - 600)),
        };
        var samples = stop is null ? [] : new List<TrackRow> { new(0, At(endedAt - 1), false, 0, Ground(lat: stop.Value.Lat, lon: stop.Value.Lon)) };
        _store.Save(new FlightBatch(flight, samples, [], []));
        if (raw is not null) _store.SavePlan(id, new PlanRecord("9", "wp-x", At(endedAt - 700), At(endedAt - 650), raw));
    }

    private SuggestedFrom? Suggested() => _session.Snapshot(At(1)).Offer!.From;

    [Theory]
    [InlineData("atDestination", "XEXB")]
    [InlineData("diverted", "XEXA")]
    [InlineData("elsewhere", null)]
    [InlineData("nothingToCompare", "XEXD")]
    [InlineData("splitOff", "XEXB")]
    [InlineData("noPosition", null)]
    [InlineData("badPlanCode", null)]
    [InlineData("incompleteNewest", "XEXB")]
    public void The_arrival_of_the_last_completed_flight(string how, string? expected)
    {
        var plan = Plans.Text("matching.json");
        var parsed = Plans.Read("matching.json").Plan;
        var origin = (parsed.Origin.Lat!.Value, parsed.Origin.Lon!.Value);
        switch (how)
        {
            case "atDestination": Ended("XEXB", Xexb(), plan); break;
            case "diverted": Ended("XEXB", origin, plan); break;
            case "elsewhere": Ended("XEXB", (10, 10), plan); break;
            case "nothingToCompare": Ended("XEXD", (10, 10)); break;
            case "splitOff": Ended("XEXB", Xexb(), plan, emptyDetector: true); break;
            case "noPosition": Ended("XEXB", null, plan); break;
            case "badPlanCode": Ended(null, Xexb(), plan.Replace("\"XEXB\"", "\"XE1\"")); break;
            case "incompleteNewest":
                Ended("XEXB", Xexb(), plan);
                Ended("XEXD", (10, 10), id: "later", endedAt: -10, status: FlightStatus.Incomplete);
                break;
        }
        Assert.Equal(expected is null ? null : new SuggestedFrom(expected, "lastFlight"), Suggested());

        // The jumpseat keeps its own, stricter rule: only a stop at the plan's destination, by the flight's own detector.
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(2)));
        Assert.Equal(how is "atDestination" or "badPlanCode", Flight().Asks.Any(a => a.Id == "jumpseat"));
    }

    [Theory]
    [InlineData(Tools.SimBriefVatsim, "XMP123")]
    [InlineData(Tools.VamsysOffline, null)]
    [InlineData(Tools.VamsysVatsim, null)]
    public void Cancel_keeps_what_was_typed_for_an_online_or_airline_flight(string scenario, string? callsign)
    {
        var request = Airline(scenario);
        Assert.Equal(CommandResult.Ok, _session.Start(request, At(1)));
        Assert.Equal(CommandResult.Ok, _session.Cancel(Flight().Id, At(2)));
        var kept = _session.Snapshot(At(3)).Offer!.Kept!;
        Assert.Equal((scenario, request.From, request.To, request.Registration, request.AircraftType, callsign, request.DepartureTime),
            (kept.Scenario, kept.From, kept.To, kept.Registration, kept.AircraftType, kept.Callsign, kept.DepartureTime));
    }

    [Fact]
    public void Jumpseat_names_both_places()
    {
        var (lat, lon) = Xexb();
        Logbook("last", FlightStatus.Completed, lat, lon);
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(1)));
        var ask = Flight().Asks.Single(a => a.Id == "jumpseat");
        Assert.Equal("wayPoint last saw you arrive at XEXB. This flight starts at XEXA.", ask.Line);
    }

    [Theory]
    [InlineData("incomplete", true, 0, "real")]
    [InlineData("completed", false, 0, "real")]
    [InlineData("completed", true, 1, "real")]
    [InlineData("completed", true, 0, "replay")]
    public void No_jumpseat_when_the_location_is_not_known(string status, bool plan, int degreesAway, string source)
    {
        var (lat, lon) = Xexb();
        Logbook("last", Enum.Parse<FlightStatus>(status, true), lat + degreesAway, lon, plan, source);
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(1)));
        Assert.DoesNotContain(Flight().Asks, a => a.Id == "jumpseat");
    }

    [Fact]
    public void No_jumpseat_from_an_empty_logbook_or_from_an_older_flight_behind_a_newer_one()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(1)));
        Assert.DoesNotContain(Flight().Asks, a => a.Id == "jumpseat");
    }

    [Fact]
    public void An_older_flight_is_never_used_instead_of_the_newest()
    {
        var (lat, lon) = Xexb();
        Logbook("older", FlightStatus.Completed, lat, lon, endedAt: -5000);
        Logbook("newest", FlightStatus.Incomplete, lat, lon, endedAt: -100);
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(1)));
        Assert.DoesNotContain(Flight().Asks, a => a.Id == "jumpseat");
    }

    [Fact]
    public void Pegasus_is_watched_only_on_an_airline_flight_and_a_sign_survives_a_flight_load()
    {
        Assert.Null(_session.TrackerWatch());
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(1)));
        var id = Flight().Id;
        Assert.Equal(id, _session.TrackerWatch());
        _session.PlanArrived(new ReadTicket(id, _session.Generation, ReadReason.Start, new ReadContext(true), _setup.Planner!),
            Plans.Read("vamsys.json"), At(2));
        _session.SkipAsk(id, AskId.LoadAtOrigin, At(3));
        // The aircraft is loaded between the read and its arrival: the generation moves on, the sign still counts.
        _session.Handle(new SimConnected(At(4), "MSFS 2024"));
        _session.TrackerArrived("another", new TrackerRead(true, [TrackerSign.TrackingStarted]), At(5));
        Assert.NotEqual("seen", Flight().Asks.Single(a => a.Id == "startPegasus").State);
        var generation = _session.Generation;
        _session.Handle(new SimFlightLoaded(At(6), false, false));
        Assert.NotEqual(generation, _session.Generation);
        Assert.Equal(id, _session.TrackerWatch());
        // Read before the load, applied after it.
        _session.TrackerArrived(id, new TrackerRead(true, [TrackerSign.TrackingStarted]), At(7));
        Assert.Equal("seen", Flight().Asks.Single(a => a.Id == "startPegasus").State);
    }

    private static PlanAnswer.Got Older(string request = "900000001")
    {
        var raw = Plans.Text("matching.json", "vamsys-900001").Replace("2026-01-10T10:00:30Z", "2026-01-10T08:00:00Z").Replace("900000002", request);
        return new(SimBriefPlugged.Plan(raw), raw);
    }

    private ReadTicket Press(string id, ReadReason reason = ReadReason.MadeThePlan)
    {
        var (result, ticket) = _session.PlanRead(id, reason);
        Assert.Equal(CommandResult.Ok, result);
        return ticket!;
    }

    private bool Taken() => Flight(4000).Plan is not null;

    [Theory]
    [InlineData("900000009", false)]
    [InlineData("900000001", true)]
    public void A_plan_already_flown_in_the_logbook_is_not_taken(string request, bool taken)
    {
        var (lat, lon) = Xexb();
        Logbook("last", FlightStatus.Completed, lat, lon);
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(3600)));
        var id = Flight(3601).Id;
        _session.PlanArrived(Press(id), Older(request), At(3602));
        // A flown plan is not even offered.
        Assert.Equal(taken, Flight(3603).Asks.Single(a => a.Id == "makePlan").Offers is not null);
        _session.UseOffered(id, request, At(3603));
        Assert.Equal(taken, Taken());
    }

    [Theory]
    [InlineData("the press", false)]
    [InlineData("two presses", false)]
    [InlineData("the press, then Use this plan", true)]
    public void Only_Use_this_plan_takes_a_plan_older_than_Dispatch(string how, bool taken)
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(3600)));
        var id = Flight(3601).Id;
        _session.PlanArrived(Press(id), Older(), At(3602));
        if (how == "two presses") _session.PlanArrived(Press(id), Older(), At(3604));
        var ask = Flight(3605).Asks.Single(a => a.Id == "makePlan");
        Assert.Equal((true, "900000001"), (ask.Stalled, ask.Offers!.RequestId));
        if (taken)
        {
            Assert.NotEqual(CommandResult.Ok, _session.UseOffered(id, "900000007", At(3606)));
            Assert.Equal(CommandResult.Ok, _session.UseOffered(id, "900000001", At(3606)));
        }
        Assert.Equal(taken, Taken());
    }

    /// <summary>An airline Start at 3600, its booking taken with "I've booked", and then cancelled at 3610.</summary>
    private void BookThenCancel()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(3600)));
        var id = Flight(3601).Id;
        _session.PlanArrived(Press(id), Older(), At(3602));
        Assert.Equal(CommandResult.Ok, _session.UseOffered(id, "900000001", At(3603)));
        Assert.True(Taken());
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(3610)));
    }

    [Theory]
    [InlineData("as it is", false)]
    [InlineData("as it is", true)]
    [InlineData("after a restart", false)]
    [InlineData("after a restart", true)]
    public void A_cancelled_flights_plan_is_offered_to_the_next_one_and_taken_only_by_Use_this_plan(string how, bool books)
    {
        _setup = _setup with { BookForMe = books };
        BookThenCancel();
        var session = _session;
        Again();
        Assert.Equal(CommandResult.Ok, session.Start(Airline(), At(3700)));
        var next = session.FlightId!;
        foreach (var reason in new[] { ReadReason.Start, ReadReason.BookingSeen })
        {
            session.PlanArrived(new ReadTicket(next, session.Generation, reason, new ReadContext(), _setup.Planner!), Older(), At(3701));
            NotTaken();
        }
        for (var press = 0; press < 2; press++)
        {
            session.SaidBooked(next, () => { }, At(3702));
            session.PlanArrived(session.PlanRead(next, ReadReason.MadeThePlan).Ticket!, Older(), At(3702));
            var ask = NotTaken();
            Assert.Equal(("SimBrief has an older plan", "XEXA to XEXB, made 08:00Z, before you stopped Dispatch at 11:00Z. If it is your booking's, press Use this plan."), (ask.Title, ask.Line));
            Again();
        }
        session.PlanArrived(session.PlanRead(next, ReadReason.MadeThePlan).Ticket!, Older(), At(3704));
        Assert.Equal(CommandResult.Ok, session.UseOffered(next, "900000001", At(3705)));
        // Pressed twice it is taken once.
        Assert.NotEqual(CommandResult.Ok, session.UseOffered(next, "900000001", At(3705)));
        Again();
        session.PlanArrived(session.PlanRead(next, ReadReason.MadeThePlan).Ticket!, Older(), At(3707));
        Assert.Equal("900000001", session.Snapshot(At(3708)).Flight!.Plan!.RequestId);

        AskView NotTaken()
        {
            var flight = session.Snapshot(At(3703)).Flight!;
            var ask = flight.Asks!.Single(a => a.Id == "makePlan");
            Assert.Null(flight.Plan);
            Assert.Equal(("cancelled", "900000001"), (flight.PlanRead!.Latest!.Verdict, ask.Offers!.RequestId));
            return ask;
        }
        void Again()
        {
            if (how != "after a restart") return;
            session = new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: BuiltIns());
        }
    }

    [Fact]
    public void A_booking_from_before_the_cancel_and_one_made_after_it_are_offered_and_not_taken()
    {
        BookThenCancel();
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(3700)));
        var id = Flight(3701).Id;
        _session.PlanArrived(Press(id), Older("900000005"), At(3702));
        Assert.False(Taken());
        Assert.Equal("900000005", Flight(3702).Asks!.Single(a => a.Id == "makePlan").Offers!.RequestId);
        var raw = Plans.Text("matching.json", "vamsys-900001").Replace("2026-01-10T10:00:30Z", At(3650).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ")).Replace("900000002", "900000006");
        _session.PlanArrived(Press(id), new PlanAnswer.Got(SimBriefPlugged.Plan(raw), raw), At(3703));
        // Made after the cancel and before this Dispatch: offered, and taken by name.
        Assert.False(Taken());
        Assert.Equal(CommandResult.Ok, _session.UseOffered(id, "900000006", At(3704)));
        Assert.True(Taken());
    }

    [Fact]
    public void A_Start_is_refused_and_changes_nothing_when_the_cancelled_plans_cannot_be_read()
    {
        var store = new FailsOnce(_store) { FailCancelled = true };
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: BuiltIns());
        Assert.Equal(CommandResult.StoreUnavailable, session.Start(Airline(), At(1)));
        Assert.Null(session.Snapshot(At(2)).Flight);
        Assert.Equal(CommandResult.Ok, session.Start(Airline(), At(3)));
    }

    [Fact]
    public void A_late_plan_made_for_the_cancelled_flight_is_refused()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(Tools.SimBriefOffline), At(3600)));
        var cancelled = Flight(3601).Id;
        Assert.Equal(CommandResult.Ok, _session.Cancel(cancelled, At(3602)));
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(Tools.SimBriefOffline), At(3700)));
        var id = Flight(3701).Id;
        // Made after this Start, but with the id wayPoint gave the cancelled flight.
        var raw = Plans.Text("matching.json", SimBriefAddress.StaticId(cancelled))
            .Replace("2026-01-10T10:00:30Z", At(3750).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ"));
        _session.PlanArrived(_session.PlanRead(id, ReadReason.MadeThePlan).Ticket!, new PlanAnswer.Got(SimBriefPlugged.Plan(raw), raw), At(3760));
        Assert.Null(Flight(3761).Plan);
        Assert.Equal("cancelled", Flight(3761).PlanRead!.Latest!.Verdict);
    }

    [Fact]
    public void An_amber_Pegasus_ask_keeps_the_bar_before_the_asks_to_start_programs()
    {
        _session.ToolsFound(Support.Programs.All.ToDictionary(t => t, _ => true));
        string? id = null;
        foreach (var signal in Example().Signals())
        {
            if (signal.At > At(300)) break;
            _session.Handle(signal);
            if (signal is not SimSampled sampled) continue;
            _session.Tick(sampled.At);
            if (id is not null || sampled.At < At(2)) continue;
            Assert.Equal(CommandResult.Ok, _session.Start(Airline(), sampled.At));
            _session.BeginStarts(sampled.At, TimeSpan.FromSeconds(2));
            id = _session.FlightId!;
            _session.PlanArrived(Press(id), Plans.Read("vamsys.json"), sampled.At);
            Assert.Equal(CommandResult.Ok, _session.DoneAsk(id, AskId.TrackerRefresh, sampled.At));
            Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.LoadAtOrigin, sampled.At));
        }
        _session.TrackerArrived(id!, new TrackerRead(true, []), At(300));
        // Nothing can be told, so nothing is started, and the run ends with all of it missing.
        for (var t = 300; t < 600; t += 35)
        {
            var at = TimeSpan.FromSeconds(t);
            _session.StartStep(_session.StartLook(at).ToDictionary(x => x, _ => (bool?)null), new HashSet<string>(), at, at, At(300));
        }
        var asks = Flight(300).Asks;
        Assert.Equal("startPegasus", Assert.Single(asks, a => a.State == "current").Id);
        Assert.True(asks.Single(a => a.Id == "startPegasus").Amber);
        Assert.Equal("waiting", asks.Single(a => a.Id == "startRest").State);
    }

    /// <summary>
    /// The example flight fed to the session, with an airline Start after two seconds, its plan, and the load skipped.
    /// <paramref name="closeAt"/> closes the sim there; it then runs again.
    /// </summary>
    private string FlyExample(double? closeAt = null)
    {
        string? id = null;
        var closed = false;
        foreach (var signal in Example().Signals())
        {
            if (closeAt is { } at && !closed && signal.At >= At(at))
            {
                closed = true;
                _session.Handle(new SimClosed(signal.At));
                _session.Handle(new SimConnected(signal.At, "MSFS 2024"));
                _session.Handle(new SimRunning(signal.At, true));
            }
            _session.Handle(signal);
            if (signal is not SimSampled sampled) continue;
            _session.Tick(sampled.At);
            if (id is not null || sampled.At < At(2)) continue;
            Assert.Equal(CommandResult.Ok, _session.Start(Airline(), sampled.At));
            id = _session.FlightId!;
            _session.PlanArrived(Press(id), Plans.Read("vamsys.json"), sampled.At);
            Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.LoadAtOrigin, sampled.At));
        }
        return id!;
    }

    private string? AskState(string ask) => Flight(5000).Asks.SingleOrDefault(a => a.Id == ask)?.State;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_report_ask_is_answered_on_stand_until_Done(bool flightDone)
    {
        var id = FlyExample();
        Assert.Equal(FlightStatus.Completed, Flight(5000).Status);
        Assert.Equal("current", AskState("completePegasus"));
        Assert.Equal(id, _session.TrackerWatch());
        Assert.Equal(CommandResult.AskClosed, _session.DoneAsk(id, AskId.TrackerRefresh, At(5001)));
        if (flightDone) Assert.Equal(CommandResult.Ok, _session.Done(id, At(5002), without: true));
        Assert.Equal(flightDone ? CommandResult.AskClosed : CommandResult.Ok, _session.DoneAsk(id, AskId.TrackerComplete, At(5003)));
        if (flightDone) Assert.Null(_session.TrackerWatch());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Flying_on_tells_of_a_report_not_seen_as_sent_until_the_next_Start(bool sent)
    {
        var id = FlyExample();
        _session.TrackerArrived(id, new TrackerRead(true, sent ? [TrackerSign.ReportSending] : []), At(5001));
        (CommandResult Result, VPilotCommand? Command) On(string which) =>
            _session.FlyOn(which, true, At(5002), TimeSpan.Zero, new VPilotState.None());
        Assert.Equal((CommandResult.NotCompleted, null), On("other"));
        Assert.False(Flight(5002).Closed);
        Assert.Equal((CommandResult.Ok, null), On(id));
        var after = _session.Snapshot(At(5002));
        Assert.True(after.Flight!.Closed);
        // The log's line alone is no proof.
        Assert.Equal((after.Flight.Plan!.Callsign, sent), (after.UnsentReport, _store.Load(id)!.State.Report!.Is == ReportIs.MayBeSent));
        Assert.NotNull(after.Flight.Plan!.Callsign);
        // Nothing is booked, planned or started by the press, and From is where the flight ended.
        Assert.NotNull(after.Offer!.From);
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(5003)));
        Assert.Null(_session.Snapshot(At(5003)).UnsentReport);
    }

    [Fact]
    public void A_Resume_that_completes_the_flight_raises_the_report_ask()
    {
        var id = FlyExample(closeAt: 1500);
        Assert.Equal(FlightStatus.Interrupted, Flight(5000).Status);
        Assert.DoesNotContain(Flight(5000).Asks, a => a.Id == "completePegasus");
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(5001)));
        _session.Tick(At(5002));
        Assert.Equal(FlightStatus.Completed, Flight(5003).Status);
        Assert.Equal("current", AskState("completePegasus"));
    }

    [Fact]
    public void A_report_read_right_after_the_Resume_closes_the_ask_before_the_next_tracking_line_clears_it()
    {
        var id = FlyExample(closeAt: 1500);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(5001)));
        Assert.Equal(FlightStatus.Completed, Flight(5002).Status);
        // No Tick in between: the log's poll can come first.
        _session.TrackerArrived(id, new TrackerRead(true, [TrackerSign.ReportSending, TrackerSign.TrackingStarted]), At(5002));
        Assert.Equal("seen", AskState("completePegasus"));
    }

    [Theory]
    [InlineData(Tools.SimBriefOffline, true)]
    [InlineData(Tools.VamsysOffline, false)]
    public void Pegasus_is_not_watched_on_a_SimBrief_flight_or_with_Pegasus_unticked(string scenario, bool ticked)
    {
        _setup = _setup with { Tools = _setup.Tools.ToDictionary(t => t.Key, t => t.Key == "pegasus" ? ticked : t.Value) };
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(scenario), At(1)));
        Assert.Null(_session.TrackerWatch());
    }

    [Fact]
    public void Pegasus_is_not_watched_while_interrupted_or_while_the_rows_are_unread()
    {
        void Connect(FlightSession session, int t)
        {
            session.Handle(new SimConnected(At(t), "MSFS 2024"));
            session.Handle(new SimRunning(At(t), true));
        }
        void Run(FlightSession session, int from, int seconds)
        {
            for (var t = from; t < from + seconds; t++)
            {
                session.Handle(new SimSampled(At(t), Ground(engines: true)));
                session.Tick(At(t));
            }
        }
        Connect(_session, 0);
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(1)));
        var id = Flight().Id;
        Run(_session, 2, 5);
        _session.Handle(new SimClosed(At(8)));
        Assert.Equal(FlightStatus.Interrupted, Flight().Status);
        Assert.Null(_session.TrackerWatch());
        _session.Shutdown(At(9));

        var store = new FailsOnce(_store) { FailNetworkAlways = true };
        var again = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: BuiltIns());
        Assert.Equal(CommandResult.Ok, again.Resume(id, At(20)));
        Connect(again, 21);
        Run(again, 22, 5);
        Assert.Equal(FlightStatus.Open, again.Snapshot(At(27)).Flight!.Status);
        Assert.Null(again.TrackerWatch());
        store.FailNetworkAlways = false;
        Run(again, 100, 5);
        Assert.Equal(id, again.TrackerWatch());
    }

    [Fact]
    public void A_vamsys_flight_asks_without_an_id()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(1)));
        var id = Flight().Id;
        Assert.Equal(CommandResult.Ok, _session.OpenPlanPage(id).Result);
        Assert.Null(Press(id).StaticId);
    }

    [Fact]
    public void The_choice_page_opens_as_saved()
    {
        _setup = _setup with { Airline = AirlineSite.Parse("https://vamsys.io/select") };
        Assert.Equal(CommandResult.Ok, _session.Start(Airline(), At(1)));
        Assert.Equal("https://vamsys.io/select", _session.OpenPlanPage(Flight().Id).Address!.AbsoluteUri);
    }
}
