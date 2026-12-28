using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

public class FlightMetricsTests
{
    private const string Approach = "example-flight-approach.jsonl";

    private static double Value(IReadOnlyList<Metric> metrics, string key)
    {
        var m = metrics.Single(m => m.Key == key);
        Assert.True(m.Value is not null, $"{key}: {m.Reason}");
        return m.Value!.Value;
    }

    private static string? Why(IReadOnlyList<Metric> metrics, string key) => metrics.Single(m => m.Key == key).Reason;

    [Theory]
    [InlineData("example-flight.jsonl")]
    [InlineData("example-flight-cant-tell.jsonl")]
    [InlineData(Approach)]
    [InlineData("example-flight-steady.jsonl")]
    public void Every_metric_is_told_or_says_why(string fixture)
    {
        if (fixture == "example-flight-cant-tell.jsonl")
        {
            // It never reaches On stand: an empty flight stands for it.
            Check(new Script().Done.Metrics());
            return;
        }
        Check(Flown.From(fixture).Metrics(Flown.Plan));
        Check(Flown.From(fixture).Metrics());

        static void Check(IReadOnlyList<Metric> metrics)
        {
            Assert.Equal(metrics.Count, metrics.Select(m => m.Key).Distinct().Count());
            Assert.All(metrics, m =>
            {
                Assert.Equal(m.Value is null, m.Confidence == Confidence.CantTell);
                Assert.Equal(m.Value is null, m.Reason is not null);
                if (m.Reason is not null) Assert.Contains(m.Reason, Reasons.All);
                Assert.Equal(FlightMetrics.Method, m.Method);
            });
        }
    }

    [Fact]
    public void The_approach_flight_is_measured()
    {
        var m = Flown.From(Approach).Metrics(Flown.Plan);
        Assert.Equal((150d, 3.2, 1.1, 1.21), (Math.Round(Value(m, "landing.rate")), Value(m, "landing.pitch"), Value(m, "landing.bank"), Value(m, "landing.g")));
        Assert.Equal("noRunwayData", Why(m, "landing.point"));
        Assert.True(Value(m, "gate1000.speedChange") < -5);
        Assert.InRange(Value(m, "gate500.speedChange"), -5, 5);
        Assert.True(Value(m, "flight.tailwind") > Value(m, "flight.tailwindPlan"));
        Assert.InRange(Value(m, "gate500.speedSpread"), 0, 10);
        Assert.InRange(Value(m, "gate500.sink"), 700, 800);
        Assert.Equal((0d, 1d), (Value(m, "gate1000.flapsOff"), Value(m, "gate1000.gear")));
        Assert.Equal(9 / 119d, Value(m, "gate1000.glideSlope"), 6);
        Assert.Equal(4 / 127d, Value(m, "gate1000.localiser"), 6);
        Assert.Equal(0, Value(m, "approach.goArounds"));
        Assert.InRange(Value(m, "flight.airTime"), 34, 37);
        Assert.Equal(35, Value(m, "flight.airTimePlan"));
        Assert.True(Value(m, "flight.tailwind") > Value(m, "flight.tailwindPlan"));
        Assert.True(Value(m, "flight.airTimeExpected") < 35);
        Assert.Equal(12.25, Value(m, "flight.topOfClimbPlan"));
        Assert.Equal(20.5, Value(m, "flight.topOfDescentPlan"));
        Assert.Equal((25000d, 25000d), (Value(m, "flight.level"), Value(m, "flight.levelPlan")));
        Assert.InRange(Value(m, "flight.offBlocksLate"), -2, 2);
        Assert.InRange(Value(m, "flight.onBlocksLate"), -5, 5);
        Assert.Equal("fuelUnproven", Why(m, "flight.fuelBurn"));
    }

    [Fact]
    public void The_older_flight_has_none_of_the_new_values_and_is_still_measured()
    {
        // It reads the lever but no gear and no G; without the lever its metrics say so too.
        var m = Flown.From("example-flight.jsonl").With(s => s with { FlapsIndex = null }).Metrics();
        Assert.Equal(150, Math.Round(Value(m, "landing.rate")));
        Assert.Equal("notRecorded", Why(m, "landing.g"));
        Assert.Equal("notRecorded", Why(m, "gate500.flapsOff"));
        Assert.Equal("notRecorded", Why(m, "gate500.gear"));
        Assert.Equal("notRecorded", Why(m, "gate500.glideSlope"));
        Assert.True(Value(m, "gate500.sink") > 0);
        Assert.Equal("noPlan", Why(m, "flight.airTimePlan"));
    }

