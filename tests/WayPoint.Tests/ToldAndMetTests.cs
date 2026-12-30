using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>What was told against what came. Every flight here goes east along 35° south, a second for each 0.001° of longitude.</summary>
public class ToldAndMetTests
{
    private const string Mine = "900000001";
    private static readonly PlanSummary Base = Flown.Plan;

    private static double Lon(double second) => -25 + 0.001 * (second + 1);
    private static PlanFix Fix(string ident, double second, double lat = -35, double? from = 270, double? kt = 30) =>
        new(ident, lat, Lon(second), 20000, second, 0) { WindFromDeg = from, WindSpeedKt = kt };
    /// <summary>From the first second of a flight to its last, straight.</summary>
    private static PlanSummary PlanOf(Flown flown, params PlanFix[] fixes)
    {
        var last = (flown.Rows[^1].At - At(0)).TotalSeconds;
        return Base with
        {
            RequestId = Mine, Origin = Base.Origin with { Lat = -35, Lon = Lon(0) }, Destination = Base.Destination with { Lat = -35, Lon = Lon(last) },
            Fixes = fixes.Length > 0 ? fixes : [Fix("AAA", 200), Fix("BBB", last - 100)],
        };
    }

    /// <summary>Up, 1,000 seconds or so of cruise in which <paramref name="on"/> happens, and down.</summary>
    private static Flown Fly(Action<Script>? on = null, double peak = 1)
    {
        var s = Script.TakeOff().To(20000, 2000).Hold(600);
        on?.Invoke(s);
        s.Hold(400).To(3400, 2000).Stage(S.Approach).Approach(520);
        s.Base = s.Base with { PeakG = peak };
        return s.Land().Done;
    }
    /// <summary>Level flight begins about here.</summary>
    private const int Cruise = 800;

    private static readonly ToldAtLanding AllRead = new(At(0), true, true);
    private static BriefingRecord Briefing => new() { AtLanding = AllRead };

    private static Metric Told(Flown flown, string key, BriefingRecord? briefing, PlanSummary? plan = null, bool noPlan = false) =>
        FlightMetrics.From(flown.Flight, flown.Rows, flown.Events, noPlan ? null : plan ?? PlanOf(flown), briefing: briefing).Single(m => m.Key == key);
    private static void Is(object expected, Metric m) => Assert.Equal(expected, m.Value is { } v ? (int)v : m.Reason!);

    private static DateTimeOffset Landing(Flown flown) => flown.Flight.Stages.Last().NoticedAt;

    // Storms at the landing.

    /// <summary>Risk 1: forecast unread, none told or told, against report unread, none reported or reported.</summary>
    [Theory]
    [InlineData("unread", null, "notRead", "notRead")]
    [InlineData("unread", false, "notRead", 0)]
    [InlineData("unread", true, "notRead", 1)]
    [InlineData("none", null, 0, "notRead")]
    [InlineData("none", false, 0, 0)]
    [InlineData("none", true, 0, 1)]
    [InlineData("told", null, 1, "notRead")]
    [InlineData("told", false, 1, 0)]
    [InlineData("told", true, 1, 1)]
    [InlineData("old", null, "notKept", "notKept")]
    [InlineData("old", false, "notKept", 0)]
    [InlineData("old", true, "notKept", 1)]
    [InlineData("oldTold", null, 1, "notKept")]
    [InlineData("oldTold", false, 1, 0)]
    [InlineData("oldTold", true, 1, 1)]
    [InlineData("nothing", null, "notKept", "notKept")]
    public void Risk_1_storms_are_told_or_not_and_came_or_not_only_where_each_side_was_read(string forecast, bool? report, object told, object met)
    {
        var flown = Fly();
        var (landing, made) = (Landing(flown), Landing(flown).AddMinutes(-20));
        var briefing = forecast == "nothing" ? null : new BriefingRecord
        {
            Storms = forecast is "told" or "oldTold" ? new(landing.AddHours(-1), landing.AddHours(1)) : null,
            Report = report is { } storms ? new("weather", made, null, storms, null) : null,
            AtLanding = forecast is "old" or "oldTold" ? null : new(landing, forecast != "unread", true) { Report = report is null ? null : new(made, made, "XEXB") },
        };
        Is(told, Told(flown, "told.storm", briefing));
        Is(met, Told(flown, "met.storm", briefing));
    }

