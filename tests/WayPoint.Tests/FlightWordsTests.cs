using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The lines the flight summary, the debrief and Insights share.</summary>
public class FlightWordsTests
{
    private static WordsView Words(List<Metric> metrics, double? block = 151, int? blockPlan = 150, double? track = 250, double? late = 2.2) =>
        FlightWords.From(metrics, FlightScores.Gates(metrics, ScoreDraft.Current), late, block, blockPlan, track, ScoreDraft.Current);

    private static (string, double?) Steady => ("gate1000.speedChange", 2);

    [Fact]
    public void A_landing_in_the_band_after_a_stable_approach()
    {
        var words = Words(Made.Metrics(Steady, ("landing.windFrom", 220), ("landing.windSpeed", 12)));
        Assert.Equal("Landing in your band, headwind from the left.", words.Landing);
        Assert.Equal("Stable at 1,000 ft.", words.Stable);
        Assert.Equal("Off blocks 2 min late. Block time 1 min over plan.", words.Times);
        Assert.Equal("Air time 1 min under plan.", words.AirTime);
    }

    [Theory]
    [InlineData(99, "outside")]
    [InlineData(100, "in")]
    [InlineData(300, "in")]
    [InlineData(300.4, "in")]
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
    [InlineData("localiser", -0.8, "off the localiser")]
    public void Not_yet_stable_names_the_first_check_that_failed(string key, double value, string why)
    {
        var words = Words(Made.Metrics(Steady, ($"gate1000.{key}", value)));
        Assert.Equal($"Not yet stable at 1,000 ft: {why}.", words.Stable);
    }

    [Fact]
    public void What_was_not_recorded_is_left_out()
    {
        var words = Words(Made.Metrics(("landing.rate", null), ("gate1000.speedChange", null), ("gate500.speedChange", null),
            ("flight.airTime", null)), block: null, late: null);
        Assert.Equal(new WordsView(null, null, null, null), words);
        Assert.Equal("Block time as planned.", Words(Made.Metrics(), 150.2, late: null).Times);
        Assert.Equal("Off blocks on time.", Words(Made.Metrics(), blockPlan: null, late: 0.4).Times);
    }

    [Fact]
    public void The_lower_gate_is_said_where_it_matters()
    {
        Assert.Equal("Stable at 1,000 ft, no longer at 500 ft: speed moved by 9 kt.", Words(Made.Metrics(Steady, ("gate500.speedChange", -9))).Stable);
        Assert.Equal("Stable at 500 ft.", Words(Made.Metrics(("gate1000.speedChange", null))).Stable);
        Assert.Equal("Not yet stable at 1,000 ft: off the glide path and the localiser.",
            Words(Made.Metrics(Steady, ("gate1000.glideSlope", 0.8), ("gate1000.localiser", 0.8))).Stable);
    }

    [Fact]
    public void What_the_air_time_leaves_out_is_said_and_a_time_flown_faster_is_not()
    {
        Assert.Equal("Air time 1 min under plan. The go-around's 15 min are not counted.", Words(Made.Metrics(("flight.goAroundTime", 15))).AirTime);
        var fast = Made.Metrics().Select(m => m.Key == "flight.airTime"
            ? new Metric(m.Key, null, null, Confidence.CantTell, Reasons.SimRate, m.Method, m.Sources) : m).ToList();
        Assert.Equal((null, "Off blocks 2 min late."), (Words(fast).AirTime, Words(fast).Times));
    }

