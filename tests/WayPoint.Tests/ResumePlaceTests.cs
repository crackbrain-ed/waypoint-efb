using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>Resume takes up the flight only where the aircraft can be its own.</summary>
public sealed class ResumePlaceTests : IDisposable
{
    /// <summary>One NM along the parallel the flights are flown on.</summary>
    private const double Nm = 0.02035;
    private readonly TempFolder _folder = new();
    private Rig _rig;

    public ResumePlaceTests() => _rig = new(_folder);

    public void Dispose()
    {
        _rig.Dispose();
        _folder.Dispose();
    }

    private InterruptionView? Question => _rig.Now.Flight!.Interruption;
    private double LastLon => (_rig.T - 1) * 0.001 - 25;

    /// <summary>Parked, taxi, climb and cruise; the last reading is 20 NM from the stand.</summary>
    private string Cruise(int? began = null, double? fuel = null)
    {
        _rig.Connect(began).Parked().Taxi().Climb(90).Run(310, t => Air(7500, t) with { FuelKg = fuel });
        Assert.Equal(S.Cruise, _rig.Now.Stage.Id);
        return _rig.Id;
    }

    private Rig Restart(int seconds)
    {
        _rig.Session.Shutdown(At(_rig.T));
        var t = _rig.T + seconds;
        _rig.Dispose();
        return _rig = new(_folder) { T = t };
    }

    private Rig Flies(double lon, int seconds, double from = 7500) => _rig.Run(seconds, t => Air(from, t) with { Longitude = lon + (t % 1000) * 1e-6 });
    private CommandResult Resume() => _rig.Session.Resume(_rig.Id, At(_rig.T));

    [Theory]
    [InlineData(0, true, false)]
    [InlineData(0, true, true)]
    [InlineData(9.8, true, false)]
    [InlineData(9.8, true, true)]
    [InlineData(49.5, true, true)]
    [InlineData(50.7, false, false)]
    [InlineData(50.7, false, true)]
    [InlineData(300, false, false)]
    [InlineData(300, false, true)]
    public void After_MSFS_closed_only_an_aircraft_near_the_last_reading_goes_on_with_the_flight(double off, bool fits, bool pressedBefore)
    {
        var id = Cruise();
        var (last, lost) = (LastLon, At(_rig.T - 1));
        var rows = _rig.Store.LoadTrack(id).Count;
        _rig.Close().T += 3600;
        if (pressedBefore) Assert.Equal(CommandResult.Ok, Resume());
        _rig.Connect();
        Flies(last + off * Nm, 20);
        if (!pressedBefore)
        {
            Assert.Equal((!fits, fits), (Question!.ResumeWaits, Question.Elsewhere is null));
            Assert.Equal(CommandResult.Ok, Resume());
        }
        Assert.Equal(fits ? FlightStatus.Open : FlightStatus.Interrupted, _rig.Now.Flight!.Status);
        if (fits) return;

        Assert.Equal((true, new ElsewhereView(null, (int)Math.Round(off), true)), (Question!.ResumeWaiting, Question.Elsewhere));
        Assert.Equal(CommandResult.NotInterrupted, Resume());
        Flies(last + off * Nm, 30);
        Assert.Equal(FlightStatus.Interrupted, _rig.Now.Flight!.Status);
        // The last position is loaded: nothing more is to be pressed.
        _rig.Load();
        Flies(last, 5);
        var back = _rig.T - 5;
        Assert.Equal((id, FlightStatus.Open, S.Cruise), (_rig.Id, _rig.Now.Flight!.Status, _rig.Now.Flight.Stages[^1].Id));
        _rig.Session.Shutdown(At(_rig.T));
        var track = _rig.Store.LoadTrack(id);
        Assert.All(track.Skip(rows), r => Assert.InRange(r.Sample.Longitude!.Value, last - 0.01, last + 0.01));
        Assert.All(track, r => Assert.Equal(0, r.Segment));
        var gap = Assert.Single(_rig.Store.Load(id)!.Gaps);
        Assert.InRange((gap.From - lost).TotalSeconds, 0, 1);
        Assert.Equal(At(back), gap.To);
    }

