using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

public partial class StageDetectorTests
{
    private sealed class Hint(StageHint value) : IStageHintSource
    {
        public StageHint? Current => value;
    }

    [Fact]
    public void Example_flight_gives_the_eight_stages_in_order()
    {
        var detector = new StageDetector(new StageRules());
        var changes = new List<StageChange>();
        var paused = false;
        foreach (var signal in Example().Signals())
        {
            if (signal is SimPaused p) paused = p.Flags != 0;
            if (signal is SimSampled s) changes.AddRange(detector.Process(s.At, s.Sample, paused));
        }

        Assert.Equal([S.Prepare, S.TaxiOut, S.Climb, S.Cruise, S.Descent, S.Approach, S.TaxiIn, S.OnStand], changes.Select(c => c.Stage!.Value));
        Assert.Null(changes[0].At);
        // Keyframe times; the cruise onwards is 60 s later because of the pause.
        double[] expected = [187, 471, 1197, 1793, 2482, 2660, 2830];
        foreach (var (change, seconds) in changes.Skip(1).Zip(expected))
            Assert.InRange((change.At!.Value - T0).TotalSeconds, seconds - 15, seconds + 15);
    }

    [Fact]
    public void Pushback_with_engines_off_is_taxi_out_and_stays()
    {
        var f = new Flyer().Parked().Run(10, t => Ground(3, false, lon: -25 + t * 1e-5)).Parked(60);
        Assert.Equal(S.TaxiOut, f.Stage);
    }

    [Fact]
    public void Return_to_stand_goes_to_prepare()
    {
        var f = new Flyer().Parked().Taxi(20).Parked(29);
        Assert.Equal(S.TaxiOut, f.Stage);
        f.Parked(3);
        Assert.Equal(S.Prepare, f.Stage);
    }

    [Fact]
    public void A_landing_in_a_gap_has_no_time_even_when_on_ground_is_unreadable_first()
    {
        var f = new Flyer().TakeOff(5000);
        var before = f.Changes.Count;
        f.T += 600;
        f.Run(3, _ => Ground() with { OnGround = null }).Parked(3);
        var change = Assert.Single(f.Changes.Skip(before));
        Assert.Equal((S.TaxiIn, null, StageBasis.Inferred), (change.Stage, change.At, change.Basis));
    }

    [Fact]
    public void A_hop_in_a_gap_is_seen_when_on_ground_is_unreadable_first()
    {
        var f = new Flyer().Parked();
        var before = f.Changes.Count;
        f.T += 600;
        f.Run(3, _ => Ground(lat: 20) with { OnGround = null }).Run(3, _ => Ground(lat: 20));
        var change = Assert.Single(f.Changes.Skip(before));
        Assert.Equal((S.TaxiIn, null), (change.Stage, change.At));
    }

    /// <summary>As MSFS reports an aircraft it is still placing on its stand.</summary>
    private static SimSample Placed(int t, bool engines = false) => Ground(0, engines) with { OnGround = false, AltitudeFt = 500 + t * 0.1 };

    [Fact]
    public void Not_on_ground_while_standing_with_engines_off_is_not_flying()
    {
        var f = new Flyer().Parked(2).Run(12, t => Placed(t));
        Assert.Null(f.Stage);
        Assert.False(f.Detector.Save().AirborneSeen);
        f.Parked();
        Assert.Equal(S.Prepare, f.Stage);

        f = new Flyer().Run(5, t => Placed(t));
        Assert.Null(f.Detector.Save().Grounded);
        Assert.False(f.Detector.Save().AirborneSeen);
    }

    [Fact]
    public void A_hover_is_flying()
    {
        var f = new Flyer().Parked().Run(5, t => Placed(t, engines: true));
        Assert.Equal(S.Climb, f.Stage);
        Assert.True(f.Detector.Save().AirborneSeen);
    }