    [Theory]
    [InlineData("g", "landing.g met.rough")]
    [InlineData("flaps", "gate1000.flapsOff gate500.flapsOff")]
    [InlineData("gear", "gate1000.gear gate500.gear")]
    [InlineData("localiser", "gate1000.glideSlope gate1000.localiser gate500.glideSlope gate500.localiser")]
    [InlineData("glideSlope", "gate1000.glideSlope gate1000.localiser gate500.glideSlope gate500.localiser")]
    [InlineData("hasGlideSlope", "gate1000.glideSlope gate1000.localiser gate500.glideSlope gate500.localiser")]
    [InlineData("simRate", "")]
    [InlineData("slew", "")]
    public void Without_a_columns_values_exactly_its_metrics_cant_be_told(string column, string expected)
    {
        var flown = Flown.From(Approach);
        var without = flown.With(s => column switch
        {
            "g" => s with { PeakG = null },
            "flaps" => s with { FlapsIndex = null },
            "gear" => s with { GearDown = null },
            "localiser" => s with { LocaliserNeedle = null },
            "glideSlope" => s with { GlideSlopeNeedle = null },
            "hasGlideSlope" => s with { HasGlideSlope = null },
            "simRate" => s with { SimRate = null },
            _ => s with { Slew = null },
        });
        var before = flown.Metrics(Flown.Plan).ToDictionary(m => m.Key);
        var changed = without.Metrics(Flown.Plan).Where(m => m.Value != before[m.Key].Value || m.Reason != before[m.Key].Reason)
            .Select(m => m.Key).Order();
        Assert.Equal(expected.Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(), changed);
    }

    [Fact]
    public void Undriven_flaps_gear_and_needles_cant_be_told()
    {
        var flown = Flown.From(Approach);
        var m = flown.With(s => s with { FlapsIndex = 0, GearDown = true }).Metrics();
        Assert.Equal(("neverMoved", "neverMoved"), (Why(m, "gate500.flapsOff"), Why(m, "gate500.gear")));
        m = flown.With(s => s with { GlideSlopeNeedle = 0, LocaliserNeedle = 0 }).Metrics();
        Assert.Equal("noGlideSlope", Why(m, "gate500.glideSlope"));
        m = flown.With(s => s with { HasGlideSlope = false }).Metrics();
        Assert.Equal("noGlideSlope", Why(m, "gate500.localiser"));
        m = flown.With(s => s with { GlideSlopeNeedle = -119 }).Metrics();
        Assert.Equal("needleAtStop", Why(m, "gate500.localiser"));
    }

    [Fact]
    public void A_steep_approach_shows_its_sink_rate_and_the_field_is_the_contacts_not_the_terrains()
    {
        var s = Script.TakeOff().Stage(S.Approach);
        s.Base = s.Base with { GearDown = true, FlapsIndex = 3 };
        var flown = s.To(500, 1500).Land().Done;
        // The terrain below the approach rises and falls: the gates don't follow it.
        var m = flown.With(x => x.OnGround == false ? x with { HeightAboveGroundFt = 5 } : x).Metrics();
        Assert.Equal(1500, Value(m, "gate1000.sink"), 0);
        Assert.Equal(1500, Value(m, "gate500.sink"), 0);
        // Faster still, and from 500 ft to 100 ft takes less than the shortest window.
        var dive = Script.TakeOff().Stage(S.Approach).To(500, 2000).Land().Done.Metrics();
        Assert.Equal("windowShort", Why(dive, "gate500.sink"));
    }

    [Theory]
    [InlineData(1700)]
    [InlineData(1100)]
    public void A_go_around_judges_the_final_approach_only(double from)
    {
        // Gone around at the height given, above the field at 500 ft, and flown again from a little above it.
        var s = Script.TakeOff().Approach(from);
        s.Stage(S.Climb).To(from + 1100, 2000).Stage(S.Approach).To(500);
        var m = s.Land().Done.Metrics();
        Assert.Null(Why(m, "gate1000.sink"));
        Assert.Equal(900, Value(m, "gate1000.sink"), 0);
        Assert.Equal(1, Value(m, "approach.goArounds"));
    }

