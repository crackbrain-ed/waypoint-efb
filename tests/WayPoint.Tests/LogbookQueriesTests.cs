using WayPoint.Core.Insights;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

public class LogbookQueriesTests
{
    [Theory]
    [InlineData(new double[0], null)]
    [InlineData(new[] { 3d }, 3d)]
    [InlineData(new[] { 9d, 1d, 5d }, 5d)]
    [InlineData(new[] { 1d, 9d, 3d, 5d }, 4d)]
    public void A_median(double[] values, double? median) => Assert.Equal(median, LogbookQueries.Median(values));

    [Fact]
    public void A_rate_that_cant_be_told_is_left_out_and_counted()
    {
        var view = View(Rows(12, i => Row(i, rate: i is 3 or 11 ? null : 100 + i)));
        Assert.Equal(new Figure(105.5, 10, 10), view.You.Rate.Last10);
        Assert.Equal(10, view.You.Trend.Points.Count);
        Assert.Equal(12, view.You.Trend.Of);
        Assert.Equal((10, 12), (view.Types[0].Rate.Counted, view.Types[0].Rate.Of));
        // The newest flight has no rate: no point stands for it.
        Assert.DoesNotContain(view.You.Trend.Points, p => p.Latest);
    }

    [Fact]
    public void Not_stable_and_cant_tell_are_different()
    {
        var view = View(Rows(5, i => Row(i, stable: i == 0 ? true : i == 1 ? false : null)));
        Assert.Equal(new StableShare(1, 2, 3), view.You.Stable);
        Assert.Equal([true, false, null, null, null], view.You.Squares.Select(s => s.High));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(19)]
    [InlineData(20)]
    public void What_needs_more_flights_is_not_told_before_them(int flights)
    {
        var view = View(Rows(flights, i => Row(i, rate: 100 + i * 2)));
        var points = view.You.Trend.Points;
        Assert.Equal(flights, points.Count);
        // The rolling median starts at the fifth told value.
        Assert.Equal(Math.Min(4, flights), points.TakeWhile(p => p.Median is null).Count());
        Assert.Equal(flights >= 20, view.You.Rate.First10 is not null);
        Assert.Equal(flights >= 20, view.You.Rate.RangeFrom is not null);
    }

    [Fact]
    public void The_range_is_the_middle_half_of_the_last_20_and_the_first_ten_are_the_first()
    {
        var rate = View(Rows(30, i => Row(i, rate: 100 + i))).You.Rate;
        Assert.Equal((104.5, 114.5, 124.5), (rate.First10, rate.RangeFrom, rate.RangeTo));
    }

    /// <summary>A flight with the four values of "Your form"; null where one can't be told.</summary>
    private static BookRow Flown(int day, bool? stable, double? descentOff, double? airOff, double? pushback)
    {
        var row = Row(day, stable: stable);
        return row with
        {
            Flight = row.Flight with
            {
                OffBlocks = pushback is { } minutes ? row.Flight.At.AddMinutes(minutes) : null,
                Metrics =
                [
                    Told("flight.topOfDescent", descentOff is { } d ? 90 + d : null), Told("flight.topOfDescentPlan", 90),
                    Told("flight.airTime", 120), Told("flight.airTimePlan", airOff is { } a ? 120 + a : null),
                ],
            },
        };
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(19)]
    [InlineData(20)]
    [InlineData(21)]
    public void The_form_sets_the_first_ten_against_the_last_ten_from_20_flights(int flights)
    {
        // Early and late, shorter and longer count the same; the flight in the middle of 21 is in neither ten.
        var form = View(Rows(flights, i => i < 10 ? Flown(i, i < 6, i % 2 == 0 ? 4 : -4, 3, 52)
            : Flown(i, i != 15, i % 2 == 0 ? 1 : -1, -2, 40))).Home.Form;
        var now = Math.Min(flights, 10);
        FormRow[] rows = [form.Approach, form.Descent, form.AirTime, form.Pushback];
        Assert.All(rows, r => Assert.Equal((now, now, flights), (r.Last10.Counted, r.Last10.Of, r.Told)));
        if (flights >= 20)
        {
            Assert.Equal([9d, 1d, 2d, 40d], rows.Select(r => r.Last10.Value));
            Assert.Equal([6d, 4d, 3d, 52d], rows.Select(r => r.First10));
        }
        else Assert.All(rows, r => Assert.Null(r.First10));
        if (flights <= 10) Assert.Equal([Math.Min(flights, 6), 4d, 3d, 52d], rows.Select(r => r.Last10.Value));
    }