    [Fact]
    public void A_damaged_figure_leaves_its_line_out() => Assert.Equal((null, "Block time 1 min over plan.", null),
        (Words(Made.Metrics(("landing.rate", -1e300)), late: -1e300).Landing, Words(Made.Metrics(), late: 1e300).Times,
            Words(Made.Metrics(("flight.airTime", 1e300))).AirTime));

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
        // Still turning onto the runway inside the last mile.
        var turning = rows.Select((r, i) => r with { Sample = r.Sample with { Latitude = Math.Max(0, 50 - i) * 0.001 } }).ToList();
        Assert.Null(FlightWords.TrackAtTouchdown(turning, At(59)));
    }

    [Theory]
    [InlineData(150d, 2d, "Landing in your band.", "Stable at 1,000 ft.")]
    [InlineData(420d, 2d, "Landing outside your band.", "Stable at 1,000 ft.")]
    [InlineData(60d, -30d, "Landing outside your band.", "Not yet stable at 1,000 ft: speed moved by 30 kt.")]
    [InlineData(null, 2d, null, "Stable at 1,000 ft.")]
    public void The_summary_says_what_the_debrief_says_and_judges_no_landing(double? rate, double change, string? landing, string stable)
    {
        var words = Words(Made.Metrics(("landing.rate", rate), ("gate1000.speedChange", change), ("gate500.speedChange", 0)));
        var summary = FlightWords.Summary(words, true, null, null)!;
        string? Line(string kind) => summary.Lines.FirstOrDefault(l => l.Id == kind)?.Text;
        Assert.Equal((landing, stable), (words.Landing, words.Stable));
        Assert.Equal((landing, stable, words.Times), (Line("landing"), Line("stable"), Line("times")));
        // The band is where Insights draws it, so a flight can't be in it on one page and outside on another.
        if (rate is { } fpm) Assert.Equal(Milestones.InBand(fpm, ScoreDraft.Current), words.Landing == "Landing in your band.");
        Assert.All(summary.Lines, l => Assert.DoesNotMatch(@"(?i)\b(soft|firm|hard|normal|good|bad)\b", l.Text));
    }

    /// <summary>An older flight may have its weather from a program whose plugin is gone.</summary>
    [Theory]
    [InlineData("Active Sky", "No thunderstorms in Active Sky's last report.", "Thunderstorms in Active Sky", "Recorded flight, plan, Active Sky")]
    [InlineData(null, "No thunderstorms in the last report of the sim's weather program.", "Thunderstorms in the sim's weather program", "Recorded flight, plan, the sim's weather program")]
    public void The_weather_program_is_told_by_its_name_or_in_plain_words_and_never_by_its_id(string? name, string line, string row, string foot)
    {
        var kept = new WayPoint.Core.Recording.BriefingRecord { Storms = new(At(0), At(60)), Report = new("activeSky", At(0), null, false, null) };
        var summary = FlightWords.Summary(new(null, null, null, null), true, kept, null, _ => name)!;
        Assert.Equal((line, row, foot), (summary.Lines.Single(l => l.Id == "storms").Text, summary.Rows.Single(r => r.Id == "storms").Name, summary.Foot));
    }

    /// <summary>Rough air is said as "told and met" has it: a strong turn there makes none.</summary>
    [Theory]
    [InlineData(false, null, "No turbulence near XAAAC.", "None")]
    [InlineData(true, 1.41, "Turbulence near XAAAC: up to 1.41 G at 10:01Z.", "1.41 G at 10:01Z")]
    public void The_turbulence_that_was_told_is_said_as_it_was_met(bool came, double? peak, string line, string row)
    {
        var kept = new BriefingRecord { Rough = new("XAAAC", At(0), At(600)) };
        var strongest = peak is { } g ? new TrackRow(1, At(60), false, 0, new SimSample { PeakG = g }) : null;
        var summary = FlightWords.Summary(new(null, null, null, null), true, kept, new(came, strongest))!;
        Assert.Equal((line, row), (summary.Lines.Single().Text, summary.Rows.Single().Value));
        Assert.Null(FlightWords.Summary(new(null, null, null, null), true, kept, null));
    }

    [Fact]
    public void Nothing_recorded_makes_no_summary() =>
        Assert.Null(FlightWords.Summary(new(null, null, null, null), true, null, null));
}