    [Fact]
    public void The_sun_is_that_of_the_contact_and_the_altimeter_that_of_the_gate_whatever_stood_a_second_before_or_after()
    {
        var flown = Script.TakeOff().Approach(500).Land().Done;
        var (contact, gate) = (flown.Rows.Single(r => r.At == flown.Rows.Last(x => x.Sample.OnGround == false).At.AddSeconds(1)), flown.Rows.Last(r => r.Sample.AltitudeFt > 1500).Seq + 1);
        // The clock jumps by six hours each second, and the knob turns a little.
        flown = flown with { Rows = flown.Rows.Select(r => r with { Sample = r.Sample with { SimTimeUtc = At(r.Seq * 6 * 3600), AltimeterHpa = 980 + r.Seq * 0.1 } }).ToList() };
        var m = flown.Metrics();
        Assert.Equal(SunHeight.Of(contact.Sample.Latitude!.Value, contact.Sample.Longitude!.Value, At(contact.Seq * 6 * 3600)), Value(m, "landing.sunHeight"), 2);
        Assert.Equal(980 + gate * 0.1, Value(m, "gate1000.altimeter"), 6);
    }

    [Fact]
    public void A_gate_the_final_approach_begins_below_is_said_so()
    {
        var s = Script.TakeOff().Approach(900);
        s.Stage(S.Climb).To(1400, 2000).Stage(S.Approach).To(500);
        var m = s.Land().Done.Metrics();
        Assert.Equal(("beganBelow", "beganBelow"), (Why(m, "gate1000.sink"), Why(m, "gate1000.altimeter")));
        Assert.Null(Why(m, "gate500.sink"));
    }

    private static Script GoneAround(int rounds, int pause = 0)
    {
        var s = Script.TakeOff().Hold(60);
        for (var i = 0; i < rounds; i++)
        {
            s.Approach(1200);
            s.Stage(S.Climb).To(3000, 1800);
            if (i == 0 && pause > 0) s.Pause(pause);
        }
        return s.Approach(500);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(1, 300)]
    public void The_time_a_go_around_took_is_left_out_of_the_air_time(int rounds, int pause)
    {
        var straight = Script.TakeOff().Hold(60).Approach(500).Land().Done.Metrics();
        var around = GoneAround(rounds, pause).Land().Done.Metrics();

        // Up 1,800 ft at 1,800 ft/min and down again at 900: three minutes a round.
        Assert.Equal(3 * rounds, Value(around, "flight.goAroundTime"), 1);
        Assert.Equal(Value(straight, "flight.airTime"), Value(around, "flight.airTime"), 1);
        Assert.Equal(rounds, Value(around, "approach.goArounds"));
        Assert.Equal(0, Value(straight, "flight.goAroundTime"));
    }

    [Fact]
    public void A_go_around_that_cant_be_worked_out_takes_the_air_time_with_it()
    {
        var s = Script.TakeOff().Approach(1200);
        var low = s.T;
        s.Stage(S.Climb).To(3000, 1800).Stage(S.Approach).To(500);
        // Without an altitude where the first approach was given up, there is nothing to measure from.
        var m = s.Land().Done.Between(0, low, x => x with { AltitudeFt = null }).Metrics(Flown.Plan);
        Assert.Equal(("goAroundTime", "goAroundTime", "goAroundTime"),
            (Why(m, "flight.airTime"), Why(m, "flight.onBlocksLate"), Why(m, "flight.goAroundTime")));
    }

    [Fact]
    public void A_gap_a_raised_rate_and_slew_spoil_their_phase_and_a_pause_does_not()
    {
        var clean = Script.TakeOff().Hold(120).Approach(500).Land().Done.Metrics();
        Assert.Null(Why(clean, "landing.rate"));

        foreach (var (reason, change) in new (string, Func<Script, Script>)[]
        {
            ("gap", s => s.Silence(30)),
            ("simRate", s => { s.Base = s.Base with { SimRate = 2 }; s.Hold(5); s.Base = s.Base with { SimRate = 1 }; return s; }),
            ("slew", s => { s.Base = s.Base with { Slew = true }; s.Hold(5); s.Base = s.Base with { Slew = false }; return s; }),
        })
        {
            var cruise = change(Script.TakeOff().Hold(60)).Hold(60).Approach(500).Land().Done.Metrics();
            Assert.Equal(reason, Why(cruise, "flight.airTime"));
            Assert.Null(Why(cruise, "landing.rate"));
            Assert.Null(Why(cruise, "approach.goArounds"));

            var low = Script.TakeOff().Hold(120).Approach(1000);
            var spoiled = change(low).To(500).Land().Done.With(x => x with { SimTimeUtc = At(0) }).Metrics();
            Assert.Equal((reason, reason, reason), (Why(spoiled, "landing.rate"), Why(spoiled, "gate500.sink"), Why(spoiled, "approach.goArounds")));
            Assert.Null(Why(spoiled, "landing.sunHeight"));
        }

        var paused = Script.TakeOff().Hold(60).Pause(600).Hold(60).Approach(1000).Pause(60).To(500).Land().Done.Metrics();
        Assert.Null(Why(paused, "flight.airTime"));
        Assert.Null(Why(paused, "landing.rate"));
        Assert.Equal(Value(clean, "flight.airTime"), Value(paused, "flight.airTime"), 0);
    }