    private static BriefingRecord Stormy(Flown flown, double fromMin, double toMin, double reportMin, bool storms = false, double offset = 0)
    {
        var landing = Landing(flown).ToOffset(TimeSpan.FromHours(offset));
        var made = landing.AddMinutes(reportMin);
        return new()
        {
            Storms = new(landing.AddMinutes(fromMin), landing.AddMinutes(toMin)), Report = new("weather", made, null, storms, null),
            AtLanding = AllRead with { Report = new(made.ToUniversalTime(), made, "XEXB") },
        };
    }

    [Fact]
    public void Storms_told_for_another_hour_are_not_told_for_the_landing_and_not_none_either()
    {
        var flown = Fly();
        Is("notKept", Told(flown, "told.storm", Stormy(flown, -120, -10, -20)));
        Is("notKept", Told(flown, "told.storm", Stormy(flown, 10, 120, -20)));
        // The last minute is not in it, the first one is.
        Is("notKept", Told(flown, "told.storm", Stormy(flown, -60, 0, -20)));
        Is(1, Told(flown, "told.storm", Stormy(flown, 0, 60, -20)));
    }

    /// <summary>The spell runs over midnight where its times are told, eleven hours ahead or behind.</summary>
    [Theory]
    [InlineData(-11)]
    [InlineData(0)]
    [InlineData(13)]
    public void A_spell_over_midnight_and_in_local_time_covers_the_same_landing(double offset)
    {
        var flown = Fly();
        var minutes = (Landing(flown).ToOffset(TimeSpan.FromHours(offset)).TimeOfDay).TotalMinutes;
        var briefing = Stormy(flown, -minutes - 30, 24 * 60 - minutes + 30, -20, offset: offset);
        Is(1, Told(flown, "told.storm", briefing));
        Is(0, Told(flown, "met.storm", briefing));
    }

    [Fact]
    public void A_report_of_another_time_or_of_another_plan_does_not_say_they_did_not_come()
    {
        var flown = Fly();
        // Made before the storms were to begin.
        Is("notRead", Told(flown, "met.storm", Stormy(flown, -10, 60, -20)));
        Is(1, Told(flown, "met.storm", Stormy(flown, -10, 60, -20, storms: true)));
        Is("notRead", Told(flown, "met.storm", Stormy(flown, -180, 60, -125)));
        Is(0, Told(flown, "met.storm", Stormy(flown, -180, 60, -115)));
        // The last report of the destination told no weather, or there was none: the one that is kept is another.
        var other = Stormy(flown, -180, 60, -50);
        Is("notRead", Told(flown, "met.storm", other with { AtLanding = AllRead }));
        Is("notRead", Told(flown, "met.storm", other with { AtLanding = AllRead with { Report = new(Landing(flown).AddMinutes(-20), null, "XEXB") } }));
        var said = other.Report!.At;
        Is(0, Told(flown, "met.storm", other with { AtLanding = AllRead with { Atis = new(null, said, true, new WayPoint.Core.Weather.WeatherReport(), [], []) } }));
    }

    [Fact]
    public void After_a_diversion_or_without_a_plan_or_a_landing_nothing_is_said_of_the_destinations_storms()
    {
        var flown = Fly();
        var briefing = Stormy(flown, -60, 60, -20, storms: true);
        var plan = PlanOf(flown);
        foreach (var key in new[] { "told.storm", "met.storm" })
        {
            Is(1, Told(flown, key, briefing));
            Is("otherWay", Told(flown, key, briefing, plan with { Destination = plan.Destination with { Lat = -35.5 } }));
            Is("placeUnsure", Told(flown, key, briefing, plan with { Destination = plan.Destination with { Lat = null } }));
            Is("noPlan", Told(flown, key, briefing, noPlan: true));
            Is("noTouchdown", Told(Script.TakeOff().Hold(100).Done, key, briefing));
        }
    }

    // Rough air.

    private static Script Peak(Script s, double g, int seconds)
    {
        s.Base = s.Base with { PeakG = g };
        s.Hold(seconds);
        s.Base = s.Base with { PeakG = 1 };
        return s;
    }

    /// <summary>Told for those seconds of the straight way, or for more of it.</summary>
    private static BriefingRecord Stretch(double from, double to, double? length = null, string? on = Mine) => Briefing with
    {
        Rough = new("AAA", At(from), At(to)) { On = on, FromNm = Miles(from), ToNm = Miles(length is { } more ? from + more : to) },
    };
    private static double Miles(double seconds) => Math.Max(0, Geo.DistanceNm(-35, Lon(0), -35, Lon(Math.Max(0, seconds))));