    [Fact]
    public void A_flight_resumed_in_cruise_at_speed_0_is_flying()
    {
        var f = new Flyer().Parked();
        f.T += 60;
        f.Run(1, t => Air(30000, t) with { GroundSpeedKt = 0 });
        Assert.Equal(S.Climb, f.Stage);
        Assert.True(f.Detector.Save().AirborneSeen);
    }

    [Fact]
    public void Ground_flicker_is_ignored()
    {
        var f = new Flyer().Parked().Taxi().Run(1, t => Air(500, t, 1)).Taxi();
        Assert.Equal(S.TaxiOut, f.Stage);
    }

    [Fact]
    public void A_bounce_gives_one_landing()
    {
        var f = new Flyer().TakeOff(5000).Change(5000, 700, agl: 100).Taxi(2).Level(2, 600, 20).Taxi(10);
        Assert.Single(f.Stages, S.TaxiIn);
        Assert.Equal(S.TaxiIn, f.Stage);
    }

    [Fact]
    public void Touch_and_go_goes_back_to_climb()
    {
        var f = new Flyer().TakeOff(5000).Change(5000, 700, agl: 100).Taxi(10).Change(500, 2000, agl: 500);
        Assert.Equal([S.TaxiIn, S.Climb], f.Stages.TakeLast(2).Select(s => s!.Value));
    }

    [Fact]
    public void Step_climb_stays_cruise_and_a_big_one_is_a_climb()
    {
        var f = new Flyer().TakeOff(20000).Level(150, 20000).Change(20000, 22000).Level(150, 22000);
        Assert.Equal(S.Cruise, f.Stage);
        f.Change(22000, 27000);
        Assert.Equal(S.Climb, f.Stage);

        var planned = new Evening("far 200 =150 220 =150 270");
        Assert.Equal(S.Cruise, planned.Detector.Stage);
    }

    [Fact]
    public void Low_level_off_then_climb_returns_to_climb()
    {
        var f = new Flyer().TakeOff(5000).Level(310, 5000);
        Assert.Equal(S.Cruise, f.Stage);
        f.Change(5000, 12000);
        Assert.Equal(S.Climb, f.Stage);
    }

    [Fact]
    public void Flight_without_cruise_goes_from_climb_to_descent()
    {
        var f = new Flyer().TakeOff(8000).Change(8000, 4000, agl: 5000);
        Assert.Equal(S.Descent, f.Stage);
        Assert.DoesNotContain(S.Cruise, f.Stages.Select(s => s!.Value));
    }

    [Fact]
    public void Go_around_returns_to_climb_and_a_balloon_does_not()
    {
        Flyer ToApproach() => new Flyer().TakeOff(8000).Change(8000, 3000, agl: 5000).Change(3000, 1500, 1000, 1000);

        var balloon = ToApproach();
        Assert.Equal(S.Approach, balloon.Stage);
        balloon.Change(1500, 1900, 1000, 1400);
        Assert.Equal(S.Approach, balloon.Stage);

        var goAround = ToApproach().Change(1500, 3500, agl: 3000);
        Assert.Equal(S.Climb, goAround.Stage);
    }

    [Fact]
    public void Unreadable_height_never_gives_approach()
    {
        var f = new Flyer().TakeOff(8000).Run(400, t => Air(Math.Max(1000, 8000 - (t - 240) * 30), t) with { HeightAboveGroundFt = null });
        Assert.Equal(S.Descent, f.Stage);
    }

    [Fact]
    public void Noisy_altitude_still_levels_off()
    {
        var f = new Flyer().TakeOff(20000).Run(150, t => Air(20000 + (t % 7) * 30, t));
        Assert.Equal(S.Cruise, f.Stage);
    }

    [Fact]
    public void Frozen_position_in_the_air_is_not_cruise()
    {
        var f = new Flyer().TakeOff(10000);
        var frozen = Air(10000, f.T);
        f.Run(300, _ => frozen);
        Assert.Equal(S.Climb, f.Stage);
    }

