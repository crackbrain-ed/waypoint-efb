using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

public sealed class SessionTests : IDisposable
{
    private readonly Rig _rig = new();
    public void Dispose() => _rig.Dispose();

    private Rig Airborne() => _rig.Connect().Parked().Taxi().Climb();

    private void CompleteAFlight()
    {
        Airborne();
        _rig.Land(_rig.T * 0.001 - 25);
    }

    private SimSample OnStandSample => Ground(lon: _lon);
    private double _lon;

    private void CompleteHere()
    {
        Airborne();
        _lon = _rig.T * 0.001 - 25;
        _rig.Land(_lon);
        Assert.Equal(S.OnStand, _rig.Now.Stage.Id);
    }

    [Fact]
    public void Resume_never_shows_Prepare_on_a_flown_flight()
    {
        Airborne().Climb(60, 2600);
        var lon = _rig.T * 0.001 - 25;
        _rig.Close().Connect().Run(10, _ => Ground(lon: lon));
        Assert.Equal(S.Prepare, _rig.Now.Stage.Id);

        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));

        var flight = _rig.Now.Flight!;
        Assert.Equal((null, FlightStatus.Open), (_rig.Now.Stage.Id, flight.Status));
        Assert.Equal(1, _rig.Count("stage_changes WHERE stage = 'prepare'"));
        Assert.Equal((S.Prepare, false), (flight.Stages[0].Id, flight.Stages[0].Repeat));
        Assert.Single(flight.Stages, e => e.Id == S.Prepare);
    }

    /// <summary>Joined in level flight down low: airborne, but no stage can be named.</summary>
    private Rig LowLevel() => _rig.Run(30, t => Air(3000, t, 3000));

    private void AssertNoPrepare()
    {
        var flight = _rig.Now.Flight!;
        Assert.Equal((null, FlightStatus.Open), (_rig.Now.Stage.Id, flight.Status));
        Assert.Equal(0, _rig.Count($"stage_changes WHERE stage = 'prepare' AND flight_id = '{flight.Id}'"));
        Assert.DoesNotContain(flight.Stages, e => e.Id == S.Prepare);
        _rig.Parked(30);
        Assert.Null(_rig.Now.Stage.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_flight_that_flew_without_a_named_stage_gets_no_Prepare(bool waiting)
    {
        _rig.Connect();
        LowLevel();
        Assert.Null(_rig.Now.Stage.Id);
        _rig.Close();
        var id = _rig.Id;
        if (waiting) Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, At(_rig.T)));
        _rig.Connect().Parked(120);
        if (!waiting) Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, At(_rig.T)));

        AssertNoPrepare();
    }

    [Fact]
    public void A_flight_split_off_by_End_remembers_that_it_flew()
    {
        _rig.Connect().Parked().Taxi().Close().Connect();
        LowLevel().Close();
        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(_rig.Id, At(_rig.T)));
        _rig.Connect().Parked(120);
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));

        AssertNoPrepare();
    }

    [Fact]
    public void A_Prepare_from_before_take_off_stays()
    {
        _rig.Connect().Parked().Taxi().Close().Connect().Parked(10).Climb();
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
        Assert.Equal(2, _rig.Count("stage_changes WHERE stage = 'prepare'"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resume_during_taxi_in_completes_on_stand(bool waiting)
    {
        Airborne();
        var lon = _rig.T * 0.001 - 25;
        _rig.Run(10, _ => Ground(30, true, lon: lon));
        var landing = _rig.Now.Stage.Since;
        _rig.Load().Close();
        var id = _rig.Id;
        if (waiting) Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, At(_rig.T)));
        _rig.Connect().Run(5, _ => Ground(10, true, lon: lon));
        if (!waiting) Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, At(_rig.T)));

        Assert.Equal((S.TaxiIn, landing), (_rig.Now.Stage.Id, _rig.Now.Stage.Since));
        _rig.Run(20, _ => Ground(0, false, lon: lon));
        Assert.Equal(FlightStatus.Completed, _rig.Now.Flight!.Status);
    }

    [Fact]
    public void Resume_in_the_air_does_not_start_at_taxi_in()
    {
        Airborne();
        var lon = _rig.T * 0.001 - 25;
        _rig.Run(10, _ => Ground(30, true, lon: lon)).Load().Close().Connect().Run(3, t => Air(2000, t) with { Longitude = lon });
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
        Assert.NotEqual(S.TaxiIn, _rig.Now.Stage.Id);
    }

    [Fact]
    public void An_unreadable_position_is_not_the_main_menu()
    {
        _rig.Connect().Run(3, _ => Ground() with { Latitude = null });
        Assert.Equal((false, false), (_rig.Now.Sim.FlightLoaded, _rig.Now.Sim.MainMenu));
    }

    [Fact]
    public void No_sim_is_cant_tell()
    {
        _rig.Session.Tick(At(0));
        var s = _rig.Now;
        Assert.Equal((SimState.Off, null, "simOff", null), (s.Sim.State, s.Stage.Id, s.Stage.Reason, s.Flight));
        Assert.All(s.Values.Values, v => Assert.Equal((ValueState.Unavailable, "simOff"), (v.State, v.Reason)));
    }

    [Fact]
    public void Begins_at_prepare_and_completes_on_stand()
    {
        _rig.Connect().Parked();
        Assert.Equal(S.Prepare, _rig.Now.Stage.Id);
        _rig.Taxi().Climb();
        _rig.Land(_rig.T * 0.001 - 25);
        Assert.Equal(FlightStatus.Completed, _rig.Now.Flight!.Status);
        Assert.Equal(RecorderState.Idle, _rig.Now.Recorder.State);
    }

    [Theory]
    [InlineData("engine")]
    [InlineData("movement")]
    public void Stays_on_stand_until_an_engine_starts_or_it_moves(string what)
    {
        CompleteHere();
        var first = _rig.Id;
        _rig.Run(60, _ => OnStandSample);
        // Slew moves it, and is no next flight.
        _rig.Run(5, _ => Ground(what == "engine" ? 0 : 3, what == "engine", lon: _lon) with { Slew = true });
        Assert.Equal((first, S.OnStand), (_rig.Id, _rig.Now.Stage.Id));

        _rig.Run(1, _ => what == "engine" ? Ground(0, true, lon: _lon) : Ground(3, false, lon: _lon));
        Assert.NotEqual(first, _rig.Id);
        Assert.Equal(S.Prepare, _rig.Now.Stage.Id);

        _rig.Run(10, t => Ground(10, true, lon: _lon + t * 1e-6));
        Assert.Equal([S.Prepare, S.TaxiOut], _rig.Now.Flight!.Stages.Select(e => e.Id));
        // Already moving in its first reading, a flight has no known off blocks, with slew or without.
        Assert.Equal(what == "engine", _rig.Now.Flight.Stages[^1].At is not null);
    }

    [Fact]
    public void The_second_flight_goes_prepare_taxi_out_climb()
    {
        CompleteHere();
        _rig.Run(10, t => Ground(10, true, lon: _lon + t * 1e-6)).Run(30, t => Air(2000 + t * 5, t) with { Longitude = _lon + t * 1e-5 });
        Assert.Equal([S.Prepare, S.TaxiOut, S.Climb], _rig.Now.Flight!.Stages.Select(e => e.Id));
    }

    [Theory]
    [InlineData(new[] { 0, 0.6, 1.3, 2.1 })]
    [InlineData(new[] { 0, 1.5, 3 })]
    public void A_pushback_after_on_stand_starts_the_next_flight_at_prepare(double[] ramp)
    {
        CompleteHere();
        _rig.Run(5, _ => OnStandSample);
        foreach (var speed in ramp) _rig.Run(1, _ => Ground(speed, false, lon: _lon));
        _rig.Run(10, t => Ground(3, false, lon: _lon + t * 1e-7));
        Assert.Equal([S.Prepare, S.TaxiOut], _rig.Now.Flight!.Stages.Select(e => e.Id));
    }

    [Fact]
    public void Another_load_after_on_stand_begins_a_new_flight()
    {
        CompleteHere();
        var first = _rig.Id;
        _rig.Load().Run(5, _ => Ground(lon: 10));
        Assert.NotEqual(first, _rig.Id);
        Assert.Equal(S.Prepare, _rig.Now.Stage.Id);
    }

    [Theory]
    [InlineData("close")]
    [InlineData("reload")]
    public void An_unused_flight_is_discarded(string what)
    {
        _rig.Connect().Parked(30);
        var first = _rig.Id;
        _ = what == "close" ? _rig.Close() : _rig.Load();
        _rig.Connect().Parked(30);
        Assert.NotEqual(first, _rig.Id);
        Assert.Equal(1, _rig.Count("flights"));
        Assert.Equal(0, _rig.Count($"track_samples WHERE flight_id = '{first}'"));
    }

    [Theory]
    [InlineData("close", InterruptionCause.SimClosed)]
    [InlineData("load", InterruptionCause.FlightReplaced)]
    [InlineData("menu", InterruptionCause.FlightReplaced)]
    [InlineData("jump", InterruptionCause.FlightReplaced)]
    public void Active_flight_is_interrupted_not_discarded(string what, InterruptionCause cause)
    {
        Airborne();
        var id = _rig.Id;
        _ = what switch
        {
            "close" => _rig.Close(),
            "load" => _rig.Load(),
            "menu" => _rig.Load(mainMenu: true),
            _ => _rig.Run(1, _ => Ground(lat: 10, lon: 10)),
        };
        var flight = _rig.Now.Flight!;
        Assert.Equal((id, FlightStatus.Interrupted, cause), (flight.Id, flight.Status, flight.Interruption!.Cause));
        Assert.Equal(S.Climb, flight.Interruption.StageBefore);
        Assert.Equal(1, _rig.Count("flights WHERE status = 'interrupted'"));
    }

    [Fact]
    public void Silence_continues_the_same_flight_and_is_not_a_pause()
    {
        Airborne();
        var id = _rig.Id;
        _rig.T += 30;
        var silent = _rig.Now;
        Assert.Equal((SimState.NoData, ValueState.Stale), (silent.Sim.State, silent.Values["altitude"].State));
        Assert.Equal(RecorderState.Waiting, silent.Recorder.State);
        _rig.Climb(10, 3000);
        Assert.Equal((id, SimState.Running), (_rig.Id, _rig.Now.Sim.State));
        Assert.Equal(1, _rig.Count("events WHERE kind = 'silentTo'"));
        _rig.Pause(8);
        Assert.Equal((SimState.Paused, ValueState.Stale), (_rig.Now.Sim.State, _rig.Now.Values["altitude"].State));
    }

    [Fact]
    public void The_main_menu_never_starts_a_flight()
    {
        _rig.Send(at => new SimConnected(at, "MSFS")).Send(at => new SimFlightLoaded(at, true, true)).Parked(30);
        Assert.True(_rig.Now.Sim.MainMenu);
        Assert.Null(_rig.Now.Flight);
        Assert.Equal("noFlight", _rig.Now.Stage.Reason);
    }

    [Fact]
    public void Another_flight_loaded_before_the_answer_begins_after_End()
    {
        Airborne().Load();
        var old = _rig.Id;
        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(old, At(_rig.T)));
        _rig.Run(5, _ => Ground(lat: 20, lon: 20));
        Assert.NotEqual(old, _rig.Id);
    }

    [Fact]
    public void An_initial_load_in_mid_air_asks_nothing()
    {
        Airborne().Send(at => new SimFlightLoaded(at, false, true)).Climb(10, 2600);
        Assert.Equal(FlightStatus.Open, _rig.Now.Flight!.Status);
    }

    [Fact]
    public void End_keeps_a_different_flight()
    {
        Airborne();
        var old = _rig.Id;
        _rig.Load().Run(6, _ => Ground(lat: 20, lon: 20)).Run(10, t => Ground(10, true, 20, 20 + t * 1e-5));
        Assert.Equal(EndEffect.NewFlight, _rig.Now.Flight!.Interruption!.OnEnd);

        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(old, At(_rig.T)));

        var next = _rig.Now.Flight!;
        Assert.NotEqual(old, next.Id);
        Assert.Equal(FlightStatus.Open, next.Status);
        Assert.Equal([S.Prepare, S.TaxiOut], next.Stages.Select(e => e.Id));
        Assert.Equal(16, _rig.Count($"track_samples WHERE flight_id = '{next.Id}' AND segment = 0"));
        Assert.Equal("incomplete", _rig.Query($"SELECT status FROM flights WHERE id = '{old}'")[0][0]);
        _rig.Run(10, t => Ground(10, true, 20, 20 + t * 1e-5));
        _rig.Session.Shutdown(At(_rig.T));
        Assert.Equal(26, _rig.Count($"track_samples WHERE flight_id = '{next.Id}'"));
    }

    [Fact]
    public void End_keeps_a_flown_flight_even_when_the_sim_closed_after_it()
    {
        Airborne();
        var old = _rig.Id;
        _rig.Load().Run(6, _ => Ground(lat: 20, lon: 20)).Run(10, t => Ground(10, true, 20, 20 + t * 1e-5)).Load(mainMenu: true).Close();

        _rig.Session.EndAsIncomplete(old, At(_rig.T));

        var next = _rig.Now.Flight!;
        // The main menu load is what took its place; the close came after.
        Assert.Equal((FlightStatus.Interrupted, InterruptionCause.FlightReplaced), (next.Status, next.Interruption!.Cause));
        Assert.Equal(16, _rig.Count($"track_samples WHERE flight_id = '{next.Id}'"));
        Assert.Equal(1, _rig.Count("flights WHERE status IN ('open','interrupted')"));
    }

    [Fact]
    public void End_keeps_every_flown_flight()
    {
        Airborne();
        var old = _rig.Id;
        _rig.Load().Run(6, _ => Ground(lat: 20, lon: 20)).Run(10, t => Ground(10, true, 20, 20 + t * 1e-5));
        _rig.Load().Run(6, _ => Ground(lat: 30, lon: 30)).Run(5, t => Ground(10, true, 30, 30 + t * 1e-5));
        var interruption = _rig.Now.Flight!.Interruption!;
        Assert.Equal((EndEffect.NewFlight, 2, null), (interruption.OnEnd, interruption.KeptFlights, interruption.DroppedSince));
        Assert.Null(interruption.RecordingSince);

        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(old, At(_rig.T)));

        var next = _rig.Now.Flight!;
        Assert.Equal(3, _rig.Count("flights"));
        Assert.Equal(FlightStatus.Open, next.Status);
        Assert.Equal(11, _rig.Count($"track_samples WHERE flight_id = '{next.Id}'"));
        var middle = (string)_rig.Query($"SELECT id FROM flights WHERE status = 'incomplete' AND id <> '{old}'")[0][0]!;
        Assert.Equal(16, _rig.Count($"track_samples WHERE flight_id = '{middle}' AND segment = 0"));
    }

    [Fact]
    public void A_flight_split_off_by_End_starts_with_cant_tell_and_fills()
    {
        Airborne();
        var old = _rig.Id;
        _rig.Load().Run(6, _ => Ground(lat: 20, lon: 20)).Run(10, t => Ground(10, true, 20, 20 + t * 1e-5));
        _rig.Load().Run(6, _ => Ground(lat: 30, lon: 30)).Run(5, t => Ground(10, true, 30, 30 + t * 1e-5));

        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(old, At(_rig.T)));

        var next = _rig.Now.Flight!;
        Assert.Equal(FlightStatus.Open, next.Status);
        Assert.NotEqual(old, next.Id);
        Assert.Null(next.Values.Registration.Value);
        _rig.Run(3, t => Ground(10, true, 30, 30 + t * 1e-5) with { AtcId = "X-EXMP", AtcAirline = "XMP", AtcFlightNumber = "123" });
        Assert.Equal("X-EXMP", _rig.Now.Flight!.Values.Registration.Value);
    }

    [Fact]
    public void Answering_after_on_stand_never_starts_a_flight_at_prepare_in_the_air()
    {
        Airborne().Close().Connect().Climb(30, 2600);
        var old = _rig.Id;
        _rig.Land(_rig.T * 0.001 - 25);
        _rig.Run(30, t => Air(2000 + t * 35, t));
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(old, At(_rig.T)));

        _rig.Run(60, t => Air(4000 + t * 35, t) with { Latitude = 10, Longitude = 10 + t * 1e-4 });

        Assert.NotEqual(old, _rig.Id);
        Assert.Equal(S.Climb, _rig.Now.Stage.Id);
    }

    [Fact]
    public void A_reload_during_a_pause_is_noticed()
    {
        Airborne().Pause(1).Run(3, _ => Ground(lat: 10, lon: 10));
        Assert.Equal(InterruptionCause.FlightReplaced, _rig.Now.Flight!.Interruption!.Cause);
    }

    [Fact]
    public void Closing_twice_keeps_the_first_interruption()
    {
        Airborne().Close();
        var at = _rig.Now.Flight!.Interruption!.At;
        _rig.T += 60;
        _rig.Close().Connect().Parked().Close();
        Assert.Equal(at, _rig.Now.Flight!.Interruption!.At);
    }

    [Fact]
    public void One_unfinished_flight()
    {
        CompleteAFlight();
        _rig.Load().Run(5, _ => Ground(lat: 1, lon: 1)).Run(20, t => Ground(10, true, 1, 1 + t * 1e-5))
            .Load().Run(5, _ => Ground(lat: 2, lon: 2)).Close().Connect().Run(20, t => Ground(10, true, 3, 3 + t * 1e-5));
        Assert.Equal(1, _rig.Count("flights WHERE status IN ('open','interrupted')"));
    }

    [Fact]
    public void Resume_with_the_sim_off_waits_and_then_completes_on_stand()
    {
        Airborne();
        var lon = _rig.T * 0.001 - 25;
        _rig.Run(10, _ => Ground(30, true, lon: lon)).Load().Close();
        var id = _rig.Id;
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, At(_rig.T)));
        Assert.True(_rig.Now.Flight!.Interruption!.ResumeWaiting);
        Assert.Equal(CommandResult.NotInterrupted, _rig.Session.Resume(id, At(_rig.T)));

        _rig.Connect().Run(10, _ => Ground(lon: lon));

        Assert.Equal((id, FlightStatus.Completed), (_rig.Id, _rig.Now.Flight!.Status));
    }

    [Fact]
    public void Resume_with_the_aircraft_loaded_carries_on()
    {
        Airborne().Close().Connect().Climb(20, 2600);
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
        Assert.Equal(FlightStatus.Open, _rig.Now.Flight!.Status);
        Assert.Equal(0, _rig.Count("track_samples WHERE segment > 0") + _rig.Count("events WHERE segment > 0"));
    }

    [Fact]
    public void A_failed_save_refuses_the_answer()
    {
        Airborne().Close();
        using var locker = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_rig.DbPath};Pooling=False");
        locker.Open();
        using var command = locker.CreateCommand();
        command.CommandText = "BEGIN EXCLUSIVE";
        command.ExecuteNonQuery();
        Assert.Equal(CommandResult.StoreUnavailable, _rig.Session.EndAsIncomplete(_rig.Id, At(_rig.T)));
        Assert.Equal(FlightStatus.Interrupted, _rig.Now.Flight!.Status);
    }
}
