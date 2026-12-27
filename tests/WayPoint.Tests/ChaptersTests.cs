using System.Diagnostics;
using System.Text.Json;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

/// <summary>The months, the year and the pilot's marks.</summary>
public sealed class ChaptersTests
{
    private static readonly DateTimeOffset Day0 = Books.Day0;

    private static Metric Value(string key, double? value, string? method = null) => Books.Told(key, value) with { Method = method ?? FlightMetrics.Method };

    /// <param name="method">Null: the values are of today's method.</param>
    private static BookRow Flight(DateTimeOffset at, string? to = "XEXB", string? from = "XEXA", double? air = 47, double? across = 5,
        double? tail = 0, double? g = 1.3, double? rate = 150, bool? stable = true, string? type = "XTWN", double? pushback = 40, string? id = null, string? method = null)
    {
        var row = Books.Row(0, from, to, rate, stable, type);
        return row with
        {
            Flight = row.Flight with
            {
                Id = id ?? $"{at.UtcDateTime:yyyyMMddHHmm}{to}", At = at, FirstSampleAt = at, StartAt = pushback is null ? null : at,
                OffBlocks = at.AddMinutes(pushback ?? 0), TakeOff = null, Landed = null, OnBlocks = null,
                Metrics =
                [
                    Value("flight.airTime", air, method), Value("landing.crosswind", across, method), Value("flight.tailwind", tail, method),
                    Value("landing.g", g, method), Value("landing.rate", rate, method),
                ],
            },
            Local = at.UtcDateTime,
        };
    }

    private static BookRow Day(int day, string? to = "XEXB", string? from = "XEXA", double? air = 47, double? across = 5, double? tail = 0,
        double? g = 1.3, double? rate = 150, bool? stable = true, string? type = "XTWN", double? pushback = 40, string? method = null) =>
        Flight(Day0.AddDays(day), to, from, air, across, tail, g, rate, stable, type, pushback, "f" + day, method);

    /// <summary>The rows as the book makes them, in the pilot's zone.</summary>
    private static IReadOnlyList<BookRow> In(TimeZoneInfo zone, params DateTimeOffset[] starts)
    {
        var flights = starts.Select(at => Flight(at).Flight).ToList();
        return BookRow.Of(flights.Select(f => new EarlierFlight(f.Id, null, f.Type)).ToList(), flights.ToDictionary(f => f.Id), new KnownAirports(), zone,
            ScoreDraft.Current, null);
    }

    private static CountedSession Session(int day, string? from, string? to)
    {
        var at = Day0.AddDays(day);
        return new(new(new HistorySession("s" + day, null, at, at.AddHours(1), from, to), "VATSIM", at), at.DateTime);
    }

    private static MarksView Marked(params BookRow[] rows) => Marks.Of(rows, 0)!;

    [Fact]
    public void Risk_1_a_first_is_the_first_with_wayPoint_when_an_earlier_session_may_have_been_there()
    {
        BookRow[] rows = [Day(10), Day(11, "XEXC")];
        IReadOnlyList<FirstLanding> Firsts(params CountedSession[] sessions) => Chapters.Of(rows, 0, sessions).Months.Single().FirstLandings;
        IEnumerable<string> WithWayPoint(params CountedSession[] sessions) => Firsts(sessions).Where(f => f.WithWayPoint).Select(f => f.Code);

        Assert.Equal([("XEXB", "f10"), ("XEXC", "f11")], Firsts().Select(f => (f.Code, f.Id)));
        Assert.Empty(WithWayPoint());
        Assert.Equal(["XEXC"], WithWayPoint(Session(1, "XEXD", "XEXC")));
        // To start there the pilot had been there.
        Assert.Equal(["XEXB"], WithWayPoint(Session(1, "XEXB", "XEXD")));
        // It doesn't say where it landed: it can have been any of them.
        Assert.Equal(["XEXB", "XEXC"], WithWayPoint(Session(1, null, null)));
        // Only what lies before the flight counts: this one was between the two.
        Assert.Equal(["XEXC"], WithWayPoint(Session(10, "XEXD", null)));
        // A session from after the flight takes nothing from it.
        Assert.Empty(WithWayPoint(Session(12, "XEXB", "XEXC"), Session(13, null, null)));
    }

    [Fact]
    public void A_first_says_when_an_earlier_flight_may_have_landed_there()
    {
        IEnumerable<bool> Unknown(int unreadable, params BookRow[] rows) => Milestones.FirstLandings(rows, unreadable, []).Select(f => f.EarlierUnknown);
        Assert.Equal([false, false], Unknown(0, Day(0), Day(1, "XEXC")));
        Assert.Equal([false, true], Unknown(0, Day(0), Day(1, to: null), Day(2, "XEXC")));
        Assert.Equal([false, true], Unknown(1, Day(0) with { UnreadableAfter = true }, Day(2, "XEXC")));
        // The one that can't be read lies before all of them.
        Assert.Equal([true, true], Unknown(1, Day(0), Day(2, "XEXC")));
    }