    [Fact]
    public void An_engine_that_turns_unreadable_is_not_off()
    {
        var f = new Flyer().TakeOff(3000).Change(3000, 700, agl: 100).Taxi()
            .Run(30, _ => Ground() with { EnginesRunning = [false, null, null, null] });
        Assert.Equal(S.TaxiIn, f.Stage);
    }

    [Fact]
    public void Single_engine_taxi_in_is_not_on_stand()
    {
        var f = new Flyer().TakeOff(3000).Change(3000, 700, agl: 100).Taxi()
            .Run(30, _ => Ground() with { EnginesRunning = [true, false, null, null] });
        Assert.Equal(S.TaxiIn, f.Stage);
        f.Parked(10);
        Assert.Equal(S.OnStand, f.Stage);
    }

    [Fact]
    public void Null_inputs_change_nothing()
    {
        var f = new Flyer().Parked().Run(60, _ => new SimSample());
        Assert.Equal(S.Prepare, f.Stage);
        var unknown = new Flyer().Run(60, _ => Ground() with { EnginesRunning = new bool?[4] });
        Assert.Null(unknown.Stage);
    }

    [Fact]
    public void Pause_freezes_detection()
    {
        var f = new Flyer().Parked().Run(3, t => Ground(10, true, lon: -25 + t * 1e-5));
        f.Run(60, t => Ground(10, true, lon: -25 + t * 1e-5), paused: true);
        Assert.Equal(S.Prepare, f.Stage);
        f.Taxi(3);
        Assert.Equal(S.TaxiOut, f.Stage);
    }

    [Fact]
    public void Change_across_a_gap_has_no_time()
    {
        var f = new Flyer().TakeOff(10000);
        f.T += 600;
        f.Run(1, _ => Ground(20, true, lon: -24));
        Assert.Equal(new StageChange(S.TaxiIn, null, StageBasis.Inferred), f.Changes[^1]);

        var up = new Flyer().Parked().Taxi();
        up.T += 600;
        up.Level(1, 8000);
        Assert.Equal(new StageChange(S.Climb, null, StageBasis.Inferred), up.Changes[^1]);

        var hop = new Flyer().Parked();
        hop.T += 600;
        hop.Run(1, _ => Ground(lon: -24));
        Assert.Equal(new StageChange(S.TaxiIn, null, StageBasis.Inferred), hop.Changes[^1]);
    }

    private static SimSample Slewed(SimSample sample) => sample with { Slew = true, GroundSpeedKt = 200 };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Slew_from_the_stand_and_down_elsewhere_is_no_flight(bool silent)
    {
        var f = new Flyer().Parked().Run(60, t => Slewed(Air(3000, t, 2500)));
        if (silent) (f.T, f.Detector) = (f.T + 60, StageDetector.Restore(f.Detector.Save(), new StageRules()));
        f.Run(60, _ => Slewed(Ground(0, true, lon: -24)));
        Assert.True(f.Detector.Held);
        f.Run(60, _ => Ground(lon: -24));
        Assert.Equal([S.Prepare], f.Stages);
        Assert.Equal((false, false, -24d), (f.Detector.Held, f.Detector.Save().AirborneSeen, f.Detector.Save().Longitude));
        // From there it leaves as from any stand.
        Assert.Equal([S.Prepare, S.TaxiOut, S.Climb], f.Run(10, t => Ground(10, true, lon: -24 + t * 1e-5)).Change(500, 3000).Stages);
    }

    [Theory]
    [InlineData(0, "Prepare")]
    [InlineData(60, "Prepare Climb TaxiIn")]
    public void Let_go_above_its_stand_it_has_not_taken_off_until_it_flies_on(double speed, string rows)
    {
        SimSample Up(int t) => Ground(speed, true) with { OnGround = false, AltitudeFt = 700 - t };
        var f = new Flyer().Parked().Run(5, t => Slewed(Up(t))).Run(10, Up).Run(2, _ => Ground(0, true)).Run(1, Up).Run(20, _ => Ground(0, true));
        Assert.Equal(rows, string.Join(" ", f.Stages));
        Assert.Equal(speed > 0, f.Detector.Save().AirborneSeen);
    }

