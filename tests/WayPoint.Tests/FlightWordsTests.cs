using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The lines the flight summary, the debrief and Insights share.</summary>
public class FlightWordsTests
{
    private static WordsView Words(List<Metric> metrics, double? block = 151, int? blockPlan = 150, double? track = 250) =>
        FlightWords.From(metrics, FlightScores.Gates(metrics, ScoreDraft.Current), block, blockPlan, track, ScoreDraft.Current);

    private static (string, double?) Steady => ("gate1000.speedChange", 2);

    [Fact]
    public void A_landing_in_the_band_after_a_stable_approach()
    {
        var words = Words(Made.Metrics(Steady, ("landing.windFrom", 220), ("landing.windSpeed", 12), ("flight.offBlocksLate", 2.2)));
        Assert.Equal("Landing in your band, headwind from the left.", words.Landing);
        Assert.Equal("Stable at 1,000 ft.", words.Stable);
        Assert.Equal("Off blocks 2 min late. Block time 1 min over plan.", words.Times);
        Assert.Equal("Air time 1 min under plan.", words.AirTime);
    }

    [Theory]
    [InlineData(99, "outside")]
    [InlineData(100, "in")]
    [InlineData(300, "in")]
    [InlineData(301, "outside")]
    public void The_band_is_the_one_insights_uses(double rate, string where) =>
        Assert.Equal($"Landing {where} your band.", Words(Made.Metrics(("landing.rate", rate))).Landing);

    [Theory]
    [InlineData(250, 12, "headwind")]
    [InlineData(300, 12, "headwind from the right")]
    [InlineData(340, 12, "crosswind from the right")]
    [InlineData(160, 12, "crosswind from the left")]
    [InlineData(100, 12, "tailwind from the left")]
    [InlineData(70, 12, "tailwind")]
    [InlineData(70, 2, "hardly any wind")]
    public void The_wind_is_said_from_the_ground_track(double from, double speed, string wind) =>
        Assert.Equal($"Landing in your band, {wind}.", Words(Made.Metrics(("landing.windFrom", from), ("landing.windSpeed", speed))).Landing);

    [Fact]
    public void The_side_is_right_across_north() => Assert.Equal("Landing in your band, headwind from the left.",
        Words(Made.Metrics(("landing.windFrom", 330), ("landing.windSpeed", 12)), track: 10).Landing);

    [Fact]
    public void Without_a_track_the_wind_is_left_out() => Assert.Equal("Landing in your band.",
        Words(Made.Metrics(("landing.windFrom", 330), ("landing.windSpeed", 12)), track: null).Landing);

    [Theory]
    [InlineData("speedChange", -14, "speed moved by 14 kt")]
    [InlineData("speedSpread", 12, "speed varied by 12 kt")]
    [InlineData("sink", 1180, "sinking at 1,180 ft/min")]
    [InlineData("sinkSpread", 520, "sink rate varied by 520 ft/min")]
    [InlineData("flapsOff", 1, "flaps not yet set for landing")]
    [InlineData("gear", 0, "gear not down")]
    [InlineData("glideSlope", 0.8, "off the glide path")]
    [InlineData("localiser", -0.8, "off the centreline")]
    public void Not_yet_stable_names_the_first_check_that_failed(string key, double value, string why)
    {
        var words = Words(Made.Metrics(Steady, ($"gate1000.{key}", value)));
        Assert.Equal($"Not yet stable at 1,000 ft: {why}.", words.Stable);
    }

    [Fact]
    public void What_was_not_recorded_is_left_out()
    {
        var words = Words(Made.Metrics(("landing.rate", null), ("gate1000.speedChange", null), ("flight.offBlocksLate", null),
            ("flight.airTime", null)), block: null);
        Assert.Equal(new WordsView(null, null, null, null), words);
        Assert.Equal("Block time as planned.", Words(Made.Metrics(("flight.offBlocksLate", null)), 150.2).Times);
        Assert.Equal("Off blocks on time.", Words(Made.Metrics(), blockPlan: null).Times);
    }

    [Fact]
    public void Figures_are_rounded_in_one_place()
    {
        Assert.Equal("1,180 ft/min", FlightWords.Rate(1179.6));
        Assert.Equal("1.42 G", FlightWords.G(1.418));
    }

    [Fact]
    public void The_track_is_that_of_the_last_miles()
    {
        // Flown east along the equator, then the touchdown; a lone position tells no direction.
        var rows = Enumerable.Range(0, 60).Select(i => new TrackRow(i, At(i), false, 0,
            new SimSample { Latitude = 0, Longitude = i * 0.001, AltitudeFt = 1000 - i * 10 })).ToList();
        Assert.Equal(90, FlightWords.TrackAtTouchdown(rows, At(59))!.Value, 1);
        Assert.Null(FlightWords.TrackAtTouchdown(rows.Take(1).ToList(), At(0)));
        Assert.Null(FlightWords.TrackAtTouchdown(rows, null));
    }
}
