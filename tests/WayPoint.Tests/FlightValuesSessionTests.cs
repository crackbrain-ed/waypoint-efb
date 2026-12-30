using WayPoint.Tests.Plugins;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class FlightValuesSessionTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private FlightStore _store;
    private FlightSession _session;
    private readonly SetupSettings _setup = Plans.Setup;
    private int _t;
    private static readonly StartRequest Offline = Plans.Start(Tools.SimBriefOffline);

    private static readonly SimSample First = Strings("X-EXMP", "XMP", "123");
    private static readonly SimSample Other = Strings("Y-OTHR", "ABC", "9");

    public FlightValuesSessionTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _session = New();
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private static SimSample Strings(string? id, string? airline, string? number, double speed = 0, bool engines = false) =>
        Ground(speed, engines, lon: -25 + (speed > 0 ? 0.0001 : 0)) with
        {
            AtcModel = "ATCCOM.AC_MODEL_XTWN.0.text", AtcType = "EXAMPLE", AtcId = id, AtcAirline = airline, AtcFlightNumber = number,
        };

    private FlightSession New() => new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: SimBriefPlugged.Quiet);

    private void Reopen()
    {
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _session = New();
    }

    private void Connect()
    {
        _session.Handle(new SimConnected(At(_t), "MSFS 2024"));
        _session.Handle(new SimRunning(At(_t), true));
    }

    private void Feed(SimSample sample, int seconds = 1)
    {
        for (var i = 0; i < seconds; i++, _t++)
        {
            _session.Handle(new SimSampled(At(_t), sample));
            _session.Tick(At(_t));
        }
    }

    /// <summary>Taxis with the strings given: the flight has moved.</summary>
    private void Move(SimSample? strings = null) => Feed((strings ?? First) with { GroundSpeedKt = 10, EnginesRunning = [true, true, null, null] }, 5);

    private FlightValues Values() => _session.Snapshot(At(_t)).Flight!.Values;
    private FlightView View() => _session.Snapshot(At(_t)).Flight!;

    private string StartPlanned(StartRequest? request = null)
    {
        Assert.Equal(CommandResult.Ok, _session.Start(request ?? Offline, At(_t)));
        return _session.FlightId!;
    }

    private void Cancel()
    {
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, At(_t)));
    }

    private KeptStart? Kept() => _session.Snapshot(At(_t)).Offer!.Kept;

    [Theory]
    [InlineData(-13, false)]
    [InlineData(-11, true)]
    [InlineData(23, true)]
    [InlineData(25, false)]
    public void A_departure_given_as_a_moment_is_taken_only_near_now(int hours, bool taken)
    {
        var at = At(_t).AddHours(hours);
        var result = _session.Start(Offline with { DepartureAt = at.ToString("O"), DepartureTime = "nonsense" }, At(_t));
        Assert.Equal(taken ? CommandResult.Ok : CommandResult.BadDeparture, result);
    }

    [Fact]
    public void Only_an_airline_flight_may_start_without_a_type()
    {
        var typed = Plans.Start(Tools.SimBriefOffline) with { AircraftType = null };
        Assert.Equal(CommandResult.BadType, _session.Start(typed, At(_t)));
    }

    [Fact]
    public void Cancel_keeps_what_was_typed_for_each_kind_of_scenario()
    {
        StartPlanned(Offline with { AircraftType = "XTWN", Callsign = "" });
        Cancel();
        Assert.Equal(new KeptStart(Tools.SimBriefOffline, "XEXA", "XEXB", "X-EXMP", "XTWN", null, "11:00"), Kept());

        StartPlanned(new(Tools.JustFly, "XEXA", null));
        Assert.Null(_session.Snapshot(At(_t)).Offer);
        Cancel();
        Assert.Equal(new KeptStart(Tools.JustFly, "XEXA", null, null, null, null, null), Kept());

        // The next accepted Start forgets them.
        StartPlanned();
        Cancel();
        StartFly();
        _session.Handle(new SimConnected(At(_t), "MSFS 2024"));
        Assert.Null(_session.Snapshot(At(_t)).Offer);
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("completed")]
    public void Only_the_plan_of_a_finished_flight_places_its_airports(string how)
    {
        var origin = Plans.Read("matching.json").Plan.Origin;
        var parked = First with { Latitude = origin.Lat, Longitude = origin.Lon };
        Connect();
        Feed(parked, 6);
        var id = StartPlanned();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(id));
        // Where the flight below lands.
        _session.PlanArrived(_session.PressedTicket(), read with { Plan = read.Plan with { Destination = read.Plan.Destination with { Lon = -24.92 } } }, At(_t));
        Assert.NotNull(View().Plan);
        if (how == "cancelled")
        {
            Cancel();
            Assert.Empty(_store.LoadAirports("real"));
            Assert.Null(_session.Snapshot(At(_t)).Offer!.From);
            return;
        }
        Feed(parked, 6);
        Move();
        var start = _t;
        for (var i = 0; i < 60; i++) Feed(Air(500 + (_t - start) * 35, _t));
        var lon = _t * 0.001 - 25;
        Feed(Ground(30, true, lon: lon), 10);
        Feed(Ground(0, false, lon: lon), 10);
        Assert.Equal(CommandResult.Ok, _session.Done(id, At(_t)));
        Feed(parked, 6);
        Assert.Equal(new SuggestedFrom("XEXA", "sim"), _session.Snapshot(At(_t)).Offer!.From);
    }

    [Fact]
    public void Cancel_gives_back_the_airports_typed_not_those_of_the_plan()
    {
        var id = StartPlanned();
        var ticket = _session.PressedTicket();
        _session.PlanArrived(ticket, Plans.Read("differs.json", SimBriefAddress.StaticId(id)), At(_t));
        var plan = View().Plan!;
        Assert.Equal(CommandResult.Ok, _session.UsePlanAirports(id, new ShownPlan(plan.RequestId, "XEXA", "XEXB"), At(_t)));
        Assert.Equal("XEXD", View().Start!.To);
        Cancel();
        Assert.Equal("XEXB", Kept()!.To);
    }

    [Fact]
    public void After_a_cancel_with_engines_running_Start_is_still_offered_and_the_next_flight_is_whole()
    {
        Connect();
        Feed(First, 6);
        StartPlanned();
        Feed(First with { EnginesRunning = [true, true, null, null] }, 6);
        Cancel();
        Feed(First with { EnginesRunning = [true, true, null, null] }, 6);
        var after = _session.Snapshot(At(_t));
        Assert.Null(after.Flight);
        Assert.NotNull(after.Offer!.Kept);

        StartPlanned();
        Assert.Equal((FlightStage.Prepare, true), (View().Stages.Single().Id, View().CanCancel));
        Feed(First with { EnginesRunning = [true, true, null, null] }, 2);
        Assert.True(View().CanCancel);
        Move();
        Move();
        Assert.Contains(View().Stages, s => s.Id == FlightStage.TaxiOut);
        Assert.NotNull(View().Figures.OffBlocksAt);
    }

    [Theory]
    [InlineData("moved")]
    [InlineData("silent")]
    [InlineData("replaced")]
    public void Prepare_is_not_carried_over_once_the_aircraft_may_have_left(string what)
    {
        Connect();
        Feed(First, 6);
        StartPlanned();
        Feed(First with { EnginesRunning = [true, true, null, null] }, 6);
        Cancel();
        var running = First with { EnginesRunning = [true, true, null, null] };
        if (what == "moved") Feed(running with { GroundSpeedKt = 3 });
        else if (what == "silent")
        {
            _t += 20;
            Feed(running);
        }
        else
        {
            _session.Handle(new SimFlightLoaded(At(_t), true, false));
            Feed(running);
        }
        StartPlanned();
        Assert.Empty(View().Stages);
    }

    [Fact]
    public void Kept_values_go_when_another_flight_becomes_active()
    {
        Connect();
        Feed(First, 6);
        StartPlanned();
        Cancel();
        Feed(First, 3);
        Assert.NotNull(Kept());
        Move();
        _session.Handle(new SimClosed(At(_t)));
        _session.EndAsIncomplete(_session.FlightId!, At(_t));
        Assert.Null(Kept());
    }

    /// <summary>A flight in the logbook: its registration, how it ended and what it recorded.</summary>
    private void Logged(string id, string? registration, int endedAt, FlightStatus status = FlightStatus.Completed,
        FlightStage? stage = FlightStage.TaxiOut, string source = "real", int flownInSegment = -1)
    {
        var state = new SavedState { Pick = registration is null ? null : new FlightPick(registration, "A320", null, At(0)) };
        if (flownInSegment >= 0) state.Flown.Add(new(flownInSegment, 0));
        _store.Save(new FlightBatch(
            new StoredFlight { Id = id, Status = status, Source = source, StartedAt = At(endedAt - 600), EndedAt = At(endedAt), Active = true, State = state },
            [], stage is null ? [] : [new StageRow(0, stage, At(endedAt - 500), StageBasis.Observed, At(endedAt - 500), 0)], []));
    }

    private (string Registration, string? Type, string Source)[] Offered() =>
        New().Snapshot(At(_t)).Offer!.Aircraft.Select(a => (a.Registration, a.AircraftType, a.Source)).ToArray();

    [Theory]
    [InlineData("completed", "X-NEW")]
    [InlineData("taxied", "X-NEW")]
    [InlineData("flown", "X-NEW")]
    [InlineData("enginesOnly", "X-OLD")]
    [InlineData("flownInALaterSegment", "X-OLD")]
    [InlineData("otherSource", "X-OLD")]
    [InlineData("unknownRegistration", null)]
    public void The_last_flown_is_the_newest_flight_that_moved_or_finished(string how, string? expected)
    {
        Logged("old", "X-OLD", -1000);
        switch (how)
        {
            case "completed": Logged("new", "X-NEW", -10, stage: null); break;
            case "taxied": Logged("new", "X-NEW", -10, FlightStatus.Incomplete); break;
            case "flown": Logged("new", "X-NEW", -10, FlightStatus.Incomplete, null, flownInSegment: 0); break;
            case "enginesOnly": Logged("new", "X-NEW", -10, FlightStatus.Incomplete, FlightStage.Prepare); break;
            case "flownInALaterSegment": Logged("new", "X-NEW", -10, FlightStatus.Incomplete, null, flownInSegment: 1); break;
            case "otherSource": Logged("new", "X-NEW", -10, source: "replay"); break;
            case "unknownRegistration": Logged("new", null, -10); break;
        }
        Assert.Equal(expected is null ? [] : [(expected, "A320", "last")], Offered());
    }

    [Fact]
    public void A_cancelled_flight_is_not_the_last_flown()
    {
        StartPlanned();
        Cancel();
        Assert.Empty(_session.Snapshot(At(_t)).Offer!.Aircraft);
    }

    /// <summary>A flight whose values can only come from the sim.</summary>
    private string StartFly() => StartPlanned(new(Tools.JustFly, "XEXA", null));

    [Fact]
    public void Values_appear_at_the_first_usable_sample()
    {
        Connect();
        StartFly();
        Assert.Equal("notRead", Values().Registration.Reason);
        Feed(First);
        var v = Values();
        Assert.Equal(("X-EXMP", ValueSource.Sim, "XTWN", "XMP123"), (v.Registration.Value, v.Registration.Source, v.AircraftType.Value, v.Callsign.Value));
        Assert.Equal(("XEXA", null), (v.Departure.Value, v.Destination.Value));
    }

    [Fact]
    public void An_aircraft_loaded_before_Start_counts_at_once()
    {
        Connect();
        Feed(First, 3);
        StartFly();
        Assert.Equal("X-EXMP", Values().Registration.Value);
    }

    /// <summary>For the cards in the sim: with or without a flight of wayPoint's.</summary>
    [Fact]
    public void An_aircraft_is_loaded_neither_in_the_main_menu_nor_while_the_sim_loads_a_flight()
    {
        bool Loaded() => _session.Snapshot(At(_t)).AircraftLoaded;
        Assert.False(Loaded());
        Connect();
        _session.Handle(new SimFlightLoaded(At(_t), true, false));
        Feed(First, 3);
        Assert.False(Loaded());
        _session.Handle(new SimFlightLoaded(At(_t), false, false));
        // Where the sim puts the aircraft while it loads.
        Feed(First with { Latitude = 0, Longitude = 90, GroundSpeedKt = 0 }, 3);
        Assert.False(Loaded());
        Feed(First, 3);
        Assert.True(Loaded());
        StartFly();
        Assert.True(Loaded());
        _session.Handle(new SimFlightLoaded(At(_t), true, false));
        Assert.False(Loaded());
    }

    [Fact]
    public void The_main_menu_gives_none()
    {
        Connect();
        StartFly();
        _session.Handle(new SimFlightLoaded(At(_t), true, false));
        Feed(First, 3);
        Assert.Equal("notRead", Values().Registration.Reason);
    }

    [Fact]
    public void A_load_before_moving_replaces_the_aircrafts_values_and_keeps_the_typed_ones()
    {
        Connect();
        Feed(First, 3);
        StartFly();
        _session.Handle(new SimFlightLoaded(At(_t), false, false));
        Assert.Equal(("notRead", "XEXA"), (Values().Registration.Reason, Values().Departure.Value));
        Feed(Other, 2);
        Assert.Equal("Y-OTHR", Values().Registration.Value);
        Assert.Equal("ABC9", Values().Callsign.Value);
    }

    [Fact]
    public void A_load_whose_first_sample_already_moves_fills_when_the_strings_come_a_second_later()
    {
        Connect();
        Feed(First, 3);
        StartFly();
        _session.Handle(new SimFlightLoaded(At(_t), false, false));
        Feed(Strings(null, null, null, 10, true) with { AtcModel = null, AtcType = null });
        Assert.True(View().Active);
        Assert.Equal("notRead", Values().Registration.Reason);
        Feed(Other with { GroundSpeedKt = 10, EnginesRunning = [true, true, null, null] });
        Assert.Equal("Y-OTHR", Values().Registration.Value);
    }

    [Fact]
    public void Text_one_second_late_fills_a_moved_flight_but_a_known_value_stays()
    {
        Connect();
        StartFly();
        Move(Strings(null, null, null) with { AtcModel = null });
        Assert.Equal("notRead", Values().AircraftType.Reason);
        Move(First);
        Assert.Equal("X-EXMP", Values().Registration.Value);
        Move(Other);
        Assert.Equal(("X-EXMP", "XMP123"), (Values().Registration.Value, Values().Callsign.Value));
    }

    [Fact]
    public void A_plan_picked_up_fills_the_gaps()
    {
        Connect();
        var id = StartPlanned(Plans.Start(Tools.SimBriefOffline, callsign: ""));
        Feed(Strings("", "Example Airways", null), 2);
        var ticket = _session.PressedTicket();
        _session.PlanArrived(ticket, Plans.Read("matching.json", SimBriefAddress.StaticId(id)), At(_t));
        var v = Values();
        // The pick gives type, registration and time; the plan fills what the pick and the sim can't tell.
        Assert.Equal(("X-EXMP", ValueSource.Pilot), (v.Registration.Value, v.Registration.Source));
        Assert.Equal(("XMP", "123", "XAMPLE1"), (v.Airline.Value, v.FlightNumber.Value, v.Callsign.Value));
        Assert.Equal(("2026-01-10T11:00:00Z", ValueSource.Pilot), (v.DepartureTime.Value, v.DepartureTime.Source));
        Assert.Equal(("XTWN", ValueSource.Pilot), (v.AircraftType.Value, v.AircraftType.Source));
    }

    [Fact]
    public void A_restart_and_a_Resume_give_the_same_set_and_another_aircraft_changes_nothing()
    {
        Connect();
        StartPlanned();
        Feed(First, 6);
        Move();
        var before = Values();
        _session.Shutdown(At(_t));
        Reopen();
        _t += 60;
        Assert.Equal(FlightStatus.Interrupted, View().Status);
        Assert.Equal(before, Values());

        Connect();
        Feed(Other with { GroundSpeedKt = 10, EnginesRunning = [true, true, null, null] }, 5);
        Assert.Equal(before, Values());
        Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, At(_t)));
        Assert.Equal(before, Values());
        Feed(Other with { GroundSpeedKt = 10, EnginesRunning = [true, true, null, null] }, 3);
        Assert.Equal(before, Values());
        Reopen();
        Assert.Equal(before, Values());
    }

    [Fact]
    public void A_completed_flight_keeps_its_set_when_another_aircraft_loads()
    {
        using var rig = new Rig();
        rig.Connect();
        Assert.Equal(CommandResult.Ok, rig.Session.Start(new(Tools.JustFly, "XEXA", null), At(rig.T)));
        SimSample With(SimSample s) => s with { AtcModel = First.AtcModel, AtcId = "X-EXMP", AtcAirline = "XMP", AtcFlightNumber = "123" };
        rig.Run(6, _ => With(Ground()));
        rig.Run(10, t => With(Ground(10, true, lon: -25 + t * 1e-5)));
        var start = rig.T;
        rig.Run(60, t => With(Air(500 + (t - start) * 35, t)));
        rig.Run(200, t => With(Air(7500, t)));
        var lon = rig.T * 0.001 - 25;
        rig.Land(lon);
        Assert.Equal(FlightStatus.Completed, rig.Now.Flight!.Status);
        var before = rig.Now.Flight.Values;
        Assert.Equal("X-EXMP", before.Registration.Value);
        var other = Ground(lon: lon) with { AtcId = "Y-OTHR", AtcAirline = "ABC", AtcFlightNumber = "9", AtcModel = First.AtcModel };
        rig.Run(3, _ => other);
        Assert.Equal(before, rig.Now.Flight!.Values);

        // Another aircraft loaded is another flight: the completed one's stored set is not touched.
        var id = rig.Id;
        rig.Load();
        rig.Run(3, _ => other);
        Assert.NotEqual(id, rig.Id);
        var stored = (string)rig.Query($"SELECT detector_state FROM flights WHERE id = '{id}'")[0][0]!;
        Assert.Contains("X-EXMP", stored);
        Assert.DoesNotContain("Y-OTHR", stored);
    }

    [Fact]
    public void An_older_row_without_a_set_loads_as_the_typed_airports()
    {
        Connect();
        StartPlanned();
        Feed(First, 6);
        Move();
        _session.Shutdown(At(_t));
        _store.Dispose();
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE flights SET detector_state = json_remove(detector_state, '$.Values')";
            command.ExecuteNonQuery();
        }
        _store = FlightStore.Open(_folder.Db);
        _session = New();
        var v = Values();
        Assert.Equal(("XEXA", "XEXB", "X-EXMP"), (v.Departure.Value, v.Destination.Value, v.Registration.Value));
    }

    [Fact]
    public void The_pick_stays_when_the_sim_loads_another_aircraft()
    {
        Connect();
        StartPlanned(Plans.Start(Tools.SimBriefOffline, callsign: ""));
        Feed(Other, 2);
        var v = Values();
        Assert.Equal(("X-EXMP", ValueSource.Pilot, "XTWN"), (v.Registration.Value, v.Registration.Source, v.AircraftType.Value));
        // The sim's airline and number belong to another aircraft: not used.
        Assert.Equal(("notUsable", "notUsable"), (v.Airline.Reason, v.FlightNumber.Reason));
        Feed(First, 2);
        v = Values();
        Assert.Equal(("XMP", "123", "XMP123", ValueSource.Sim), (v.Airline.Value, v.FlightNumber.Value, v.Callsign.Value, v.Callsign.Source));
        _session.Handle(new SimFlightLoaded(At(_t), false, false));
        Feed(Other, 2);
        Assert.Equal("X-EXMP", Values().Registration.Value);
    }

    [Fact]
    public void A_typed_callsign_is_not_mixed_with_the_sims()
    {
        Connect();
        Feed(First, 2);
        StartPlanned(Plans.Start(Tools.SimBriefOffline, callsign: "ABC77"));
        var v = Values();
        Assert.Equal(("ABC77", "ABC", "77"), (v.Callsign.Value, v.Airline.Value, v.FlightNumber.Value));
        Assert.Equal(ValueSource.Pilot, v.Airline.Source);
        Move();
        _session.Shutdown(At(_t));
        Reopen();
        Assert.Equal("ABC77", Values().Callsign.Value);
    }

    [Fact]
    public void A_callsign_of_another_shape_leaves_airline_and_number_out()
    {
        Connect();
        Feed(First, 2);
        StartPlanned(Plans.Start(Tools.SimBriefOffline, callsign: "N12AB"));
        var v = Values();
        Assert.Equal(("N12AB", "notUsable", "notUsable"), (v.Callsign.Value, v.Airline.Reason, v.FlightNumber.Reason));
    }

    [Theory]
    [InlineData("registration", null, CommandResult.BadRegistration)]
    [InlineData("registration", "-X", CommandResult.BadRegistration)]
    [InlineData("type", "", CommandResult.BadType)]
    [InlineData("type", "ABCDE", CommandResult.BadType)]
    [InlineData("callsign", "X", CommandResult.BadCallsign)]
    [InlineData("departure", null, CommandResult.BadDeparture)]
    [InlineData("departure", "1040", CommandResult.BadDeparture)]
    public void A_planned_Start_needs_aircraft_type_and_time(string field, string? value, CommandResult refusal)
    {
        var request = Plans.Start(Tools.SimBriefOffline);
        request = field switch
        {
            "registration" => request with { Registration = value }, "type" => request with { AircraftType = value },
            "callsign" => request with { Callsign = value }, _ => request with { DepartureTime = value },
        };
        Assert.Equal(refusal, _session.Start(request, At(_t)));
        Assert.Null(_session.Snapshot(At(_t)).Flight);
        Assert.Null(_session.TakeRemembered());
        Assert.Empty(_store.LoadRecent(5));
    }

    [Fact]
    public void Just_fly_stores_no_pick_and_remembers_nothing()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(new(Tools.JustFly, "XEXA", null) { Registration = "X-EXMP", AircraftType = "XTWN" }, At(_t)));
        Assert.Null(_store.Load(_session.FlightId!)!.State.Pick);
        Assert.Null(_session.TakeRemembered());
    }

    [Fact]
    public void A_planned_Start_gives_what_to_remember_once_and_the_offer_goes_while_open()
    {
        Assert.NotNull(_session.Snapshot(At(_t)).Offer);
        StartPlanned();
        Assert.Null(_session.Snapshot(At(_t)).Offer);
        var taken = _session.TakeRemembered()!;
        Assert.Equal(("X-EXMP", "XTWN", "XMP123"), (taken.Aircraft.Registration, taken.Aircraft.AircraftType, taken.Callsign));
        Assert.Null(_session.TakeRemembered());
    }

    [Fact]
    public void The_pick_survives_Resume()
    {
        Connect();
        StartPlanned();
        Feed(First, 6);
        Move();
        _session.Shutdown(At(_t));
        Reopen();
        _t += 60;
        Connect();
        Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, At(_t)));
        Assert.Equal("X-EXMP", _store.Load(_session.FlightId!)!.State.Pick!.Registration);
    }

    [Fact]
    public void A_load_after_Start_keeps_the_pick_in_the_stored_flight()
    {
        Connect();
        Feed(First, 3);
        var id = StartPlanned();
        _session.Handle(new SimFlightLoaded(At(_t), false, false));
        Assert.Equal("11:00", _store.Load(id)!.State.Pick!.DepartureTime.ToString("HH:mm"));
    }
}