    [Theory]
    [InlineData("the aircraft is low")]
    [InlineData("the aircraft is on the ground")]
    [InlineData("last seen on the approach")]
    public void On_the_approach_and_on_the_ground_the_place_must_be_near(string how)
    {
        if (how.EndsWith("approach", StringComparison.Ordinal)) Approach();
        else Cruise();
        var last = LastLon;
        _rig.Close().Connect().Run(20, t => how.EndsWith("ground", StringComparison.Ordinal) ? Ground(lon: last + 10.3 * Nm)
            : Air(7500, t, how.EndsWith("low", StringComparison.Ordinal) ? 2900 : 20000) with { Longitude = last + 10.3 * Nm + (t % 1000) * 1e-6 });
        Assert.NotNull(Question!.Elsewhere);
    }

    [Theory]
    [InlineData(1, 25, true)]
    [InlineData(1, 40, true, true)]
    [InlineData(1, 55, false)]
    [InlineData(60, 900, true)]
    [InlineData(60, 1050, false)]
    [InlineData(60, 900, false, false, true)]
    public void While_wayPoint_was_closed_the_aircraft_may_have_flown_on(int minutes, double off, bool fits, bool jumped = false, bool newSim = false)
    {
        var id = Cruise(0);
        var last = LastLon;
        Restart(minutes * 60).Connect(newSim ? _rig.T : 0);
        Flies(last + off * Nm, 5);
        Assert.Equal((fits, !fits), (Question!.Elsewhere is null, Question.ResumeWaits));
        if (!fits) return;
        Assert.Equal(CommandResult.Ok, Resume());
        _rig.Session.Shutdown(At(_rig.T));
        Assert.Equal(jumped, _rig.Store.Load(id)!.State.ReportMarks?.Interrupted == true);
    }

    [Theory]
    [InlineData(1500, false)]
    [InlineData(null, false)]
    [InlineData(20000, true)]
    public void Over_a_restart_only_a_flight_last_read_high_may_be_loaded_farther_off(int? height, bool fits)
    {
        Cruise(0);
        _rig.Run(1, t => Air(7500, t) with { HeightAboveGroundFt = height });
        var last = LastLon;
        Restart(60).Connect(_rig.T);
        Flies(last + 30 * Nm, 5);
        Assert.Equal((fits, !fits), (Question!.Elsewhere is null, Question.ResumeWaits));
    }

    private string Approach(int? began = null, double? fuel = null)
    {
        _rig.Connect(began).Parked().Taxi().Climb(60).Climb(60, 2600)
        .Run(60, t => Air(4600 - (t % 60) * 35, t, 2000) with { FuelKg = fuel }).Run(30, t => Air(2500 - (t % 30) * 20, t, 1500) with { FuelKg = fuel });
        Assert.Equal(S.Approach, _rig.Now.Stage.Id);
        return _rig.Id;
    }

    private DateTimeOffset? Held => Question!.HeldUntil;