    [Fact]
    public void No_flight_gives_a_form_without_values() =>
        Assert.Equal(new FormRow(new(null, 0, 0), null, 0), View([]).Home.Form.Approach);

    [Fact]
    public void A_flight_without_a_value_is_in_no_ten_and_is_counted()
    {
        // 21 flights: the oldest and the newest have nothing, one more has no stable, and the descent is told on 19.
        var form = View(Rows(21, i => i is 0 or 20 ? Flown(i, null, null, null, null)
            : Flown(i, i == 10 ? null : true, i, 0, 40))).Home.Form;
        Assert.Equal(new FormRow(new(10, 10, 10), null, 18), form.Approach);
        Assert.Equal(new FormRow(new(14.5, 10, 10), null, 19), form.Descent);
        // Told as none off the plan, which is not the same as not told.
        Assert.Equal(new FormRow(new(0, 10, 10), null, 19), form.AirTime);

        var none = View(Rows(20, i => Flown(i, null, null, null, null))).Home.Form;
        Assert.All(new[] { none.Approach, none.Descent, none.AirTime, none.Pushback },
            r => Assert.Equal(new FormRow(new(null, 0, 10), null, 0), r));

        // With 20 told among 22, each ten is of the told ones.
        var told = View(Rows(22, i => i is 0 or 21 ? Flown(i, null, null, null, null) : Flown(i, true, i, 0, 40))).Home.Form.Descent;
        Assert.Equal(new FormRow(new(15.5, 10, 10), 5.5, 20), told);
    }

    [Fact]
    public void The_median_is_over_all_told_rates_and_then_cut_to_the_chart()
    {
        var view = View(Rows(30, i => Row(i, rate: 100 + i)));
        var onType = view.Types[0].Trend.Points;
        Assert.Equal((20, 105.5), (onType.Count, onType[0].Median));
    }

    [Theory]
    [InlineData(3, null)]
    [InlineData(4, "f3")]
    public void A_best_landing_score_needs_three_earlier_scored_flights(int scored, string? best)
    {
        var view = View(Rows(scored, i => Row(i, score: 80 + i)));
        Assert.Equal(best, view.You.Trend.Points.SingleOrDefault(p => p.Best)?.Id);
        Assert.Equal(best is not null, view.You.Milestones.Any(m => m.Kind == "bestScore"));
    }

    /// <summary>A scored landing from before 1.0.16, one that counts the place, or a later one whose place can't be told.</summary>
    private static BookRow Scored(int day, string kind)
    {
        var row = Row(day, score: 70 + day % 10);
        var (points, reason) = kind switch { "old" => ((double?)null, Reasons.Before1016), "placed" => (12, null), _ => (null, Reasons.NoRunwayData) };
        return row with { Landing = row.Landing with { Parts = [new("touchdown", 30, 30, null, []), new("aiming", 15, points, reason, [])] } };
    }

