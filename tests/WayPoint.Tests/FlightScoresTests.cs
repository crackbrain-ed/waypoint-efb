using WayPoint.Core.Insights;
using WayPoint.Core.Setup;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>Metrics made by hand: what a test doesn't set can't be told.</summary>
internal static class Made
{
    public static List<Metric> Metrics(params (string Key, double? Value)[] changes)
    {
        var values = new Dictionary<string, double?>
        {
            ["landing.rate"] = 150, ["landing.pitch"] = 4.5, ["landing.bank"] = 0.8, ["landing.g"] = 1.21,
            ["landing.point"] = null, ["landing.centreline"] = null, ["landing.crosswind"] = null,
            ["approach.goArounds"] = 0,
            ["flight.airTime"] = 129, ["flight.airTimePlan"] = 130, ["flight.airTimeExpected"] = 128,
            ["flight.topOfClimb"] = 17, ["flight.topOfClimbPlan"] = 18, ["flight.topOfDescent"] = 101, ["flight.topOfDescentPlan"] = 100,
            ["flight.level"] = 34000, ["flight.levelPlan"] = 34000,
            ["flight.offBlocksLate"] = 0, ["flight.onBlocksLate"] = 0, ["flight.fuelBurn"] = null,
        };
        foreach (var (feet, change) in new[] { (1000, -12d), (500, -1d) })
        {
            values[$"gate{feet}.speed"] = 140;
            values[$"gate{feet}.speedChange"] = change;
            values[$"gate{feet}.speedSpread"] = 8;
            values[$"gate{feet}.sink"] = 720;
            values[$"gate{feet}.sinkSpread"] = 100;
            values[$"gate{feet}.flapsOff"] = 0;
            values[$"gate{feet}.gear"] = 1;
            values[$"gate{feet}.glideSlope"] = 0.1;
            values[$"gate{feet}.localiser"] = 0.1;
        }
        foreach (var (key, value) in changes) values[key] = value;
        return values.Select(v => new Metric(v.Key, v.Value, null, v.Value is null ? Confidence.CantTell : Confidence.Measured,
            v.Value is null ? Why(v.Key) : null, FlightMetrics.Method, "test")).ToList();

        static string Why(string key) => key switch
        {
            "landing.point" or "landing.centreline" or "landing.crosswind" => Reasons.NoRunwayData,
            "flight.fuelBurn" => Reasons.FuelUnproven,
            _ => Reasons.NotRecorded,
        };
    }
}

public class FlightScoresTests
{
    private static readonly ScoreContext Offline = new(3, Roles.Of(Tools.VamsysOffline), true);
    private static readonly ScoreContext Online = new(3, Roles.Of(Tools.SimBriefVatsim), true);

    private static (ScoreView Landing, ScoreView Flight) Scores(List<Metric> metrics, ScoreContext? context = null) =>
        FlightScores.From(metrics, context ?? Online, ScoreDraft.Current);

    private static PartView Part(ScoreView score, string id) => score.Parts.Single(p => p.Id == id);

    [Fact]
    public void The_landing_and_the_flight_are_scored_from_the_parts_that_can_be_told()
    {
        var (landing, flight) = Scores(Made.Metrics());
        Assert.Equal(("landing", "scored", (int?)77, 3, 5), (landing.Id, landing.State, landing.Number, landing.Counted, landing.Of));
        Assert.Equal((17.5, 25d, 15d), (Part(landing, "stable").Points, Part(landing, "rate").Points, Part(landing, "attitude").Points));
        Assert.Equal(("noRunwayData", "noRunwayData"), (Part(landing, "aiming").Reason, Part(landing, "centreline").Reason));
        Assert.Equal(("flight", "scored", (int?)94, 2, 4), (flight.Id, flight.State, flight.Number, flight.Counted, flight.Of));
        Assert.Equal((36d, 30d), (Part(flight, "plan").Points, Part(flight, "airTime").Points));
        Assert.Equal(("online", "fuelUnproven"), (Part(flight, "onTime").Reason, Part(flight, "fuel").Reason));
        Assert.Equal([35d, 25, 15, 15, 10], landing.Parts.Select(p => p.Max));
        Assert.Equal([40d, 30, 15, 15], flight.Parts.Select(p => p.Max));
    }

    [Theory]
    [InlineData(0, "partsOnly")]
    [InlineData(2, "partsOnly")]
    [InlineData(3, "scored")]
    public void A_number_starts_with_the_fourth_flight_on_a_type(int earlier, string state)
    {
        var (landing, _) = Scores(Made.Metrics(), Online with { EarlierOnType = earlier });
        Assert.Equal(state, landing.State);
        Assert.Equal(state == "scored", landing.Number is not null);
        Assert.Equal(3, landing.Counted);
    }