    [Theory]
    [InlineData(false, "Prepare TaxiIn OnStand")]
    [InlineData(true, "Prepare")]
    public void A_flight_in_a_gap_is_told_by_its_first_reading_unless_slew_was_on_before(bool before, string rows)
    {
        var f = new Flyer().Parked().Run(before ? 3 : 0, _ => Slewed(Ground()));
        f.T += 900;
        f.Run(3, _ => Slewed(Ground(lon: -24))).Run(60, _ => Ground(lon: -24));
        Assert.Equal(rows, string.Join(" ", f.Stages));
    }

    [Fact]
    public void Slewed_down_it_lands_without_a_time_once_slew_is_off()
    {
        var f = new Flyer().TakeOff(5000).Run(30, t => Slewed(Air(5000 - t, t))).Run(300, _ => Slewed(Ground()));
        Assert.Equal(S.Climb, f.Stage);
        f.Run(20, _ => Ground());
        Assert.Equal(new StageChange(S.TaxiIn, null, StageBasis.Observed), f.Changes[^2]);
        Assert.Equal(S.OnStand, f.Stage);
    }

    [Fact]
    public void One_reading_without_slew_ends_the_hold_and_one_not_read_is_not_slew()
    {
        var f = new Flyer().TakeOff(5000).Run(30, t => Slewed(Air(5000, t))).Level(1, 5000);
        Assert.False(f.Detector.Held);
        f.Taxi();
        Assert.Equal((S.TaxiIn, false), (f.Stage!.Value, f.Changes[^1].At is null));
        var touched = new Flyer().TakeOff(5000).Taxi(1);
        var contact = At(touched.T - 1);
        Assert.Equal((S.TaxiIn, contact), (touched.Run(1, _ => Slewed(Ground())).Taxi().Stage!.Value, touched.Changes[^1].At!.Value));
        var unread = new Flyer().TakeOff(5000).Run(10, t => Ground(10, true, lon: -25 + t * 1e-5) with { Slew = null });
        Assert.Equal(S.TaxiIn, unread.Stage);
    }

    [Fact]
    public void A_long_gap_concludes_nothing_and_never_gives_prepare_after_flying()
    {
        var f = new Flyer().TakeOff(10000);
        f.T += 31 * 60;
        f.Parked(30);
        Assert.Null(f.Stage);
    }

    /// <summary>Picked up without a stage, in a flight known to have flown.</summary>
    private static Flyer PickedUp()
    {
        var f = new Flyer();
        f.Detector.MarkAirborne();
        return f;
    }

    [Fact]
    public void A_landing_nobody_saw_is_concluded_without_a_time()
    {
        StageChange taxiIn = new(S.TaxiIn, null, StageBasis.Inferred), onStand = new(S.OnStand, null, StageBasis.Inferred);
        var parked = PickedUp().Run(5, _ => Ground(), flewHere: true);
        Assert.Null(parked.Stage);
        Assert.Equal([taxiIn, onStand], parked.Run(1, _ => Ground(), flewHere: true).Changes);

        var taxis = PickedUp().Run(5, _ => Ground(10, true), flewHere: true);
        Assert.Null(taxis.Stage);
        Assert.Equal([taxiIn], taxis.Run(1, _ => Ground(10, true), flewHere: true).Changes);

        // Here the moment itself was seen.
        var stopsHere = PickedUp().Run(3, _ => Ground(0, true), flewHere: true).Run(6, _ => Ground(), flewHere: true);
        Assert.Equal([taxiIn, onStand with { At = At(3) }], stopsHere.Changes);
    }

