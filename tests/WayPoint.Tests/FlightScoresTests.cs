using System.Text.Json;
using WayPoint.Core.Insights;
using WayPoint.Core.Session;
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
    private static readonly ScoreContext Offline = new(3, Roles.Of(Tools.VamsysOffline), true, "XTWN", PlaceCounts: true);
    private static readonly ScoreContext Online = new(3, Roles.Of(Tools.SimBriefVatsim), true, "XTWN", PlaceCounts: true);

    private static (ScoreView Landing, ScoreView Flight) Scores(List<Metric> metrics, ScoreContext? context = null) =>
        FlightScores.From(metrics, context ?? Online, ScoreDraft.Current);

    private static PartView Part(ScoreView score, string id) => score.Parts.Single(p => p.Id == id);

    [Fact]
    public void The_landing_and_the_flight_are_scored_from_the_parts_that_can_be_told()
    {
        var (landing, flight) = Scores(Made.Metrics());
        Assert.Equal(("landing", "scored", (int?)77, 3, 5), (landing.Id, landing.State, landing.Number, landing.Counted, landing.Of));
        Assert.Equal((17.5, 25d, 15d), (Part(landing, "stable").Points, Part(landing, "touchdown").Points, Part(landing, "attitude").Points));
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
        Assert.Empty(Part(landing, "attitude").Missing);
        Assert.Equal(["g"], Part(landing, "touchdown").Missing);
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
    public void Without_a_g_the_rate_outside_the_band_falls_off(double rate, double points) =>
        Assert.Equal(points, Part(Scores(Made.Metrics(("landing.rate", rate), ("landing.g", null))).Landing, "touchdown").Points!.Value, 8);

    [Theory]
    [InlineData("XTWN", 0.9, 25)]
    [InlineData("XTWN", 1.5, 25)]
    // Judged as it is shown.
    [InlineData("XTWN", 1.504, 25)]
    [InlineData("XTWN", 1.6, 15)]
    [InlineData("XTWN", 1.75, 0)]
    [InlineData("XTWN", 3d, 0)]
    [InlineData(null, 1.6, 15)]
    [InlineData("B738", 1.85, 12.5)]
    [InlineData("B738", 2.2, 0)]
    public void The_touchdown_is_judged_by_the_g_down_to_none_at_the_types_limit(string? type, double g, double points)
    {
        // The rate says nothing then, whether it is far off or not there.
        foreach (var rate in new double?[] { 150, 900, null })
        {
            var part = Part(Scores(Made.Metrics(("landing.g", g), ("landing.rate", rate)), Online with { Type = type }).Landing, "touchdown");
            Assert.Equal(points, part.Points!.Value, 8);
            Assert.Empty(part.Missing);
        }
    }

    [Fact]
    public void A_limit_under_the_end_of_good_gives_none_from_the_limit_on()
    {
        var limit = Touchdown.LimitOf("DH8C", 43000);
        Assert.Equal((1d, 0d, 0d), (Touchdown.Share(1.39, limit), Touchdown.Share(1.4, limit), Touchdown.Share(1.45, limit)));
    }

    [Fact]
    public void Risk_1_the_landing_weights_are_100_and_one_part_alone_reads_the_g()
    {
        var before = Scores(Made.Metrics()).Landing;
        Assert.Equal(100, before.Parts.Sum(p => p.Max));
        foreach (var g in new double?[] { 1.7, 5, null })
        {
            var after = Scores(Made.Metrics(("landing.g", g), ("landing.rate", 400))).Landing;
            var changed = before.Parts.Zip(after.Parts).Where(p => (p.First.Points, p.First.Reason, p.First.Missing.Count) != (p.Second.Points, p.Second.Reason, p.Second.Missing.Count));
            Assert.Equal(["touchdown"], changed.Select(p => p.First.Id));
        }
    }

    [Theory]
    // The numbers of the rule before the G: 17.5 of 35 for the gates, the rate against its band, pitch and bank a half each.
    [InlineData(150d, 4.5, 77)]
    [InlineData(360d, 4.5, 70)]
    [InlineData(700d, 4.5, 43)]
    [InlineData(150d, 11.0, 67)]
    [InlineData(null, 4.5, 65)]
    public void Risk_2_a_landing_without_a_g_scores_as_before(double? rate, double pitch, int number)
    {
        // Nothing recorded; a reading that can't be one counts as none.
        foreach (var g in new double?[] { null, 15 })
        {
            var landing = Scores(Made.Metrics(("landing.g", g), ("landing.rate", rate), ("landing.pitch", pitch))).Landing;
            Assert.Equal((number, rate is null ? 2 : 3), (landing.Number, landing.Counted));
            if (rate is null) Assert.Equal((null, "notRecorded"), (Part(landing, "touchdown").Points, Part(landing, "touchdown").Reason));
        }
    }

    [Fact]
    public void Risk_3_a_soft_landing_scores_no_more_than_a_good_one()
    {
        ScoreView Of(double g) => Scores(Made.Metrics(("landing.g", g))).Landing;
        Assert.Equal((25d, 25d), (Part(Of(1.05), "touchdown").Points, Part(Of(1.45), "touchdown").Points));
        Assert.Equal(Of(1.05).Number, Of(1.45).Number);
        Assert.Equal((true, true), (Touchdown.IsSoftOrGood("soft"), Touchdown.IsSoftOrGood("good")));
    }

    [Theory]
    [InlineData("landing.pitch", -0.1)]
    [InlineData("landing.pitch", 10.1)]
    [InlineData("landing.bank", -5.1)]
    public void Each_attitude_limit_is_a_half(string key, double value) =>
        Assert.Equal(7.5, Part(Scores(Made.Metrics((key, value))).Landing, "attitude").Points!.Value, 8);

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
        var (landing, flight) = Scores(bare, new(9, Roles.Of(Tools.JustFly), false, null));
        Assert.Equal(("none", null, 0, 4), (flight.State, flight.Number, flight.Counted, flight.Of));
        Assert.Equal("scored", landing.State);
    }

    [Fact]
    public void The_number_is_rescaled_from_unrounded_points_and_rounded_half_away_from_zero()
    {
        var draft = ScoreDraft.Current with { StableWeight = 1, TouchdownWeight = 1, AttitudeWeight = 0 };
        var (landing, _) = FlightScores.From(Made.Metrics(("gate1000.speedChange", -12), ("gate500.speedChange", -1), ("landing.rate", 150)),
            Online, draft);
        // (0.5 + 1) of 2 is 75; 25 of 40 is 62.5, which goes up.
        Assert.Equal(75, landing.Number);
        (landing, _) = FlightScores.From(Made.Metrics(), Online, ScoreDraft.Current with { StableWeight = 30, TouchdownWeight = 10, AttitudeWeight = 0 });
        Assert.Equal(63, landing.Number);
    }

    [Theory]
    // About: each limit is 150 ft wider.
    [InlineData(1500, 0, 1)]
    [InlineData(1000, 0, 1)]
    [InlineData(850, 0, 1)]
    [InlineData(600, 0, 0.5)]
    [InlineData(350, 0, 0)]
    [InlineData(-300, 0, 0)]
    [InlineData(2000, 0, 1)]
    [InlineData(2150, 0, 1)]
    [InlineData(2900, 0, 0.5)]
    [InlineData(3650, 0, 0)]
    [InlineData(5000, 0, 0)]
    // The sim's own place: the limits as they are.
    [InlineData(1000, 1, 1)]
    [InlineData(2000, 1, 1)]
    [InlineData(850, 1, 0.7)]
    [InlineData(750, 1, 0.5)]
    [InlineData(500, 1, 0)]
    [InlineData(2150, 1, 0.9)]
    [InlineData(2750, 1, 0.5)]
    [InlineData(3500, 1, 0)]
    public void Risk_5_aiming_is_full_between_its_limits_and_falls_evenly(double feet, double exact, double share)
    {
        var (landing, _) = Scores(Made.Metrics(("landing.point", feet), ("landing.exact", exact)));
        Assert.Equal(15 * share, Part(landing, "aiming").Points!.Value, 9);
        Assert.Equal((15d, 4), (Part(landing, "aiming").Max, landing.Counted));
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(30, 0, 1)]
    [InlineData(-30, 0, 1)]
    [InlineData(52.5, 0, 0.5)]
    [InlineData(75, 0, 0)]
    [InlineData(-200, 0, 0)]
    [InlineData(15, 1, 1)]
    [InlineData(-37.5, 1, 0.5)]
    [InlineData(60, 1, 0)]
    public void Risk_5_the_centreline_is_full_near_it_and_falls_evenly_to_both_sides(double feet, double exact, double share) =>
        Assert.Equal(10 * share, Part(Scores(Made.Metrics(("landing.centreline", feet), ("landing.exact", exact))).Landing, "centreline").Points!.Value, 9);

    [Fact]
    public void Risk_5_an_about_place_loses_no_point_within_its_own_error()
    {
        for (var off = -150; off <= 150; off += 10)
            foreach (var at in new[] { 1000, 1500, 2000 })
                Assert.Equal(15, Part(Scores(Made.Metrics(("landing.point", at + off), ("landing.exact", 0))).Landing, "aiming").Points);
        for (var off = -30; off <= 30; off++)
            Assert.Equal(10, Part(Scores(Made.Metrics(("landing.centreline", off), ("landing.exact", 0))).Landing, "centreline").Points);
    }

    [Fact]
    public void Risk_5_a_flight_from_before_has_the_same_score_with_and_without_a_runway()
    {
        var random = new Random(16);
        for (var i = 0; i < 300; i++)
        {
            (string, double?)[] same = [("landing.g", 0.9 + random.NextDouble()), ("landing.bank", random.Next(0, 9)), ("gate1000.speedChange", random.Next(-9, 3))];
            var context = Online with { PlaceCounts = false, EarlierOnType = random.Next(0, 6) };
            var (bare, _) = Scores(Made.Metrics(same), context);
            var (placed, _) = Scores(Made.Metrics([.. same, ("landing.point", random.Next(-3, 60) * 100), ("landing.centreline", random.Next(-20, 20) * 10), ("landing.exact", i % 2)]), context);
            Assert.Equal((bare.Number, bare.State, bare.Counted, bare.Of), (placed.Number, placed.State, placed.Counted, placed.Of));
            Assert.Equal((3, "before1016", "before1016"), (placed.Counted, Part(placed, "aiming").Reason, Part(placed, "centreline").Reason));
            // The rule of 1.0.15: the three parts it had, of the 75 points they have.
            var had = placed.Parts.Take(3).Sum(p => p.Points!.Value) / 75 * 100;
            Assert.Equal(placed.State == "scored" ? (int)Math.Round(Math.Round(had, 9), MidpointRounding.AwayFromZero) : null, placed.Number);
        }
    }

    [Fact]
    public void The_place_counts_from_the_moment_on_and_not_where_the_moment_is_not_known()
    {
        var since = Books.Day0;
        Assert.True(ScoreContext.Counts(since, since));
        Assert.True(ScoreContext.Counts(since.AddMilliseconds(1), since));
        Assert.False(ScoreContext.Counts(since.AddMilliseconds(-1), since));
        Assert.False(ScoreContext.Counts(since, null));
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

    // The page's reasons are held against these points in stage/insights/beside.test.ts.
    [Fact]
    public void The_parts_at_and_beside_their_limits_are_what_the_page_has_its_reasons_for()
    {
        (string Part, string? Type, (string, double?)[] Changes)[] all =
        [
            .. Each("stable", "gate1000.speedChange", 5, -5, 5.04, -5.04, 7), .. Each("stable", "gate1000.speedSpread", 10, 10.04), .. Each("stable", "gate1000.sink", 1000, 1000.4),
            .. Each("stable", "gate1000.sinkSpread", 400, 400.4), .. Each("stable", "gate1000.glideSlope", 0.5, -0.504), .. Each("stable", "gate1000.localiser", -0.5, 0.504),
            .. Each("touchdown", "landing.g", 1.5, 1.504, 1.51, 1.74, 1.75), .. Each("touchdown", "landing.g", 1.51, 2.59, 2.6).Select(c => c with { Type = "A320" }),
            .. Each("touchdown", "landing.rate", 100, 99.6, 300, 300.4, 599.6, 600).Select(c => c with { Changes = [("landing.g", null), .. c.Changes] }),
            .. Each("attitude", "landing.pitch", 0, -0.04, 10, 10.04), .. Each("attitude", "landing.bank", 5, -5.04),
            .. Each("aiming", "landing.point", 1000, 999.6, 990, 500, 500.4, 510, 2000, 2000.4, 2010, 3490, 3499.6, 3500), .. Each("centreline", "landing.centreline", 15, -20, 55, -60),
            .. Each("aiming", "landing.point", 900, 800, 400, 300, 2100, 2200, 3600, 3700).Select(About), .. Each("centreline", "landing.centreline", 30, -40, 70, -80).Select(About),
        ];
        var draft = ScoreDraft.Current;
        StageSnapshotTests.Matches("scores", "limits", JsonSerializer.SerializeToNode(new
        {
            Limits = LimitsView.Of(draft), Band = new BandView(draft.BandFromFpm, draft.BandToFpm),
            Cases = all.Select(one =>
            {
                var metrics = Made.Metrics([("gate1000.speedChange", -1), ("landing.point", 1500), ("landing.centreline", 0), ("landing.exact", 1), .. one.Changes]);
                var g = Touchdown.Judge(metrics.Single(m => m.Key == "landing.g").Value, one.Type);
                return new
                {
                    Part = Part(Scores(metrics, Online with { Type = one.Type }).Landing, one.Part), Gates = one.Part == "stable" ? FlightScores.Gates(metrics, draft) : [],
                    Metrics = metrics.Where(m => m.Key.StartsWith(one.Part == "stable" ? "gate1000." : "landing.")).ToDictionary(m => m.Key, m => m.Value),
                    Touchdown = new { g.G, g.Word, Limit = g.G is null ? null : Touchdown.LimitOf(one.Type) },
                };
            }),
        }, Snapshot.Json)!);

        static IEnumerable<(string Part, string? Type, (string, double?)[] Changes)> Each(string part, string key, params double[] values) => values.Select(v => (part, (string?)null, new (string, double?)[] { (key, v) }));
        static (string Part, string? Type, (string, double?)[] Changes) About((string Part, string? Type, (string, double?)[] Changes) one) => one with { Changes = [("landing.exact", 0), .. one.Changes] };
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