    [Fact]
    public void Scores_of_both_kinds_are_said_only_where_both_are_in_the_median_or_the_best()
    {
        static (bool Scores, bool Best) Said(int count, Func<int, string> kind)
        {
            var view = View(Rows(count, i => Scored(i, kind(i))));
            return (view.Home.ScoresMixed, view.You.Trend.BestMixed);
        }
        Assert.Equal((false, false), Said(10, _ => "old"));
        Assert.Equal((false, false), Said(10, _ => "placed"));
        // Later landings whose place can't be told have 3 parts too: "later ones on 5" would not be true of them.
        Assert.Equal((false, false), Said(10, i => i < 5 ? "old" : "unplaced"));
        Assert.Equal((true, true), Said(10, i => i < 9 ? "old" : "placed"));
        // The best is of all landings, the median line of the last 20 and the four before them.
        Assert.Equal((true, true), Said(30, i => i < 7 ? "old" : "placed"));
        Assert.Equal((false, true), Said(30, i => i < 6 ? "old" : "placed"));
        // Two landings of both kinds, and no best yet.
        Assert.Equal((true, false), Said(2, i => i == 0 ? "old" : "placed"));
        Assert.Equal((false, false), Said(0, _ => "old"));
    }

    [Fact]
    public void Routes_go_both_ways_and_a_flight_without_both_codes_has_none()
    {
        BookRow[] rows = [Row(0, "XEXA", "XEXB"), Row(1, "XEXB", "XEXA"), Row(2, "XEXA", "XEXB"), Row(3, "XEXC", "XEXC"), Row(4, "XEXA", null)];
        var airports = View(rows).Airports;
        Assert.Equal([("XEXA", "XEXB", 3, 2, false), ("XEXC", "XEXC", 1, 1, true)],
            airports.Routes.Select(r => (r.A, r.B, r.Flights, r.Weight, r.Local)));
        Assert.Equal(60, airports.Routes[0].BlockMinutes.Value);
        Assert.Equal(new Figure(null, 0, 3), airports.Routes[0].AgainstPlan);
        var a = airports.Airports.Single(x => x.Code == "XEXA");
        Assert.Equal((4, 1), (a.Flights, a.Visits));
        Assert.Equal("XEXA", airports.Home);
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(5, 3)]
    [InlineData(7, 3)]
    [InlineData(8, 4)]
    public void An_arc_is_heavier_the_more_often_it_is_flown(int flights, int weight) =>
        Assert.Equal(weight, View(Rows(flights)).Airports.Routes.Single().Weight);

    [Fact]
    public void A_visit_has_the_taxi_out_of_the_next_departure_before_another_landing_there()
    {
        // Land at B, leave B, land at B, land at B again from elsewhere, leave.
        BookRow[] rows = [Row(0, "XEXA", "XEXB"), Row(1, "XEXB", "XEXA"), Row(2, "XEXA", "XEXB"), Row(3, "XEXC", "XEXB"), Row(4, "XEXB", "XEXA")];
        var b = View(rows).Airports.Airports.Single(x => x.Code == "XEXB");
        Assert.Equal([8d, null, 8d], b.Log.Select(v => v.Out));
        Assert.Equal([5d, 5d, 5d], b.Log.Select(v => v.In));
        Assert.Equal((new Figure(5, 3, 3), new Figure(8, 2, 2)), (b.TaxiIn, b.TaxiOut));
    }