    /// <summary>Risk 1: warnings unread, none told or told, against a recording that shows it, shows none or has a gap.</summary>
    [Theory]
    [InlineData("unread", "rough", "notRead", 1)]
    [InlineData("unread", "calm", "notRead", 0)]
    [InlineData("unread", "gap", "notRead", "gap")]
    [InlineData("none", "rough", 0, 1)]
    [InlineData("none", "calm", 0, 0)]
    [InlineData("none", "gap", 0, "gap")]
    [InlineData("told", "rough", 1, 1)]
    [InlineData("told", "calm", 1, 0)]
    [InlineData("told", "gap", 1, "gap")]
    [InlineData("old", "rough", "notKept", 1)]
    [InlineData("old", "calm", "notKept", 0)]
    [InlineData("oldTold", "rough", 1, 1)]
    [InlineData("oldTold", "calm", 1, 0)]
    [InlineData("oldTold", "gap", 1, "gap")]
    [InlineData("nothing", "calm", "notKept", 0)]
    public void Risk_1_rough_air_is_told_or_not_and_came_or_not_only_where_each_side_was_read(string warnings, string air, object told, object met)
    {
        var at = 0;
        var flown = Fly(s => { at = s.T; if (air == "gap") s.Silence(60); else Peak(s, air == "rough" ? 1.35 : 1.1, 5); });
        var briefing = warnings switch
        {
            "nothing" => null,
            "told" => Stretch(at - 100, at + 100),
            "oldTold" => Stretch(at - 100, at + 100) with { AtLanding = null },
            "old" => new(),
            _ => new BriefingRecord { AtLanding = new(At(0), true, warnings != "unread") },
        };
        Is(told, Told(flown, "told.rough", briefing));
        Is(met, Told(flown, "met.rough", briefing));
    }

    [Fact]
    public void Risk_3_a_short_turn_a_hard_landing_and_what_is_below_1000_ft_are_no_rough_air()
    {
        Is(0, Told(Fly(s => Peak(s, 1.41, 2)), "met.rough", Briefing));
        Is(0, Told(Fly(peak: 1.8), "met.rough", Briefing));
        // Told up to the landing, which is a hard one.
        var hard = Fly(peak: 1.8);
        var down = (Landing(hard) - At(0)).TotalSeconds;
        Is(0, Told(hard, "met.rough", Stretch(down - 300, down + 30)));
        // The first minute after the take-off, and an approach given up at 200 ft.
        var s = new Script();
        s.Base = s.Base with { TouchdownVelocityFps = 1, TouchdownPitchDeg = 0, TouchdownBankDeg = 0 };
        s.Stage(S.TaxiOut).Ground(10).Stage(S.Climb);
        Peak(s, 1.4, 50).To(5000, 2000).To(2000).Stage(S.Approach).To(700);
        Peak(s, 1.5, 10).Stage(S.Climb).To(3400, 2000).Approach(520);
        Is(0, Told(s.Land().Done, "met.rough", Briefing));
    }