    [Fact]
    public void An_older_flight_is_judged_on_the_rest_and_the_missing_is_named()
    {
        var m = Made.Metrics(("landing.g", null), ("gate1000.flapsOff", null), ("gate500.flapsOff", null), ("gate1000.gear", null),
            ("gate500.gear", null), ("gate1000.glideSlope", null), ("gate500.glideSlope", null), ("gate1000.localiser", null), ("gate500.localiser", null));
        var (landing, _) = Scores(m);
        Assert.Equal((17.5, 15d), (Part(landing, "stable").Points, Part(landing, "attitude").Points));
        Assert.Equal(["flaps", "gear", "path"], Part(landing, "stable").Missing);
        Assert.Equal(["g"], Part(landing, "attitude").Missing);
    }

    [Fact]
    public void A_gate_without_speed_or_sink_is_left_out_and_one_gate_counts_for_all()
    {
        var (landing, _) = Scores(Made.Metrics(("gate1000.speedChange", null)));
        Assert.Equal(35, Part(landing, "stable").Points);
        Assert.Contains("gate1000", Part(landing, "stable").Missing);
        var gates = FlightScores.Gates(Made.Metrics(("gate1000.sink", null)), ScoreDraft.Current);
        Assert.Equal((null, "notRecorded", true), (gates[0].Stable, gates[0].Reason, gates[1].Stable));

        (landing, _) = Scores(Made.Metrics(("gate1000.speed", null), ("gate1000.speedChange", null), ("gate500.sinkSpread", null)));
        Assert.Equal((null, "notRecorded"), (Part(landing, "stable").Points, Part(landing, "stable").Reason));
    }

    [Fact]
    public void Only_what_no_judged_gate_could_tell_is_missing()
    {
        var (landing, _) = Scores(Made.Metrics(("gate1000.glideSlope", null), ("gate1000.localiser", null), ("gate500.flapsOff", null),
            ("gate1000.gear", null), ("gate500.gear", null)));
        Assert.Equal(["gear"], Part(landing, "stable").Missing);
    }

    [Theory]
    [InlineData("gate500.speedChange", 5.1, "speed")]
    [InlineData("gate500.speedSpread", 10.1, "speed")]
    [InlineData("gate500.sink", 1001, "sink")]
    [InlineData("gate500.sinkSpread", 401, "sinkSteady")]
    [InlineData("gate500.flapsOff", 1, "flaps")]
    [InlineData("gate500.gear", 0, "gear")]
    [InlineData("gate500.glideSlope", -0.51, "path")]
    [InlineData("gate500.localiser", 0.51, "path")]
    public void A_check_that_fails_makes_the_gate_not_stable(string key, double value, string check)
    {
        var gate = FlightScores.Gates(Made.Metrics((key, value)), ScoreDraft.Current)[1];
        Assert.False(gate.Stable);
        Assert.Equal([check], gate.Checks.Where(c => c.Ok == false).Select(c => c.Id));
    }

    [Theory]
    [InlineData(100, 25)]
    [InlineData(300, 25)]
    [InlineData(301, 25 * (1 - 1 / 300.0))]
    [InlineData(99, 25 * (1 - 1 / 300.0))]
    [InlineData(600, 0)]
    [InlineData(900, 0)]
    public void The_rate_outside_the_band_falls_off(double rate, double points) =>
        Assert.Equal(points, Part(Scores(Made.Metrics(("landing.rate", rate))).Landing, "rate").Points!.Value, 8);

    [Theory]
    [InlineData("landing.pitch", -0.1)]
    [InlineData("landing.pitch", 10.1)]
    [InlineData("landing.bank", -5.1)]
    [InlineData("landing.g", 1.51)]
    public void Each_attitude_limit_is_a_third(string key, double value) =>
        Assert.Equal(10, Part(Scores(Made.Metrics((key, value))).Landing, "attitude").Points!.Value, 8);

    [Fact]
    public void Flying_the_plan_loses_per_minute_and_per_thousand_feet()
    {
        var (_, flight) = Scores(Made.Metrics(("flight.topOfClimb", 20.9), ("flight.topOfDescent", 100.9), ("flight.level", 32000)));
        // Climb 2 whole minutes, descent none, the level 2,000 ft off: two thousands begun beyond the 500.
        Assert.Equal(40 * (0.7 + 1 + 0.7) / 3, Part(flight, "plan").Points!.Value, 8);
        (_, flight) = Scores(Made.Metrics(("flight.level", null)));
        Assert.Equal(["levels"], Part(flight, "plan").Missing);
        (_, flight) = Scores(Made.Metrics(("flight.level", null), ("flight.topOfClimb", null)));
        Assert.Equal((null, "notRecorded"), (Part(flight, "plan").Points, Part(flight, "plan").Reason));
    }

    [Theory]
    [InlineData(128, 30)]
    [InlineData(134.4, 30)]
    [InlineData(160, 0)]
    [InlineData(147.2, 15)]
    public void Air_time_is_judged_against_the_expected_one(double airTime, double points) =>
        Assert.Equal(points, Part(Scores(Made.Metrics(("flight.airTime", airTime))).Flight, "airTime").Points!.Value, 8);