    [Fact]
    public void Low_the_question_waits_until_the_runway_is_left_and_a_restart_says_nothing_of_a_silent_sim()
    {
        Approach();
        Restart(5);
        Assert.NotNull(Held);
        _rig.Connect();
        Assert.Equal((SimState.Off, true), (_rig.Now.Sim.State, Held is not null));
        _rig.Run(5, t => Air(1900, t, 900));
        Assert.Equal((SimState.Running, 0), (_rig.Now.Sim.State, WayPoint.Core.Lock.OpenAsks.Count(_rig.Now)));
        var until = Held;
        _rig.Run(5, t => Ground(15, true, lon: LastLon));
        Assert.Equal(until, Held);
        _rig.Run(15, t => Ground(15, true, lon: LastLon));
        Assert.Equal((null, 1), (Held, WayPoint.Core.Lock.OpenAsks.Count(_rig.Now)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(true, true)]
    public void Put_on_the_ground_from_the_air_the_question_waits_for_the_next_reading_and_at_the_flights_place_for_the_stand(bool near, bool high = false)
    {
        if (high) Cruise();
        else Approach();
        var lon = near ? LastLon : LastLon + 60 * Nm;
        _rig.Load();
        Assert.NotNull(Held);
        _rig.Run(5, _ => Ground(0, true, lon: lon));
        Assert.Equal(near, Held is not null);
        if (high)
        {
            Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(_rig.Id, At(_rig.T)));
            return;
        }
        _rig.Run(1, _ => Ground(lon: lon));
        Assert.Null(Held);
    }

    [Theory]
    [InlineData("it climbs above 10,000 ft")]
    [InlineData("it is level")]
    [InlineData("the limit")]
    [InlineData("the sim is silent")]
    [InlineData("the sim closes")]
    [InlineData("the sim never comes")]
    public void The_question_is_never_held_for_good_and_once_asked_it_stays(string how)
    {
        Approach();
        Restart(5);
        if (how == "the sim never comes")
        {
            _rig.Run(0, t => Ground());
            Assert.NotNull(Held);
            _rig.T += 125;
            Assert.Null(Held);
            return;
        }
        _rig.Connect().Run(5, t => Air(1900, t, 900));
        Assert.NotNull(Held);
        if (how.StartsWith("it ", StringComparison.Ordinal))
        {
            _rig.Run(120, t => Air(1900 + (t % 1000) * 15, t, 5000));
            Assert.NotNull(Held);
            if (how == "it is level")
            {
                _rig.Run(100, t => Air(19000, t, 6000));
                Assert.NotNull(Held);
            }
            // The approach was broken off: five more minutes.
            _rig.Run(300, t => Air(19000, t, how == "it is level" ? 6000 : 10100));
        }
        else if (how == "the limit")
        {
            var until = Held;
            Restart(600).Connect().Run(5, t => Air(1900, t, 900));
            Assert.Equal(until, Held);
            _rig.Run(1200, t => Air(1900 + t % 2, t, 900));
        }
        else if (how == "the sim is silent") _rig.T += 125;
        else _rig.Close();
        Assert.Null(Held);
        if (how == "the sim closes") _rig.Connect();
        _rig.Run(5, t => Air(1900, t, 900));
        Assert.Null(Held);
    }

    [Theory]
    [InlineData("cruise", 60, 0, true)]
    [InlineData("cruise", 60, 0, true, true)]
    [InlineData("cruise", 4, 0, false)]
    [InlineData("cruise", 60, 100, false)]
    [InlineData("cruise", 60, 0, false, false, true)]
    [InlineData("approach", 2, 0, true)]
    [InlineData("approach", 2, 100, false)]
    [InlineData("approach", 2, 0, false, false, true)]
    public void Back_at_the_departure_it_has_landed_only_where_it_can_have_flown_there(string from, int minutes, int fuelAdded, bool returned, bool pressedBefore = false, bool newSim = false)
    {
        var id = from == "approach" ? Approach(0, 5000) : Cruise(0, 5000);
        Restart(minutes * 60);
        if (pressedBefore) Assert.Equal(CommandResult.Ok, Resume());
        _rig.Connect(newSim ? _rig.T : 0).Run(5, _ => Ground() with { FuelKg = 5000 + fuelAdded });
        if (!pressedBefore) Assert.Equal(CommandResult.Ok, Resume());
        _rig.Run(20, _ => Ground() with { FuelKg = 5000 + fuelAdded });
        _rig.Session.Shutdown(At(_rig.T));
        Assert.Equal((id, returned ? FlightStatus.Completed : FlightStatus.Interrupted), (_rig.Id, _rig.Now.Flight!.Status));
        Assert.Equal(returned, _rig.Now.Flight.Stages.Any(s => s.Id == S.OnStand));
    }

    [Theory]
    [InlineData("said not to be on the ground")]
    [InlineData("read before MSFS runs, then loaded again")]
    [InlineData("read before MSFS runs, Resume pressed, then loaded again")]
    public void The_stand_is_not_the_flight_that_was_last_seen_close_to_it(string how)
    {
        _rig.Connect().Parked().Taxi().Climb(120);
        var (id, last) = (_rig.Id, LastLon);
        if (how.StartsWith("said", StringComparison.Ordinal))
        {
            _rig.Load().Run(3, _ => Ground() with { OnGround = false });
            Assert.Equal(CommandResult.Ok, Resume());
        }
        else
        {
            _rig.Close().Connect().Send(at => new SimRunning(at, false)).Parked(5);
            if (how.Contains("Resume", StringComparison.Ordinal)) Assert.Equal(CommandResult.Ok, Resume());
            _rig.Load().Send(at => new SimRunning(at, true));
        }
        _rig.Parked(10);
        Assert.Equal((FlightStatus.Interrupted, "last seen in the air"), (_rig.Now.Flight!.Status, Question!.Elsewhere?.SeenInAir == true ? "last seen in the air" : "at its place"));
        _rig.Load();
        Flies(last, 5);
        if (Question is not null) Assert.Equal(CommandResult.Ok, Resume());
        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
        Assert.DoesNotContain(_rig.Store.LoadTrack(id), r => r.At > At(140) && r.Sample.OnGround != false);
    }

    [Fact]
    public void Where_MSFS_holds_an_aircraft_it_loads_is_no_place_of_the_flight()
    {
        var id = Cruise();
        var last = LastLon;
        for (var i = 0; i < 2; i++) _rig.Close().Connect().Run(6, _ => Ground(lat: 0, lon: 90.0003));
        _rig.Run(5, _ => Ground(lat: -30));
        Assert.Equal(301, Question!.Elsewhere!.Nm);
        _rig.Load();
        Flies(last, 5);
        Assert.Equal(CommandResult.Ok, Resume());
        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
        Assert.All(_rig.Store.LoadTrack(id), r => Assert.Equal(-35, r.Sample.Latitude));
    }

    [Fact]
    public void What_the_flight_recorded_under_the_question_stays_its_own_over_a_restart()
    {
        var id = Cruise(0);
        _rig.Close().Connect(0).Level(60, 7500);
        var last = LastLon;
        Restart(12 * 3600);
        var rows = _rig.Store.LoadTrack(id).Count;
        _rig.Connect(_rig.T).Run(20, _ => Ground(lat: -30));
        Assert.NotNull(Question!.Elsewhere);
        _rig.Load();
        Flies(last, 5);
        Assert.Equal(CommandResult.Ok, Resume());
        _rig.Session.Shutdown(At(_rig.T));
        Assert.Equal((id, FlightStatus.Open, rows + 5), (_rig.Id, _rig.Now.Flight!.Status, _rig.Store.LoadTrack(id).Count));
        Assert.Empty(_rig.Store.LoadNewest("real", 5));
    }

    [Fact]
    public void Between_a_load_and_the_next_reading_Resume_waits()
    {
        Cruise();
        var last = LastLon;
        _rig.Close().Connect();
        Flies(last, 3);
        _rig.Load();
        Assert.True(Question!.ResumeWaits);
        Assert.Equal(CommandResult.Ok, Resume());
        _rig.Run(20, _ => Ground(lon: last + 20));
        Assert.Equal((FlightStatus.Interrupted, true), (_rig.Now.Flight!.Status, Question!.ResumeWaiting));
    }

    [Fact]
    public void Set_back_while_wayPoint_was_closed_and_flown_again_the_report_is_the_pilots()
    {
        _rig.Connect().Parked().Taxi().Climb(200);
        var (id, last) = (_rig.Id, LastLon);
        Restart(60);
        Assert.Equal(CommandResult.Ok, Resume());
        _rig.Connect().Parked(10);
        Assert.True(Question!.ResumeWaiting);
        // From the stand it flies through the last place, with no load and no jump.
        for (var lon = -25.0; lon < last; lon += 0.02) _rig.Run(8, t => Air(5000 + (t % 100), t) with { Longitude = lon + (t % 100) * 1e-4 });
        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
        _rig.Session.Shutdown(At(_rig.T));
        var state = _rig.Store.Load(id)!.State;
        Assert.Equal((true, false), (state.ReportMarks?.Interrupted, state.OnlyRestartHid));
    }

    [Fact]
    public void Another_flight_that_passes_the_last_place_under_the_question_stays_in_one_piece()
    {
        var id = Cruise();
        var from = _rig.T;
        _rig.Load().Parked().Run(10, t => Ground(10, true, lon: -25 + (t - from) * 1e-5)).Run(500, t => Air(5000 + (t % 100), t) with { Longitude = -25 + (t - from) * 0.001 });
        Assert.NotNull(Question!.Elsewhere);
        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(id, At(_rig.T)));
        Assert.NotEqual(id, _rig.Id);
        Assert.Equal(516, _rig.Store.LoadTrack(_rig.Id).Count);
    }