    /// <summary>Risk 3: the way flown and the climb show a turn or a pull that lasts. The G is what they ask for.</summary>
    [Fact]
    public void Risk_3_the_pilots_own_turn_and_pull_are_no_rough_air()
    {
        var at = 0;
        Flown Steep(double extra) => Turned(Fly(s => { at = s.T; Peak(s, 1.414 + extra, 60); }), at, at + 60);
        Is(0, Told(Steep(0), "met.rough", Briefing));
        Is(0, Told(Steep(0), "met.rough", Stretch(at - 60, at + 120, 65)));
        // The words of the debrief say the same: a gust after the turn is named, not the turn, which was stronger.
        var both = Turned(Fly(s => { at = s.T; Peak(Peak(s, 1.414, 60).Hold(30), 1.35, 1); }), at, at + 60);
        Assert.Equal((At(at + 90), 1.35), Strongest(both, Stretch(at - 60, at + 120)) is { } peak ? (peak.At, peak.Sample.PeakG!.Value) : default);
        Assert.Null(Strongest(Steep(0), Stretch(at - 60, at + 120)));
        // Both end before the landing, also where nobody saw the approach begin: the touchdown is no rough air.
        foreach (var gust in new[] { 1.35, 1 })
        {
            var hard = Fly(s => { at = s.T; Peak(s, gust, 1); }, 1.6);
            hard = hard with { Flight = hard.Flight with { Stages = hard.Flight.Stages.Where(r => r.Stage != S.Approach).ToList() } };
            var toTheEnd = Stretch(at - 60, (int)(hard.Rows[^1].At - At(0)).TotalSeconds + 60);
            Is(gust > 1 ? 1 : 0, Told(hard, "met.rough", toTheEnd));
            Assert.Equal(gust > 1 ? 1.35 : null, Strongest(hard, toTheEnd)?.Sample.PeakG);
        }
        // Rough air in the turn is still told, and what lies between is not guessed.
        Is(1, Told(Steep(0.4), "met.rough", Briefing));
        Is("placeUnsure", Told(Steep(0.2), "met.rough", Briefing));
        // The same G with the track straight on.
        Is(1, Told(Fly(s => Peak(s, 1.414, 60)), "met.rough", Briefing));

        // Eight seconds of 1.35 G in which the climb grows by 0.35 G all the time.
        var pull = Fly(s => { at = s.T; Peak(s, 1.35, 8); });
        var grows = 0.35 * 9.80665 / 0.00508;
        pull = pull with { Rows = pull.Rows.Select(r => r with { Sample = r.Sample with { VerticalSpeedFpm = r.Sample.VerticalSpeedFpm + grows * Math.Clamp((r.At - At(at - 1)).TotalSeconds, 0, 8) } }).ToList() };
        Is(0, Told(pull, "met.rough", Briefing));
        // Gusts go back and forth.
        var gusts = Fly(s => { at = s.T; Peak(s, 1.35, 8); }).Between(at, at + 8, s => s with { VerticalSpeedFpm = (int)(Math.Round(s.Longitude!.Value * 1000)) % 2 * 400 });
        Is(1, Told(gusts, "met.rough", Briefing));
        // Without the way flown nobody can tell.
        Is("placeUnsure", Told(Fly(s => { at = s.T; Peak(s, 1.4, 8); }).Between(at - 5, at + 12, s => s with { VerticalSpeedFpm = null }), "met.rough", Briefing));
    }

    private static TrackRow? Strongest(Flown flown, BriefingRecord briefing) =>
        ToldAndMet.Strongest(flown.Flight, flown.Rows, flown.Events, briefing.Rough!, PlanOf(flown));

    /// <summary>A turn of 45 degrees of bank at the speed the script flies, and from there on in the new direction.</summary>
    private static Flown Turned(Flown flown, double from, double to)
    {
        const double lat0 = -35 * Math.PI / 180;
        var metres = 0.001 * 60 * 1852 * Math.Cos(lat0);
        var (course, lat, lon) = (Math.PI / 2, -35d, 0d);
        List<TrackRow> rows = [];
        foreach (var row in flown.Rows)
        {
            var t = (row.At - At(0)).TotalSeconds;
            if (rows.Count == 0) lon = row.Sample.Longitude!.Value;
            else
            {
                if (t > from && t <= to) course += 9.80665 / metres;
                lat += metres * Math.Cos(course) / 60 / 1852;
                lon += metres * Math.Sin(course) / 60 / 1852 / Math.Cos(lat0);
            }
            rows.Add(row with { Sample = row.Sample with { Latitude = lat, Longitude = lon } });
        }
        return flown with { Rows = rows };
    }

    [Fact]
    public void Rough_air_nobody_told_of_takes_three_seconds_within_five_minutes_and_goes_from_the_first_to_the_last()
    {
        Is(0, Told(Fly(s => Peak(Peak(s, 1.3, 1).Hold(20), 1.5, 1)), "met.rough", Briefing));
        Is(0, Told(Fly(s => Peak(Peak(Peak(s, 1.4, 1).Hold(200), 1.5, 1).Hold(200), 1.4, 1)), "met.rough", Briefing));
        Is(0, Told(Fly(s => Peak(s, 1.29, 30)), "met.rough", Briefing));
        var at = 0;
        Is(1, Told(Fly(s => { at = s.T; Peak(Peak(Peak(s, 1.4, 1).Hold(148), 1.5, 1).Hold(149), 1.3, 1); }), "met.rough", Briefing));
        Is(0, Told(Fly(s => Peak(Peak(Peak(s, 1.4, 1).Hold(148), 1.5, 1).Hold(151), 1.3, 1)), "met.rough", Briefing));

        // Four seconds in five minutes, and three more much later.
        var flown = Fly(s => { at = s.T; Peak(Peak(Peak(s, 1.4, 1).Hold(99), 1.5, 2).Hold(98), 1.3, 1).Hold(400); Peak(s, 1.6, 3); });
        Assert.Equal([(At(at), At(at + 200), 1.5), (At(at + 601), At(at + 603), 1.6)], Weather(flown, Briefing).Stretches.Select(r => (r.From, r.To, r.PeakG)));
    }

