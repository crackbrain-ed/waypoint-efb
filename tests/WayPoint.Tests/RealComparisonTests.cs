using WayPoint.Core.Plugins.Contracts;
using System.Text.Json;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

public sealed class RealComparisonTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 18, 6, 41, 0, TimeSpan.Zero);

    private static RealTrackPoint P(int min, int alt) => new(T.AddMinutes(min), 1, 2, alt, 200);

    private static readonly RealFlightSummary Full = new("secretid", "XX972", null, "A320", "XA-XXX", "XEXA", "XEXB", T, T.AddMinutes(90),
        "27R", "09", 926, 5400);

    [Fact]
    public void The_air_time_fallback_leaves_out_taxi()
    {
        var made = RealComparison.Make(new FlownFacts(null, null, null, null, null, null), Full with { FlightTimeSeconds = null, TakeOff = null, Landed = null },
            [P(0, 0), P(10, 3000), P(70, 3000), P(80, 0)], T);
        Assert.Contains("the real flight 60 min", made.Lines.Single(l => l.Topic == "airTime").Words);
    }

    [Fact]
    public void Each_topic_says_both_sides_and_a_missing_side_is_named()
    {
        var track = new[] { P(0, 0), P(10, 20000), P(50, 20000), P(60, 100) };
        var made = RealComparison.Make(new FlownFacts(92, 500, 11, 9, "27R", "09"), Full, track, T);
        Assert.Equal(["airTime", "distance", "runway", "climb", "descent"], made.Lines.Select(l => l.Topic));
        Assert.Equal("Air time: yours 92 min, the real flight 90 min.", made.Lines[0].Words);
        Assert.Equal("Distance flown: yours 500 NM, the real flight 500 NM.", made.Lines[1].Words);
        var none = RealComparison.Make(new FlownFacts(null, null, null, null, null, null), null, null, T);
        Assert.All(none.Lines.Where(l => l.Topic != "runway"), l => Assert.EndsWith("yours not recorded, the real flight's not known.", l.Words));
    }

    [Fact]
    public void Real_tops_come_from_the_track()
    {
        var (climb, descent) = RealComparison.Tops([P(0, 1000), P(10, 19700), P(50, 20000), P(58, 19600), P(60, 100)]);
        Assert.Equal((10, 2), (climb, descent));
    }

    [Fact]
    public void Words_hold_no_time_of_day_position_id_or_real_runway()
    {
        var json = JsonSerializer.Serialize(RealComparison.Make(new FlownFacts(92, 500, 11, 9, "28L", "10"), Full, [P(0, 0), P(10, 20000), P(60, 0)], T).Lines);
        foreach (var leaked in new[] { "06:41", "XA-XXX", "secretid", "27R", "09," }) Assert.DoesNotContain(leaked, json);
        Assert.Contains("the plan names 28L and 10 (plan)", json);
    }

    private static string RunwayLine(double? landed, string? off = "06", string? on = "24") =>
        RealComparison.Make(new FlownFacts(null, null, null, null, off, on, landed), Full, null, T).Lines.Single(l => l.Topic == "runway").Words;

    [Fact]
    public void A_new_comparison_says_the_runway_landed_on_or_that_it_cant_be_told()
    {
        const string rest = " The real flight's runways show in its summary while it is kept.";
        Assert.Equal("You landed on runway 24; the plan names 06 and 24 (plan)." + rest, RunwayLine(240));
        Assert.Equal("wayPoint doesn't know which runway you landed on; the plan names 06 and 24 (plan)." + rest, RunwayLine(null));
        Assert.Equal("You landed on runway 06; the plan names 24 (plan)." + rest, RunwayLine(60, null));
        Assert.Equal("You landed on runway 24; the plan names none." + rest, RunwayLine(240, null, null));
    }

    [Theory]
    [InlineData(10, "01")]
    [InlineData(61, "06L")]
    [InlineData(242, "24C")]
    [InlineData(363, "36R")]
    [InlineData(0, null)]
    [InlineData(3, null)]
    [InlineData(-240, null)]
    [InlineData(244, null)]
    [InlineData(240.5, null)]
    [InlineData(370, null)]
    public void Only_the_code_of_a_runway_end_is_named(double code, string? name) =>
        Assert.StartsWith(name is null ? "wayPoint doesn't know which runway you landed on;" : $"You landed on runway {name};", RunwayLine(code));

    [Theory]
    [InlineData(92d, 88d)]
    [InlineData(92d, null)]
    [InlineData(null, 88d)]
    [InlineData(null, null)]
    [InlineData(0d, 999999d)]
    public void Risk_1_every_line_of_today_is_read_back_to_its_values(double? yours, double? real)
    {
        // The real side of each topic, from what the source gives.
        var full = Full with { FlightTimeSeconds = real * 60, DistanceKm = real * 1.852, TakeOff = null, Landed = null };
        var track = real is { } m and < 1000 ? new[] { P(0, 100), P((int)m, 20000), P((int)m * 2, 100) } : null;
        var lines = RealComparison.Make(new FlownFacts(yours, yours, yours, yours, null, null), full, track, T).Lines.Where(l => l.Topic != "runway").ToList();
        double? top = track is null ? null : real;
        Assert.Equal([new("airTime", yours, real, "min"), new("distance", yours, real, "NM"), new("climb", yours, top, "min"), new("descent", yours, top, "min")],
            lines.Select(RealComparison.Read));
    }

    /// <summary>The lines as the released versions wrote them: these words stand in the pilots' files.</summary>
    [Theory]
    [InlineData("airTime", "Air time: yours 92 min, the real flight 88 min.", 92d, 88d, "min")]
    [InlineData("distance", "Distance flown: yours 500 NM, the real flight's not known.", 500d, null, "NM")]
    [InlineData("airTime", "In the air: yours 92 min, the real flight 88 min.", 92d, 88d, "min")]
    [InlineData("airTime", "In the air: yours not recorded, the real flight 88 min.", null, 88d, "min")]
    [InlineData("distance", "Distance flown: yours 500 nm, the real flight 510 nm.", 500d, 510d, "NM")]
    [InlineData("distance", "Distance flown: yours not recorded, the real flight's not known.", null, null, "NM")]
    [InlineData("climb", "Time to top of climb: yours 11 min, the real flight's not known.", 11d, null, "min")]
    [InlineData("descent", "Time from top of descent: yours 9 min, the real flight 12 min.", 9d, 12d, "min")]
    [InlineData("airTime", "In the air: yours 92 min, the real flight can't tell.", 92d, null, "min")]
    [InlineData("distance", "Distance flown: yours can't tell, the real flight 510 nm.", null, 510d, "NM")]
    [InlineData("climb", "Time to top of climb: can't tell on either side.", null, null, "min")]
    public void Risk_1_a_line_of_a_released_version_is_read_back(string topic, string words, double? yours, double? real, string unit) =>
        Assert.Equal(new(topic, yours, real, unit), RealComparison.Read(new(topic, words)));

    public static TheoryData<string, string> OtherForms => new()
    {
        { "airTime", "Air time: the real flight 88 min, yours 92 min." },
        { "airTime", "Air time: yours 92 h, the real flight 88 h." },
        { "airTime", "Air time: yours 92 NM, the real flight 88 NM." },
        { "distance", "Distance flown: yours 500 km, the real flight 510 km." },
        { "airTime", "Air time: yours 92 88 min, the real flight 88 min." },
        { "airTime", "Air time: yours 92 min, the real flight 88 min, 3 more." },
        { "airTime", "Air time: yours <92 min, the real flight 88 min." },
        { "airTime", "<b>Air time</b>: yours 92 min, the real flight 88 min." },
        { "airTime", "Air time: yours " + new string('9', 2000) + " min, the real flight 88 min." },
        { "airTime", "Air time: yours 92 min, the real flight 88 min." + new string(' ', 2000) },
        // Each part is of a version, but never of the same one.
        { "airTime", "Air time: yours 92 min, the real flight can't tell." },
        { "distance", "Distance flown: yours 500 nm, the real flight 510 NM." },
        // The words of another topic, or of none.
        { "airTime", "Time to top of climb: yours 92 min, the real flight 88 min." },
        { "level", "Air time: yours 92 min, the real flight 88 min." },
        { "airTime", "air time: yours 92 min, the real flight 88 min." },
        { "airTime", "Air time: yours 92 min, the real flight 88 min" },
        { "airTime", "Air time: yours 92 min, the real flight 88 min.\n" },
        { "airTime", "Air time: yours 092 min, the real flight 88 min." },
        { "airTime", "Air time: yours -92 min, the real flight 88 min." },
        { "airTime", "Air time: yours 92.5 min, the real flight 88 min." },
        { "airTime", "Air time: yours \u0669\u0662 min, the real flight 88 min." },
        { "airTime", "" },
    };

    [Theory]
    [MemberData(nameof(OtherForms))]
    public void Risk_1_a_line_of_another_form_is_given_whole_and_makes_no_row(string topic, string words)
    {
        var table = RealTableView.Of(Kept(new ComparisonLine(topic, words)));
        Assert.Empty(table.Rows);
        Assert.Equal([words], table.Sentences);
    }

    private static TwinRecord Kept(params ComparisonLine[] lines) => new(T, "fr24", "found", null, "XA101", "A320", new(2026, 1, 10), "XEXA-XEXB",
        false, false, true, 1, new(lines, T));

    [Fact]
    public void The_table_has_the_rows_and_the_sentences_apart_and_no_runway()
    {
        var made = RealComparison.Make(new FlownFacts(92, 500, null, 9, "06", "24", 240), Full, null, T).Lines;
        var table = RealTableView.Of(Kept([.. made.Take(4), new("descent", "An older sentence.")]));
        Assert.Equal(("XA101", "A320", true), (table.Number, table.Type, table.Compared));
        Assert.Equal([new("airTime", 92, 90, "min"), new("distance", 500, 500, "NM"), new("climb", null, null, "min")], table.Rows);
        Assert.Equal(["An older sentence."], table.Sentences);
    }

    [Fact]
    public void A_flight_that_was_not_compared_says_so()
    {
        Assert.False(RealTableView.Of(null).Compared);
        var table = RealTableView.Of(Kept() with { Comparison = null });
        Assert.Equal(("XA101", false, 0, 0), (table.Number, table.Compared, table.Rows.Count, table.Sentences.Count));
    }

    [Fact]
    public void Risk_2_only_a_runway_line_in_old_words_is_made_anew()
    {
        ComparisonLine[] others =
        [
            new("runway", RunwayLine(null)), new("runway", "The runway you used can't tell; plan 06, 24 (plan)."),
            new("runway", "Then wayPoint doesn't record which runway you used."), new("airTime", "wayPoint doesn't record which runway you used"),
        ];
        Assert.Equal(others, RealComparison.Shown(others, 240, "06", "24", false));
        ComparisonLine[] old = [new("runway", "wayPoint doesn't record which runway you used; the plan names none. The real flight's runways show in its summary while it is kept.")];
        Assert.Equal(RunwayLine(240), RealComparison.Shown(old, 240, "06", "24", false).Single().Words);
        // A plan that can't be read now is not a plan that names none.
        Assert.Equal("You landed on runway 24. The real flight's runways show in its summary while it is kept.", RealComparison.Shown(old, 240, null, null, true).Single().Words);
        // What it said of the plan stays, also where the plan can't be read now.
        const string plan = "; the plan names 06 and 24 (plan). The real flight's runways show in its summary while it is kept.";
        ComparisonLine[] unknown = [new("runway", "The runway you landed on can't be told" + plan)];
        foreach (var unread in new[] { false, true })
        {
            Assert.Equal("wayPoint doesn't know which runway you landed on" + plan, RealComparison.Shown(unknown, null, null, null, unread).Single().Words);
            Assert.Equal("You landed on runway 24" + plan, RealComparison.Shown(unknown, 240, null, null, unread).Single().Words);
        }
    }
}