    [Fact]
    public void A_first_landing_is_told_once_and_in_the_month_and_the_year_it_was()
    {
        var view = Chapters.Of([Day(0), Day(1), Day(40), Day(41, "XEXC"), Day(320), Day(321, "XEXD")], 0);
        Assert.Equal([["XEXD"], ["XEXC"], ["XEXB"]], view.Months.Select(m => m.FirstLandings.Select(f => f.Code)));
        Assert.Equal([["XEXD"], ["XEXB", "XEXC"]], view.Years.Select(y => y.Year.FirstLandings.Select(f => f.Code)));
    }

    [Fact]
    public void Risk_2_a_flight_without_the_value_never_has_the_most()
    {
        var none = Marked([.. Enumerable.Range(0, 6).Select(i => Day(i, across: null, air: null, tail: null))]);
        Assert.All([none.Longest, none.Across, none.Ahead], m => Assert.Equal(new(null, 0, 6, 0), m));
        var month = Chapters.Of([Day(0, across: null, air: null)], 0).Months.Single();
        Assert.Equal((new MostView(null, 0, 1, 0), new Figure(null, 0, 1)), (month.Across, month.AirMinutes));

        var one = Marked(Day(0, across: null), Day(1, across: -12.4), Day(2, across: 9), Day(3, across: null), Day(4, across: null));
        Assert.Equal(("f1", 12, 2, 5), (one.Across.Flight!.Id, one.Across.Flight.Value, one.Across.Counted, one.Across.Of));
        // Damage in the file, and no wind at all, are no marks either.
        var calm = Marked(Day(0, across: 1e300), Day(1, across: 0.3), Day(2, across: 0), Day(3, across: 0), Day(4, across: 0));
        Assert.Equal(new(null, 4, 5, 0), calm.Across);
    }

    [Fact]
    public void Risk_3_a_run_that_ended_leaves_only_the_longest()
    {
        BookRow[] run = [.. Enumerable.Range(0, 7).Select(i => Day(i))];
        Assert.Equal(7, Marked(run).Run);
        var ended = Marked([.. run, Day(7, g: 1.6)]);
        Assert.Equal(7, ended.Run);
        // Later runs that are shorter say nothing either, and nothing in the answer tells how the run goes now.
        Assert.Equal(7, Marked([.. run, Day(7, g: 1.6), Day(8), Day(9)]).Run);
        Assert.Equal(["Longest", "Across", "Ahead", "Run", "Next", "Waiting", "Unreadable"],
            JsonSerializer.SerializeToElement(ended).EnumerateObject().Select(p => p.Name));
        Assert.Equal(JsonSerializer.Serialize(Marked([.. run, Day(7)]) with { Run = 0 }), JsonSerializer.Serialize(Marked([.. run, Day(7, g: 1.6)]) with { Run = 0 }));
        // One landing is no run.
        Assert.Null(Marked(Day(0), Day(1, g: 1.6), Day(2, g: 1.6), Day(3), Day(4, g: 1.6)).Run);
    }

    [Fact]
    public void The_marks_and_their_ties()
    {
        var marks = Marked(Day(0, air: 60.2, tail: 20), Day(1, "XEXC", air: 200.4, tail: -31.6, g: 1.7), Day(2, air: 199.6), Day(3, air: 200.3, tail: -8), Day(4, air: null, across: -20));
        // As they are shown, 200 min is 200 min: the first that had it.
        Assert.Equal(new(new("f1", Day(1).Date, "XEXA", "XEXC", 200, 1.7), 4, 5, 2), marks.Longest);
        Assert.Equal(("f4", 20, 0), (marks.Across.Flight!.Id, marks.Across.Flight.Value, marks.Across.AsMuch));
        Assert.Equal(("f1", 32), (marks.Ahead.Flight!.Id, marks.Ahead.Flight.Value));
        // Always from behind: it is told, and nobody had wind ahead.
        Assert.Equal(new(null, 5, 5, 0), Marked([.. Enumerable.Range(0, 5).Select(i => Day(i, tail: 10))]).Ahead);
    }

    [Theory]
    [InlineData(5, 50, 45)]
    [InlineData(49, 50, 1)]
    [InlineData(50, 100, 50)]
    [InlineData(299, 300, 1)]
    public void The_next_round_number(int flights, int next, int toGo) =>
        Assert.Equal(new(next, toGo), Marked([.. Enumerable.Range(0, flights).Select(i => Day(i))]).Next);