    [Fact]
    public void On_time_is_judged_only_with_a_schedule_offline()
    {
        var (_, flight) = Scores(Made.Metrics(("flight.offBlocksLate", 37.5), ("flight.onBlocksLate", -10)), Offline);
        Assert.Equal(15 * (0.5 + 1) / 2, Part(flight, "onTime").Points!.Value, 8);
        Assert.Equal(3, flight.Counted);
        foreach (var (scenario, reason) in new[]
        {
            (Tools.VamsysVatsim, "online"), (Tools.SimBriefVatsim, "online"), (Tools.SimBriefOffline, "noSchedule"), (Tools.JustFly, "noSchedule"),
        })
            Assert.Equal(reason, Part(Scores(Made.Metrics(), Offline with { On = Roles.Of(scenario) }).Flight, "onTime").Reason);
        (_, flight) = Scores(Made.Metrics(("flight.offBlocksLate", null)), Offline);
        Assert.Equal(["offBlocks"], Part(flight, "onTime").Missing);
    }

    [Fact]
    public void Without_a_plan_the_flight_has_no_number_and_nothing_measurable_gives_none()
    {
        var bare = Made.Metrics(("flight.airTimeExpected", null), ("flight.topOfClimbPlan", null), ("flight.topOfDescentPlan", null),
            ("flight.levelPlan", null));
        var (landing, flight) = Scores(bare, new(9, Roles.Of(Tools.JustFly), false));
        Assert.Equal(("none", null, 0, 4), (flight.State, flight.Number, flight.Counted, flight.Of));
        Assert.Equal("scored", landing.State);
    }

    [Fact]
    public void The_number_is_rescaled_from_unrounded_points_and_rounded_half_away_from_zero()
    {
        var draft = ScoreDraft.Current with { StableWeight = 1, RateWeight = 1, AttitudeWeight = 0 };
        var (landing, _) = FlightScores.From(Made.Metrics(("gate1000.speedChange", -12), ("gate500.speedChange", -1), ("landing.rate", 150)),
            Online, draft);
        // (0.5 + 1) of 2 is 75; 25 of 40 is 62.5, which goes up.
        Assert.Equal(75, landing.Number);
        (landing, _) = FlightScores.From(Made.Metrics(), Online, ScoreDraft.Current with { StableWeight = 30, RateWeight = 10, AttitudeWeight = 0 });
        Assert.Equal(63, landing.Number);
    }

    [Fact]
    public void Changing_the_draft_changes_the_score()
    {
        var (landing, _) = FlightScores.From(Made.Metrics(), Online, ScoreDraft.Current with { SpeedChangeKt = 20 });
        Assert.Equal(77, Scores(Made.Metrics()).Landing.Number);
        Assert.Equal(100, landing.Number);
        Assert.Equal("partsOnly", FlightScores.From(Made.Metrics(), Online, ScoreDraft.Current with { FlightsBeforeScore = 4 }).Landing.State);
    }

    [Fact]
    public void Landing_values_never_enter_the_flight_score_and_fuel_no_score()
    {
        var flight = Scores(Made.Metrics()).Flight.Number;
        foreach (var metric in Made.Metrics().Where(m => !m.Key.StartsWith("flight.")))
            Assert.Equal(flight, Scores(Made.Metrics((metric.Key, metric.Value is { } v ? v * 7 + 900 : null))).Flight.Number);
        var (landing, with) = Scores(Made.Metrics(("flight.fuelBurn", 99999)));
        Assert.Equal((77, 94), (landing.Number, with.Number));
    }

    [Fact]
    public void A_go_around_lowers_no_number()
    {
        // The same flight with and without a loop, on blocks 14 minutes late without it: the loop's three minutes
        // would cross the 15 minutes within which a time is on time.
        static Flown Fly(bool around)
        {
            var s = Script.TakeOff().Hold(60);
            if (around) s.Approach(1200).Stage(S.Climb).To(3000, 1800);
            s.Approach(500).Land().Stage(S.OnStand).Ground(5);
            return s.Done;
        }
        var (straight, looped) = (Fly(false), Fly(true));
        var scheduled = straight.Flight.Stages.Single(x => x.Stage == S.OnStand).At!.Value.AddMinutes(-14);
        var plan = Flown.Plan with { Times = Flown.Plan.Times with { SchedOut = Support.At(0), SchedIn = scheduled } };
        var (without, with) = (straight.Metrics(plan), looped.Metrics(plan));

        double? Late(IReadOnlyList<Metric> m) => m.Single(x => x.Key == "flight.onBlocksLate").Value;
        Assert.Equal(1, with.Single(x => x.Key == "approach.goArounds").Value);
        Assert.Equal(14, Late(without)!.Value, 1);
        Assert.Equal(Late(without)!.Value, Late(with)!.Value, 1);
        var (a, b) = Scores([.. without], Offline);
        var (c, d) = Scores([.. with], Offline);
        Assert.NotNull(a.Number);
        Assert.NotNull(b.Number);
        Assert.Equal((a.Number, b.Number), (c.Number, d.Number));
    }
}