public sealed class DistanceProfileTests
{
    private static TrackRow Row(int s, double lon, double? alt = 1000) => new(s, Support.At(s), false, 0,
        Support.Ground() with { Latitude = 0, Longitude = lon, AltitudeFt = alt });

    [Fact]
    public void Flown_distance_sums_legs_and_a_jump_adds_none_and_breaks_the_line()
    {
        var line = DistanceProfile.Flown([Row(0, 0), Row(5, 0.01), Row(6, 10), Row(11, 10.01)]);
        Assert.Equal(5, line.Count);
        Assert.Equal(0.6, line[1].AlongNm, 0.1);
        Assert.Null(line[2].AltitudeFt);
        Assert.Equal(line[1].AlongNm, line[2].AlongNm);
        Assert.Equal(line[1].AlongNm + 0.6, line[^1].AlongNm, 0.1);
    }

    [Fact]
    public void Flown_is_thinned_to_at_most_the_limit_and_keeps_the_ends()
    {
        var rows = Enumerable.Range(0, 2000).Select(i => Row(i * 5, i * 0.001)).ToList();
        var line = DistanceProfile.Flown(rows, 400);
        Assert.Equal(400, line.Count);
        Assert.Equal(0, line[0].AlongNm);
        Assert.Equal(DistanceProfile.Flown(rows, 100000)[^1].AlongNm, line[^1].AlongNm);
    }

    [Fact]
    public void Real_comes_from_the_track()
    {
        var line = DistanceProfile.Real([new(Support.At(0), 0, 0, 0, 0), new(Support.At(5), 0, 0.01, 5000, 200)]);
        Assert.Equal((0, 5000), (line[0].AltitudeFt, line[1].AltitudeFt));
        Assert.Equal(0.6, line[1].AlongNm, 0.1);
    }

    [Fact]
    public void Plan_adds_airports_beyond_one_nm_and_not_those_at_the_first_fix()
    {
        static PlanSummary Of(double originLon) => new("r", null, Support.At(0), false, new("XEXA", 0, originLon), new("XEXB", 0, 1), null, null, null, null, null,
            new PlanTimesRaw(null, null, null, null, null, null), new PlanFuel(null, null, null), null, [new("A", 0, 0.2, 5000, null, null), new("B", 0, 0.8, 5000, null, null)]);
        var far = DistanceProfile.Plan(Of(0));
        Assert.Equal(4, far.Count);
        Assert.Equal(0, far[0].AltitudeFt);
        Assert.Equal(3, DistanceProfile.Plan(Of(0.2005)).Count);
    }
}