    [Theory]
    [InlineData(-11, "2026-02-28", 5)]
    [InlineData(11, "2026-03-02", 0)]
    public void Days_and_hours_are_the_pcs_own(int offset, string date, int weekday)
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("x", TimeSpan.FromHours(offset), "x", "x");
        var made = Row(0);
        var flight = made.Flight with { At = new(2026, 3, 1, offset < 0 ? 9 : 14, 0, 0, TimeSpan.Zero) };
        var local = TimeZoneInfo.ConvertTime(flight.At, zone).DateTime;
        var view = View([made with { Flight = flight, Local = local }], zone: zone);
        Assert.Equal(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), Assert.Single(view.You.Calendar.Days).Date);
        var cell = Assert.Single(view.You.Hours.Cells);
        Assert.Equal((weekday, local.Hour / 2 * 2), (cell.Weekday, cell.Hour));
        // The drawn columns stretch to a flight outside them.
        Assert.Equal((Math.Min(8, cell.Hour), Math.Max(22, cell.Hour + 2)), (view.You.Hours.FirstHour, view.You.Hours.LastHour));
    }

    [Fact]
    public void Hours_are_per_month_for_the_three_most_flown_types_and_the_others()
    {
        string[] types = ["AAAA", "AAAA", "AAAA", "BBBB", "BBBB", "CCCC", "CCCC", "DDDD"];
        var hours = View(Rows(types.Length, i => Row(i * 10, type: types[i]))).You.ByAircraft;
        Assert.Equal((12, "2026-05"), (hours.Months.Count, hours.Months[^1]));
        Assert.Equal(["AAAA", "BBBB", "CCCC", null], hours.Series.Select(s => s.Name));
        Assert.True(hours.Series[^1].Other);
        Assert.Equal(8 * 60, hours.Series.Sum(s => s.Minutes.Sum()));
    }

    [Fact]
    public void The_week_is_the_last_seven_days_and_the_lead_keeps_the_newest_flight()
    {
        var today = DateOnly.FromDateTime(Day0.DateTime).AddDays(10);
        var week = View([Row(1), Row(4, stable: false), Row(10, rate: 500, stable: null)], today).Home.Week;
        Assert.Equal((2, 2, 1, 1, 0), (week.Flights, week.RatesJudged, week.InBand, week.ApproachesJudged, week.Stable));
        Assert.Equal((today, 500d, (bool?)null), (week.Latest!.Date, week.Latest.Rate, week.Latest.Stable1000));
        Assert.Equal(0, View([Row(1)], today).Home.Week.Flights);
    }

    [Fact]
    public void Lately_is_since_the_first_of_last_month_and_online_is_counted_by_scenario()
    {
        BookRow[] rows = [Row(0, scenario: "simbriefVatsim"), Row(31, scenario: null), Row(61, scenario: "vamsysVatsim")];
        var you = View(rows, new(2026, 5, 1)).You;
        Assert.Equal((new DateOnly(2026, 4, 1), 120d, 180d), (you.LatelySince, you.LatelyMinutes, you.BlockMinutes.Value));
        Assert.Equal((2, 1), (you.Online, you.ScenarioUnknown));
    }

    [Fact]
    public void Types_and_airframes()
    {
        var view = View([Row(0, type: "AAAA", registration: "X-AAAA"), Row(1, type: "AAAA", registration: null), Row(2, type: null)]);
        Assert.Equal(["AAAA", null], view.Types.Select(t => t.Name));
        Assert.Equal(["X-AAAA", null], view.Types[0].Airframes.Select(a => a.Registration).OrderByDescending(r => r));
        Assert.Equal("fuelUnproven", view.Types[0].FuelReason);
    }

    [Fact]
    public void The_forms_touchdown_is_the_median_g_of_the_first_and_the_last_ten_and_the_rate_stays_beside_it()
    {
        // Every fifth landing has no G: it is in neither ten.
        var view = View(Rows(30, i => Row(i, rate: 100 + i, g: i % 5 == 4 ? null : i < 15 ? 1.6 : 1.3)));
        var form = view.Home.Form;
        Assert.Equal((1.3, 10, 1.6, 24, 1.5), (form.Touchdown.Last10.Value, form.Touchdown.Last10.Counted, form.Touchdown.First10, form.Touchdown.Told, form.TouchdownTo));
        Assert.Equal((124.5, 104.5), (view.You.Rate.Last10.Value, view.You.Rate.First10));
        // Below 20 with a G there is no first ten, and without any there is no figure.
        Assert.Null(View(Rows(30, i => Row(i, g: i < 19 ? 1.3 : null))).Home.Form.Touchdown.First10);
        Assert.Equal(new FormRow(new(null, 0, 10), null, 0), View(Rows(30)).Home.Form.Touchdown);
    }

    [Fact]
    public void Nothing_at_all_gives_an_empty_view()
    {
        var view = View([]);
        Assert.Equal((0, (DateOnly?)null, (LeadFlight?)null), (view.Flights, view.Through, view.Home.Week.Latest));
        Assert.Empty(view.Logbook);
        Assert.Null(view.You.Next);
    }
}