    private static WeatherMet Weather(Flown flown, BriefingRecord briefing)
    {
        var view = WayPoint.Core.Recording.FlightFigures.From(flown.Rows, flown.Flight.Stages).View(flown.Flight);
        return ToldAndMet.Of(flown.Rows, new Timeline(flown.Rows, flown.Events), flown.Flight.Stages, briefing, PlanOf(flown), "noPlan", view.TakeOffAt, view.LandedAt,
            FinalApproach.From(flown.Rows, view.Touchdown!.At), "noTouchdown");
    }

    [Fact]
    public void One_second_is_enough_in_a_told_stretch_its_first_and_its_last_too()
    {
        var at = 0;
        var flown = Fly(s => { at = s.T; Peak(s, 1.35, 1); });
        Is(1, Told(flown, "met.rough", Stretch(at, at + 60)));
        Is(1, Told(flown, "met.rough", Stretch(at - 60, at)));
        Is(0, Told(flown, "met.rough", Stretch(at + 1, at + 60)));
        Is(0, Told(flown, "met.rough", Stretch(at - 60, at - 1)));
        Is(0, Told(flown, "met.rough", Briefing));
    }

    [Fact]
    public void A_told_stretch_that_was_calm_did_not_come_unless_it_was_rough_elsewhere()
    {
        var at = 0;
        var flown = Fly(s => { at = s.T; Peak(s, 1.35, 5); });
        // A second stretch that was told is not kept, so this may have been one.
        Is("notKept", Told(flown, "met.rough", Stretch(at + 60, at + 200)));
    }

    [Fact]
    public void A_told_stretch_that_was_never_flown_is_told_and_cant_be_met()
    {
        var flown = Fly();
        Is(1, Told(flown, "told.rough", Briefing with { RoughToldOn = Mine }));
        Is("notThere", Told(flown, "met.rough", Briefing with { RoughToldOn = Mine }));
    }

    /// <summary>Risk 1: a renewed plan without the warning doesn't take back what was told on the one before it.</summary>
    [Fact]
    public void Risk_1_a_warning_on_an_earlier_plan_is_never_none_told()
    {
        var flown = Fly();
        Is(1, Told(flown, "told.rough", Briefing with { RoughToldOn = "900000002" }));
        Is("notThere", Told(flown, "met.rough", Briefing with { RoughToldOn = "900000002" }));
        Is("notKept", Told(flown, "told.rough", Briefing with { RoughUnplacedOn = "900000002" }));
        Is(0, Told(flown, "told.rough", Briefing));
    }

    /// <summary>Risk 1: a minute of a long stretch says nothing of the rest, unless it came in that minute.</summary>
    [Fact]
    public void Risk_1_did_not_come_needs_most_of_the_told_stretch_flown()
    {
        var at = 0;
        var calm = Fly(s => at = s.T);
        Is("notThere", Told(calm, "met.rough", Stretch(at, at + 60, 600)));
        Is("notThere", Told(calm, "met.rough", Stretch(at, at + 300, 300 / 0.78)));
        Is(0, Told(calm, "met.rough", Stretch(at, at + 300, 300 / 0.83)));
        Is(1, Told(Fly(s => Peak(s.Hold(20), 1.35, 1)), "met.rough", Stretch(at, at + 60, 600)));
        // How long it was is not kept, or was of a plan before this one.
        Is("notKept", Told(calm, "met.rough", Stretch(at, at + 300, on: "900000002")));
        Is("notKept", Told(calm, "met.rough", Briefing with { Rough = new("AAA", At(at), At(at + 300)) }));
    }

    /// <summary>The plan's average wind is of its whole route: this says how much of it was flown.</summary>
    [Fact]
    public void The_share_of_the_plans_points_passed_says_whether_the_two_winds_are_of_the_same_way()
    {
        var flown = Fly();
        PlanFix[] fixes = [Fix("AAA", 300), Fix("BBB", 600, -35.8), Fix("CCC", 900, -35.8), Fix("DDD", 1200, from: null, kt: null), Fix("EEE", 1500)];
        Assert.Equal(0.5, Told(flown, "flight.windPassed", null, PlanOf(flown, fixes)).Value);
        Assert.Equal(1, Told(flown, "flight.windPassed", null, PlanOf(flown)).Value);
        Assert.Equal("noPlanWind", Told(flown, "flight.windPassed", null, PlanOf(flown, fixes[3])).Reason);
        Assert.Equal("noPlan", Told(flown, "flight.windPassed", null, noPlan: true).Reason);
    }