    [Theory]
    [InlineData(1400, 950)]
    [InlineData(1400, 450)]
    [InlineData(1400, 250)]
    public void A_silence_that_swallows_a_gate_spoils_the_landing(double from, double to)
    {
        // Heights above the field, which is at 500 ft.
        var s = Script.TakeOff().Approach(from + 500).Silence(60);
        s.Feet = to + 500;
        var m = s.Hold(1).To(500).Land().Done.Metrics();
        Assert.Equal(("gap", "gap", "gap", "gap"),
            (Why(m, "landing.rate"), Why(m, "gate1000.sink"), Why(m, "gate500.sink"), Why(m, "approach.goArounds")));
    }

    [Fact]
    public void A_silence_that_ends_on_the_first_approach_row_or_the_take_off_spoils_what_starts_there()
    {
        var s = Script.TakeOff().Hold(60).Silence(30).Approach(500).Land().Done.Metrics();
        Assert.Equal("gap", Why(s, "approach.goArounds"));

        var late = new Script();
        late.Base = late.Base with { TouchdownVelocityFps = 1, TouchdownPitchDeg = 0, TouchdownBankDeg = 0 };
        late.Stage(S.TaxiOut).Ground(10).Silence(30).Stage(S.Climb).To(5000, 2000);
        Assert.Equal("gap", Why(late.Approach(500).Land().Done.Metrics(), "flight.airTime"));
    }

    [Fact]
    public void A_pause_inside_a_gates_window_is_not_part_of_it()
    {
        var s = Script.TakeOff().Approach(1400).Pause(120).To(500).Land();
        Assert.Null(Why(s.Done.Metrics(), "gate1000.sink"));
    }

    [Fact]
    public void Tailwind_is_right_across_the_180th_meridian()
    {
        var flown = Script.TakeOff().Hold(300).Approach(500).Land().Done;
        // Flown east, wind from the west: all tailwind, on either side of the meridian.
        var west = flown.Rows[0].Sample.Longitude!.Value;
        var moved = flown with
        {
            Rows = flown.Rows.Select(r => r with
            {
                Sample = r.Sample with { Longitude = ((r.Sample.Longitude!.Value - west + 179.8 + 180) % 360) - 180 },
            }).ToList(),
        };
        Assert.Contains(moved.Rows, r => r.Sample.Longitude < 0);
        Assert.Equal(20, Value(moved.Metrics(), "flight.tailwind"), 1);
    }

    [Fact]
    public void Wind_must_cover_most_of_the_air_time_on_both_sides()
    {
        var flown = Flown.From(Approach);
        var m = flown.Between(600, 2000, s => s with { WindSpeedKt = null }).Metrics(Flown.Plan);
        Assert.Equal(("noWind", "noWind"), (Why(m, "flight.tailwind"), Why(m, "flight.airTimeExpected")));
        var bare = Flown.Plan with { Fixes = Flown.Plan.Fixes.Select((f, i) => i > 2 ? f with { WindFromDeg = null } : f).ToList() };
        m = flown.Metrics(bare);
        Assert.Equal(("noPlanWind", "noPlanWind"), (Why(m, "flight.tailwindPlan"), Why(m, "flight.airTimeExpected")));
    }

    [Fact]
    public void Expected_air_time_is_shorter_with_more_tailwind_and_longer_with_less()
    {
        var flown = Flown.From(Approach);
        double Expected(double speed) => Value(flown.With(s => s with { WindFromDeg = 270, WindSpeedKt = speed }).Metrics(Flown.Plan), "flight.airTimeExpected");
        Assert.True(Expected(80) < Expected(20));
        Assert.True(Expected(20) < Expected(0));
    }

    [Fact]
    public void A_plan_without_times_or_schedule_says_so()
    {
        var bare = Flown.Plan with { Times = new(null, null, null, null, null, null) };
        var m = Flown.From(Approach).Metrics(bare);
        Assert.Equal(("noPlanTimes", "noSchedule", "noSchedule"),
            (Why(m, "flight.airTimePlan"), Why(m, "flight.offBlocksLate"), Why(m, "flight.onBlocksLate")));
    }
}