    [Theory]
    [InlineData("at the departure")]
    [InlineData("paused")]
    [InlineData("ground not read")]
    [InlineData("in the air")]
    [InlineData("moved by hand for a moment")]
    public void A_landing_nobody_saw_is_not_concluded_from_less(string what)
    {
        var f = PickedUp();
        _ = what switch
        {
            "at the departure" => f.Run(60, _ => Ground()).Run(60, _ => Ground(10, true)),
            "paused" => f.Run(60, _ => Ground(), paused: true, flewHere: true),
            "ground not read" => f.Run(60, _ => Ground() with { OnGround = null }, flewHere: true),
            "in the air" => f.Run(60, t => Air(3000, t, 3000), flewHere: true),
            _ => f.Run(4, _ => Ground(30, true), flewHere: true).Run(60, t => Air(3000, t, 3000), flewHere: true),
        };
        Assert.DoesNotContain(f.Stages, s => s is S.TaxiIn or S.OnStand);
    }

    [Theory]
    [InlineData("engines run")]
    [InlineData("engines not read")]
    [InlineData("speed not read")]
    public void Where_only_a_flight_can_have_brought_it_the_aircraft_has_landed_and_is_not_said_to_be_parked(string what)
    {
        var f = PickedUp().Run(60, _ => what switch
        {
            "engines run" => Ground(0, true), "engines not read" => Ground() with { EnginesRunning = new bool?[4] }, _ => Ground() with { GroundSpeedKt = null },
        }, flewHere: true);
        Assert.Equal([new(S.TaxiIn, null, StageBasis.Inferred)], f.Changes);
    }

    [Theory]
    [InlineData("parked", S.Prepare)]
    [InlineData("taxiing", null)]
    [InlineData("climbing", S.Climb)]
    [InlineData("level high", S.Cruise)]
    [InlineData("level low", null)]
    [InlineData("descending", S.Descent)]
    public void Starting_cases(string what, S? expected)
    {
        var f = new Flyer();
        _ = what switch
        {
            "parked" => f.Parked(10),
            "taxiing" => f.Taxi(60),
            "climbing" => f.Change(5000, 9000),
            "level high" => f.Level(150, 30000),
            "level low" => f.Level(150, 6000, 5000),
            _ => f.Change(20000, 16000),
        };
        Assert.Equal(expected, f.Stage);
        Assert.All(f.Changes, c => Assert.Null(c.At));
    }

    [Fact]
    public void Save_and_restore_in_mid_flight_gives_the_same_result()
    {
        var whole = new Flyer().TakeOff(20000).Level(150, 20000).Change(20000, 14000);

        var split = new Flyer().TakeOff(20000).Level(60, 20000);
        var json = System.Text.Json.JsonSerializer.Serialize(split.Detector.Save());
        split.Detector = StageDetector.Restore(System.Text.Json.JsonSerializer.Deserialize<DetectorState>(json)!, new StageRules());
        split.Level(150, 20000).Change(20000, 14000);

        Assert.Equal(whole.Stages, split.Stages);
    }

    [Fact]
    public void Hint_resolves_cant_tell()
    {
        var hint = new StageHint("test", S.TaxiIn, At(-10));
        var f = new Flyer(new StageDetector(new StageRules(), hints: [new Hint(hint)])).Taxi();
        Assert.Equal(new StageChange(S.TaxiIn, At(-10), StageBasis.Hint), Assert.Single(f.Changes));
    }

    [Fact]
    public void Hint_never_overrides_the_sim()
    {
        var airborne = new StageHint("test", S.Cruise, At(0));
        var wrong = new Flyer(new StageDetector(new StageRules(), hints: [new Hint(airborne)])).Taxi();
        Assert.Null(wrong.Stage);

        var known = new Flyer(new StageDetector(new StageRules(), S.Prepare, [new Hint(new("test", S.OnStand, At(0)))])).Parked(10);
        Assert.Equal(S.Prepare, known.Stage);
    }
}