    [Fact]
    public void Off_the_planned_route_the_warnings_say_nothing_of_the_way_flown()
    {
        var flown = Fly(s => Peak(s, 1.35, 1));
        // Both airports and the way between them lie to the south of the way flown.
        PlanSummary Route(double miles)
        {
            var plan = PlanOf(flown, Fix("AAA", 200, -35 - miles / 60), Fix("BBB", 2000, -35 - miles / 60));
            return plan with { Origin = plan.Origin with { Lat = -35 - miles / 60 }, Destination = plan.Destination with { Lat = -35 - miles / 60 } };
        }
        Is(0, Told(flown, "told.rough", Briefing, Route(24)));
        Is("otherWay", Told(flown, "told.rough", Briefing, Route(26)));
        Is(1, Told(flown, "met.rough", Stretch(Cruise - 60, Cruise + 900), Route(24)));
        Is("notThere", Told(flown, "met.rough", Stretch(Cruise - 60, Cruise + 900), Route(26)));
    }

    [Fact]
    public void A_direct_between_two_points_of_the_plan_is_on_the_route_and_its_corners_are_not_the_told_stretch()
    {
        var flown = Fly();
        // Flown straight past three points 48 miles to the south.
        var plan = PlanOf(flown, Fix("AAA", 200), Fix("BBB", 600, -35.8), Fix("CCC", 1000, -35.8), Fix("DDD", 1400, -35.8), Fix("EEE", 1800));
        Is(0, Told(flown, "told.rough", Briefing, plan));
        // As long as no point left out lies more than 60 miles away.
        PlanSummary Bend(double miles) => PlanOf(flown, Fix("AAA", 200), Fix("BBB", 600, -35 - miles / 60), Fix("CCC", 1000, -35 - miles / 60), Fix("DDD", 1400, -35 - miles / 60), Fix("EEE", 1800));
        Is(0, Told(flown, "told.rough", Briefing, Bend(59)));
        Is("otherWay", Told(flown, "told.rough", Briefing, Bend(61)));
        // What was told for the part left out was not met.
        Is("notThere", Told(flown, "met.rough", Stretch(800, 1100), plan));
        // The same with no point where the direct begins.
        Is("otherWay", Told(flown, "told.rough", Briefing, plan with { Origin = plan.Origin with { Lat = -35.8 }, Fixes = [.. plan.Fixes.Skip(1).Take(3)], Destination = plan.Destination with { Lat = -35.8 } }));
    }

    /// <summary>Risk 1: the way out of the told stretch doesn't take back what came in it.</summary>
    [Fact]
    public void Risk_1_rough_air_in_the_told_stretch_came_also_when_the_route_was_left_later()
    {
        var at = 0;
        Flown Left(double from)
        {
            var flown = Fly(s => { at = s.T; Peak(s, 1.35, 1); });
            return flown.Between(at + from, at + 300, s => s with { Latitude = -36 });
        }
        Is(1, Told(Left(100), "met.rough", Stretch(at - 60, at + 200)));
        // It was off the route in that second.
        Is("notThere", Told(Left(-30), "met.rough", Stretch(at - 60, at + 200)));
    }

    [Fact]
    public void A_gap_a_raised_rate_slew_and_a_pause_never_make_rough_air_and_only_the_pause_leaves_none()
    {
        foreach (var (reason, change) in new (string, Action<Script>)[]
        {
            ("gap", s => s.Silence(30)),
            ("simRate", s => { s.Base = s.Base with { SimRate = 2, PeakG = 1.6 }; s.Hold(5); s.Base = s.Base with { SimRate = 1, PeakG = 1 }; }),
            ("slew", s => { s.Base = s.Base with { Slew = true, PeakG = 1.6 }; s.Hold(5); s.Base = s.Base with { Slew = false, PeakG = 1 }; }),
        })
        {
            var at = 0;
            var flown = Fly(s => { at = s.T; change(s); });
            Is(reason, Told(flown, "met.rough", Briefing));
            Is(reason, Told(flown, "met.rough", Stretch(at - 60, at + 60)));
            // What was told for another time was recorded whole.
            Is(0, Told(flown, "met.rough", Stretch(at - 200, at - 60)));
            // It came, whatever is missing elsewhere.
            Is(1, Told(Fly(s => { change(s); Peak(s.Hold(20), 1.35, 3); }), "met.rough", Briefing));
        }
        var paused = Fly(s => { var from = s.T; Peak(s, 1.7, 10); s.PausedBetween(from, from + 10); });
        Is(0, Told(paused, "met.rough", Briefing));
        // The jolt as the sim goes on is the peak of the first row after it, not a second of the flight.
        Is(0, Told(Fly(s => { for (var i = 0; i < 3; i++) { s.Silence(5); Peak(s, 1.6, 1).Hold(20); } }), "met.rough", Briefing));
    }

