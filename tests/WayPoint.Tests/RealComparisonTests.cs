using WayPoint.Core.Plugins.Contracts;
using System.Text.Json;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.RealWorld;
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
        Assert.Equal("In the air: yours 92 min, the real flight 90 min.", made.Lines[0].Words);
        Assert.Equal("Distance flown: yours 500 nm, the real flight 500 nm.", made.Lines[1].Words);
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
        Assert.Contains("plan 28L, 10 (plan)", json);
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