    [Theory]
    [InlineData("loaded again in the climb")]
    [InlineData("MSFS closed in the climb")]
    [InlineData("wayPoint closed in the climb")]
    [InlineData("MSFS closed on the approach")]
    public void Set_back_to_the_departure_is_no_return_and_the_question_stays(string how)
    {
        if (how.EndsWith("approach", StringComparison.Ordinal)) Approach();
        else _rig.Connect().Parked().Taxi().Climb(60);
        var id = _rig.Id;
        if (how.StartsWith("wayPoint", StringComparison.Ordinal)) Restart(60).Connect();
        else if (how.StartsWith("MSFS", StringComparison.Ordinal)) _rig.Close().Connect();
        else _rig.Load();
        _rig.Parked(60);

        Assert.True(Question!.Elsewhere is { SeenInAir: true });
        Assert.Equal(CommandResult.Ok, Resume());
        _rig.Parked(60);
        var flight = _rig.Now.Flight!;
        Assert.Equal((id, FlightStatus.Interrupted), (flight.Id, flight.Status));
        Assert.DoesNotContain(flight.Stages, s => s.Id is S.TaxiIn or S.OnStand);
        Assert.Null(_rig.Store.Load(id)!.State.End);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_question_stands_after_a_restart_however_long_it_was(bool pressed)
    {
        var id = Cruise();
        var last = LastLon;
        _rig.Close().Connect().Run(20, _ => Ground(lat: -30));
        if (pressed) Assert.Equal(CommandResult.Ok, Resume());
        Assert.Equal(301, Question!.Elsewhere!.Nm);

        Restart(12 * 3600).Connect().Run(20, _ => Ground(lat: -30));
        Assert.Equal((id, FlightStatus.Interrupted, false, true), (_rig.Id, _rig.Now.Flight!.Status, Question!.ResumeWaiting, Question.ResumeWaits));
        Assert.Equal(301, Question.Elsewhere!.Nm);

        _rig.Load();
        Flies(last, 5);
        Assert.Equal((null, false), (Question!.Elsewhere, Question.ResumeWaits));
        Assert.Equal(CommandResult.Ok, Resume());
        Assert.Equal(FlightStatus.Open, _rig.Now.Flight!.Status);
        Assert.All(_rig.Store.LoadTrack(id), r => Assert.Equal(-35, r.Sample.Latitude));
    }

    [Theory]
    [InlineData("before it")]
    [InlineData("while it is parked")]
    [InlineData("after it")]
    public void A_flight_flown_elsewhere_under_the_question_is_kept_apart_from_the_one_that_goes_on(string pressed)
    {
        var id = Cruise();
        var last = LastLon;
        if (pressed == "before it")
        {
            _rig.Close();
            Assert.Equal(CommandResult.Ok, Resume());
            _rig.Connect();
        }
        else _rig.Load();
        _rig.Run(6, _ => Ground(lat: 20, lon: 20)).Run(20, t => Ground(10, true, 20, 20 + (t % 100) * 1e-5));
        var lands = pressed == "while it is parked";
        if (lands) _rig.Run(60, t => Air(5000, t) with { Latitude = 20, Longitude = 20 + (t % 1000) * 1e-5 }).Run(10, _ => Ground(30, true, 20, 20));
        _rig.Run(20, _ => Ground(lat: 20, lon: 20));
        if (lands)
        {
            Assert.True(_rig.Now.Flight!.Interruption!.ResumeWaits);
            Assert.Equal(CommandResult.Ok, Resume());
            Assert.Equal((id, FlightStatus.Interrupted), (_rig.Id, _rig.Now.Flight!.Status));
        }
        _rig.Load();
        Flies(last, 5);
        if (pressed == "after it") Assert.Equal(CommandResult.Ok, Resume());
        Flies(last, 5);
        _rig.Session.Shutdown(At(_rig.T));

        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
        Assert.All(_rig.Store.LoadTrack(id), r => Assert.Equal(-35, r.Sample.Latitude));
        var other = _rig.Store.LoadNewest("real", 5).Single(f => f.Id != id);
        Assert.Equal(lands ? FlightStatus.Completed : FlightStatus.Incomplete, other.Status);
        Assert.All(_rig.Store.LoadTrack(other.Id), r => Assert.Equal(20, r.Sample.Latitude));
        Assert.Null(_rig.Store.Load(id)!.State.Elsewhere);
    }

    [Fact]
    public void The_aircraft_moves_on_under_the_question_and_MSFS_closes_again()
    {
        var id = Cruise();
        _rig.Close().Connect().Level(400, 7500);
        Assert.Null(Question!.Elsewhere);
        // 20 NM on: where it was then is the flight's last place.
        _rig.Close().Connect().Level(5, 7500);
        Assert.Null(Question!.Elsewhere);
        Assert.Equal(CommandResult.Ok, Resume());
        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
    }

    [Fact]
    public void In_the_menu_and_without_a_reading_Resume_waits()
    {
        Cruise();
        _rig.Load(mainMenu: true).Run(3, _ => Ground(lat: 0, lon: 90.0003));
        Assert.Equal((null, true), (Question!.Elsewhere, Question.ResumeWaits));
        Assert.Equal(CommandResult.Ok, Resume());
        Assert.True(Question!.ResumeWaiting);
    }
}