    [Fact]
    public void Without_a_peak_a_take_off_or_an_approach_from_1000_ft_none_is_not_said()
    {
        var flown = Fly();
        Is("notRecorded", Told(flown.With(s => s with { PeakG = null }), "met.rough", Briefing));
        Is("notRecorded", Told(flown.Between(Cruise, Cruise + 30, s => s with { PeakG = null }), "met.rough", Briefing));
        Is(0, Told(flown.Between(Cruise, Cruise + 3, s => s with { PeakG = null }), "met.rough", Briefing));
        Is("noTouchdown", Told(Script.TakeOff().Hold(300).Done, "met.rough", Briefing));
        var late = new Script { Feet = 15000 };
        late.Base = late.Base with { TouchdownVelocityFps = 1, TouchdownPitchDeg = 0, TouchdownBankDeg = 0 };
        Is("noTakeOff", Told(late.Stage(S.Descent).To(3400, 2000).Approach(520).Land().Done, "met.rough", Briefing));
        // A stretch that was told before the recording began.
        Is("gap", Told(late.Done, "met.rough", Stretch(-300, 100)));
    }

    // The wind on the way.

    private static IReadOnlyList<WindPoint> Wind(Flown flown, PlanSummary plan) =>
        ToldAndMet.WindAlong(plan, flown.Rows, At(10), flown.Rows[^1].At);

    [Fact]
    public void Risk_2_after_a_shortcut_only_the_points_passed_within_25_nm_are_compared()
    {
        var flown = Fly().With(s => s with { WindSpeedKt = Math.Round((s.Longitude!.Value + 25) * 1000) / 100 });
        // Three points of a detour are left out. The last of them lies 24.9 and 25.1 miles off.
        PlanSummary Plan(double miles) => PlanOf(flown, Fix("AAA", 300), Fix("BBB", 600, -35.8), Fix("CCC", 900, -35.8), Fix("DDD", 1200, -35 - miles / 60), Fix("EEE", 1500));
        var points = Wind(flown, Plan(25.1));
        Assert.Equal(["AAA", "BBB", "CCC", "DDD", "EEE"], points.Select(p => p.Ident));
        Assert.Equal([At(300), null, null, null, At(1500)], points.Select(p => p.At));
        Assert.Equal([3.01, null, null, null, 15.01], points.Select(p => p.MetKt is { } kt ? Math.Round(kt, 2) : (double?)null));
        Assert.All(points, p => Assert.NotNull(p.ToldKt));
        Assert.Equal(At(1200), Wind(flown, Plan(24.9))[3].At);
    }

    [Fact]
    public void A_point_left_out_on_the_way_there_and_near_the_way_back_keeps_no_other_point_from_being_compared()
    {
        // Out for 900 seconds and back again.
        var flown = Fly();
        flown = flown with { Rows = flown.Rows.Select((r, i) => r with { Sample = r.Sample with { Longitude = Lon(i <= 900 ? i : 1800 - i), WindFromDeg = 270, WindSpeedKt = 20 } }).ToList() };
        // XXX lies by the start and is on the plan after AAA: passed only on the way back.
        var plan = PlanOf(flown, Fix("AAA", 500), Fix("XXX", -800), Fix("BBB", 600), Fix("CCC", 850), Fix("DDD", 100));
        var points = Wind(flown, plan);
        Assert.Equal([At(500), null, At(600), At(850), At(1700)], points.Select(p => p.At));
        // From behind on the way out, from ahead on the way back.
        Assert.Equal([20d, null, 20, 20, -20], points.Select(p => p.MetKt is { } kt ? Math.Round(kt) : (double?)null));
    }