    [Fact]
    public void Books_of_no_flight_and_of_one()
    {
        var none = Chapters.Of([], 2, [Session(0, "XEXA", "XEXB")]);
        Assert.Equal((0, 0, 2), (none.Months.Count, none.Years.Count, none.Unreadable));
        Assert.Null(Marks.Of([], 0));

        var one = Chapters.Of([Day(0)], 0);
        var (month, year) = (one.Months.Single(), one.Years.Single());
        Assert.Equal((2026, (int?)3, 1), (month.Year, month.Month, month.Flights));
        Assert.Equal((2026, null, 1), (year.Year.Year, year.Year.Month, year.Year.Flights));
        // One flight on a route is not a route flown most.
        Assert.Equal((null, 1), (month.Route, month.Routed));
        Assert.Equal(new(null, 1, 1), year.Touchdowns.Single().G);
        Assert.Null(Marks.Of([.. Enumerable.Range(0, 4).Select(i => Day(i))], 0));
    }

    [Fact]
    public void A_month_adds_up_what_can_be_told_and_says_of_how_many()
    {
        var month = Chapters.Of([Day(0, air: 60.5), Day(1, air: null, stable: false), Day(2, air: 30, stable: null, pushback: null)], 0, [Session(3, null, null), Session(40, null, null)]).Months.Single();
        Assert.Equal((Day(0).Date, Day(2).Date, 3, 1), (month.From, month.Through, month.Flights, month.Imported));
        Assert.Equal(new(90.5, 2, 3), month.AirMinutes);
        Assert.Equal(new(80, 2, 3), month.PushbackMinutes);
        Assert.Equal(new(1, 2, 1), month.Stable);
    }

    [Fact]
    public void A_month_without_a_flight_is_not_in_the_list_and_counts_nothing_in_the_year()
    {
        var view = Chapters.Of([Day(0), Day(1), Day(65, air: null)], 0);
        Assert.Equal([5, 3], view.Months.Select(m => m.Month!.Value));
        var year = view.Years.Single();
        Assert.Equal(12, year.AirMinutes.Count);
        Assert.Equal([new(94, 2, 2), new(null, 0, 0), new(null, 0, 1), new(null, 0, 0)], year.AirMinutes.Skip(2).Take(4));
        Assert.Equal(view.Months.Sum(m => m.Flights), year.Year.Flights);
    }

    [Fact]
    public void The_route_flown_most_counts_both_ways_and_says_when_others_are_as_often()
    {
        ChapterView Month(params BookRow[] rows) => Chapters.Of(rows, 0).Months.Single();
        var back = Month(Day(0), Day(1, "XEXA", "XEXB"), Day(2, "XEXC"), Day(3, to: null), Day(4, from: null));
        Assert.Equal((new MostFlown("XEXA", "XEXB", 2, 0), 3), (back.Route, back.Routed));
        Assert.Equal(new("XEXA", "XEXC", 2, 1), Month(Day(0), Day(1), Day(2, "XEXC"), Day(3, "XEXC")).Route);
        Assert.Null(Month(Day(0), Day(1, "XEXC")).Route);
        // One that landed elsewhere is on the route it flew.
        Assert.Equal(new("XEXA", "XEXC", 2, 0), Month(Day(0), Day(1, "XEXC"), Day(2) with { To = null, LandedAt = "XEXC" }).Route);
    }

    [Fact]
    public void The_middle_touchdown_is_of_one_type_from_five_landings_and_has_no_word()
    {
        double?[] g = [1.1, 1.9, 1.2, 1.41, 1.3, 1.5];
        var rows = g.Select((v, i) => Day(i, g: v, rate: 100 + i)).Append(Day(6, g: null, rate: 900))
            .Concat(Enumerable.Range(7, 4).Select(i => Day(i, type: "XQAD"))).Append(Day(11, type: null)).ToList();
        var year = Chapters.Of(rows, 0).Years.Single();
        Assert.Equal(["XTWN", "XQAD"], year.Touchdowns.Select(t => t.Type));
        // Of 1.30 and 1.41; the landing without a G is in neither middle.
        Assert.Equal((new Figure(1.36, 6, 7), new Figure(103, 6, 6)), (year.Touchdowns[0].G, year.Touchdowns[0].Rate));
        Assert.Equal(new(null, 4, 4), year.Touchdowns[1].G);
        Assert.All(year.Touchdowns, t => Assert.False(t.Waits));
        Assert.Equal(1, year.NoType);
        Assert.Equal(["Type", "G", "Rate", "Waits"], JsonSerializer.SerializeToElement(year.Touchdowns[0]).EnumerateObject().Select(p => p.Name));
    }