    /// <summary>The rows that are left out on the way hold no nearer one: on a track that bends, stands and jumps.</summary>
    [Fact]
    public void The_nearest_row_is_the_one_a_look_at_every_row_finds()
    {
        var flown = Fly();
        flown = flown with
        {
            Rows = flown.Rows.Select((r, i) => r with
            {
                Sample = r.Sample with { Latitude = -35 + 0.9 * Math.Sin(i / 170d), Longitude = -25 + 2.5 * Math.Sin(i / 700d) + (i > 1500 ? 0.8 : 0), WindFromDeg = 270, WindSpeedKt = 20 },
            }).ToList(),
        };
        var random = new Random(5);
        var passed = 0;
        for (var n = 0; n < 200; n++)
        {
            var fix = new PlanFix("AAA", -36.2 + 2.4 * random.NextDouble(), -25.5 + 4.5 * random.NextDouble(), 20000, 100, 0);
            var nearest = flown.Rows.Where(r => r.At >= At(10)).MinBy(r => Geo.DistanceNm(r.Sample.Latitude!.Value, r.Sample.Longitude!.Value, fix.Lat, fix.Lon))!;
            var near = Geo.DistanceNm(nearest.Sample.Latitude!.Value, nearest.Sample.Longitude!.Value, fix.Lat, fix.Lon) <= ToldAndMet.PassedNm;
            Assert.Equal(near ? nearest.At : null, Assert.Single(Wind(flown, PlanOf(flown, fix))).At);
            if (near) passed++;
        }
        Assert.InRange(passed, 20, 180);
    }

    /// <summary>The minutes of a flight have the plan's wind, the rough air and what was told of it from here, and by no rule of their own.</summary>
    [Fact]
    public void The_minutes_of_a_flight_have_the_wind_and_the_rough_air_that_are_found_here()
    {
        var at = 0;
        var flown = Fly(s => { at = s.T; Peak(s, 1.352, 10); });
        MomentsView Of(BriefingRecord? briefing, PlanSummary plan) => FlightMoments.Of(Books.Row(0), flown.Flight, plan, false, briefing, flown.Rows, flown.Events);
        // On the way over AAA the wind was told from behind, over BBB from ahead. The one that is nearer counts, and none beyond 25 miles.
        var plan = PlanOf(flown, Fix("AAA", 300), Fix("BBB", 900, from: 90, kt: 20));
        var calm = Of(Briefing, plan);
        Assert.Equal([null, 30, 30, -20, -20, null], new[] { 0, 5, 9, 11, 23 }.Select(m => calm.Rows.Single(r => r.Minute == m).Plan).Append(calm.Rows[^1].Plan));
        Assert.Equal((At(0), 20d, 0d), (calm.From, calm.Rows[9].Along, calm.Rows[9].Across));

        double Minute(int second) => Math.Round(second / 60d, 1, MidpointRounding.AwayFromZero);
        RoughMoments Rough(BriefingRecord? briefing) => Of(briefing, PlanOf(flown)).Rough;
        var none = Rough(Briefing);
        Assert.Equal(new RoughMet(Minute(at), Minute(at + 9), 1.35, new(0, null)), Assert.Single(none.Met));
        Assert.Equal((null, 0d, 1d), (none.Stretch, none.Told.Value, none.Came.Value));
        var told = Rough(Stretch(at - 60, at + 60));
        Assert.Equal((new MinuteSpan(Minute(at - 60), Minute(at + 60)), 1d, 1d), (told.Stretch, told.Came.Value, told.Met[0].Told.Value));
        // Rough elsewhere than told, or with nothing kept or read of what was told: nobody says that it was not told.
        foreach (var (briefing, reason) in new (BriefingRecord?, string)[] { (Stretch(at + 200, at + 300), "notKept"), (null, "notKept"), (new() { AtLanding = new(At(0), true, false) }, "notRead") })
            Assert.Equal(new ToldSide(null, reason), Rough(briefing).Met[0].Told);
        var sent = Of(Stretch(at - 60, at + 60), plan);
        StageSnapshotTests.Matches("insights-pages", "moments-rough", System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(sent with { Rows = [.. sent.Rows.Where(r => r.Minute is 9 or 10)] }, WayPoint.Core.Session.Snapshot.Json))!);
    }

    [Fact]
    public void A_side_that_is_missing_stays_missing()
    {
        var flown = Fly().Between(1190, 1210, s => s with { WindSpeedKt = null });
        var points = Wind(flown, PlanOf(flown, Fix("AAA", 300, from: null, kt: null), Fix("BBB", 600, from: 90), Fix("CCC", 1200)));
        Assert.Equal([(null, 20d), (-30d, 20d), (30d, null)], points.Select(p => (Whole(p.ToldKt), Whole(p.MetKt))));
        Assert.Empty(ToldAndMet.WindAlong(Base with { Fixes = [] }, flown.Rows, At(0), At(2000)));
        Assert.All(ToldAndMet.WindAlong(PlanOf(flown), flown.Rows, At(9000), At(9001)), p => Assert.Null(p.At));
        static double? Whole(double? kt) => kt is { } v ? Math.Round(v) : null;
    }
}