    /// <summary>Two hours ahead, three in summer; the clocks change at 03:00 on the last Sundays of March and October.</summary>
    private static readonly TimeZoneInfo East = TimeZoneInfo.CreateCustomTimeZone("East", TimeSpan.FromHours(2), "East", "East", "East summer",
        [TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new(1, 1, 1, 3, 0, 0), 3, 5, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new(1, 1, 1, 4, 0, 0), 10, 5, DayOfWeek.Sunday))]);

    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute = 0) => new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    [Fact]
    public void A_flight_over_midnight_and_New_Year_belongs_to_the_day_it_began_on_in_the_pilots_zone()
    {
        // 23:59 on 31 December and 00:00 on 1 January there, a minute apart; both land in the new year.
        var view = Chapters.Of(In(East, Utc(2026, 12, 31, 21, 59), Utc(2026, 12, 31, 22)), 0);
        Assert.Equal([(2027, 1, 1), (2026, 12, 1)], view.Months.Select(m => (m.Year, m.Month!.Value, m.Flights)));
        Assert.Equal([(2027, 1), (2026, 1)], view.Years.Select(y => (y.Year.Year, y.Year.Flights)));
        Assert.Equal((new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 1)), (view.Years[1].Year.Through, view.Years[0].Year.From));
        // In Zulu both are of the old year.
        Assert.Equal(2, Chapters.Of(In(TimeZoneInfo.Utc, Utc(2026, 12, 31, 21, 59), Utc(2026, 12, 31, 22)), 0).Months.Single().Flights);
    }

    [Fact]
    public void A_change_of_clocks_moves_no_flight_to_another_month_and_takes_no_minutes()
    {
        // The last evening of March is on summer time, that of October on winter time.
        var view = Chapters.Of(In(East, Utc(2026, 3, 31, 20, 59), Utc(2026, 3, 31, 21), Utc(2026, 10, 25, 0, 30), Utc(2026, 10, 31, 21, 59), Utc(2026, 10, 31, 22)), 0);
        Assert.Equal([(11, 1), (10, 2), (4, 1), (3, 1)], view.Months.Select(m => (m.Month!.Value, m.Flights)));
        // Start at 03:30 before the clocks go back at 04:00, off blocks 40 minutes later.
        Assert.Equal(new(80, 2, 2), view.Months[1].PushbackMinutes);
    }

    [Fact]
    public void A_book_still_being_worked_out_says_how_many_flights_are_to_come()
    {
        var rows = Enumerable.Range(0, 10).Select(i => i < 6 ? Day(i, across: null, method: "metrics 0") : Day(i)).ToList();
        var view = Chapters.Of(rows, 0);
        Assert.Equal((6, 6), (view.Months.Single().Waiting, view.Years.Single().Year.Waiting));
        Assert.True(view.Years.Single().Touchdowns.Single().Waits);
        Assert.Equal((4, 10), (view.Months.Single().Across.Counted, view.Months.Single().Across.Of));
        var marks = Marks.Of(rows, 0)!;
        Assert.Equal(6, marks.Waiting);
        // No flight has the most while one is still to come.
        Assert.All([view.Months.Single().Across, marks.Longest, marks.Across, marks.Ahead], m => Assert.True(m is { Flight: null, Waits: true }));
        // A plan that can't be read yet is the same.
        var row = Day(0);
        Assert.Equal(1, Chapters.Of([row with { Flight = row.Flight with { PlanUnread = true } }], 0).Months.Single().Waiting);
        Assert.Equal(0, Chapters.Of([row], 0).Months.Single().Waiting);
    }

    [Fact]
    public void A_book_of_1000_flights_takes_little_time()
    {
        var rows = Enumerable.Range(0, 1000).Select(i => Day(i, $"XE{(char)('A' + i % 26)}{(char)('A' + i / 26 % 26)}", air: 60 + i % 300)).ToList();
        var sessions = Enumerable.Range(0, 1000).Select(i => Session(-i, "XEXA", "XEXB")).ToList();
        Chapters.Of(rows, 0, sessions);
        var clock = Stopwatch.StartNew();
        var view = Chapters.Of(rows, 0, sessions);
        var marks = Marks.Of(rows, 0);
        var taken = clock.ElapsedMilliseconds;
        Assert.Equal(1000, view.Years.Sum(y => y.Year.Flights));
        Assert.Equal(1050, marks!.Next.Flights);
        Assert.True(taken < 300, $"{taken} ms");
    }
}
