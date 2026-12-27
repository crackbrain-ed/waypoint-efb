using System.Text.RegularExpressions;
using WayPoint.Core.Insights;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

/// <summary>Two groups of flights side by side, and a run on one side of the middle.</summary>
public sealed class TogetherTests
{
    private static readonly string[] Measures =
        [Usual.Descent, Usual.Speed, Usual.Touchdown, Usual.Point, Usual.Centreline, Usual.AirTime, Usual.Pushback];

    private static BookRow Flight(int day, double? late = 0, bool? stable = true, double? wind = 0, double? off = 10, double? sun = 20,
        double? g = 1.3, string? type = "XTWN", double speed = 15, double point = 1500, double air = 0, double pushback = 45)
    {
        var row = Row(day, stable: stable, type: type);
        return row with
        {
            Flight = row.Flight with
            {
                StartAt = row.Flight.OffBlocks!.Value.AddMinutes(-pushback),
                Metrics =
                [
                    Told("flight.topOfDescent", 90 + late), Told("flight.topOfDescentPlan", 90),
                    Told("gate1000.speed", 130 + speed), Told("landing.speed", 130), Told("landing.point", point),
                    Told("landing.crosswind", wind), Told("landing.centreline", off), Told("landing.sunHeight", sun), Told("landing.g", g),
                    Told("flight.airTime", 60 + air), Told("flight.airTimeExpected", 60),
                ],
            },
        };
    }

    /// <summary>So many flights one after the other, from the values of each.</summary>
    private static List<BookRow> Book(params (int Count, Func<int, BookRow> Of)[] parts) =>
        parts.SelectMany(p => Enumerable.Repeat(p.Of, p.Count)).Select((of, day) => of(day)).ToList();

    private static PairView Descents(int late, int lateStable, int others, int othersStable) => Together.DescentAndStable(Book(
        (lateStable, d => Flight(d, 5)), (late - lateStable, d => Flight(d, 5, false)),
        (othersStable, d => Flight(d)), (others - othersStable, d => Flight(d, stable: false))), "XTWN");

    private static ChangedView? Change(IReadOnlyList<BookRow> rows, string measure = Usual.Touchdown) => Changed.Of(rows, measure, "XTWN", _ => true);

    /// <summary>20 landings whose middle is 1.30 G, then others.</summary>
    private static List<BookRow> After20(params double?[] g) =>
        Book([(20, d => Flight(d, g: 1.2 + (d % 5) * 0.05)), .. g.Select(v => (1, (Func<int, BookRow>)(d => Flight(d, g: v))))]);

    private static double?[] Times(int count, double? g) => Enumerable.Repeat(g, count).ToArray();

    [Fact]
    public void Late_is_more_than_2_min_and_all_others_are_the_rest()
    {
        Assert.Equal([false, false, false, true, null], new double?[] { -9, 0, 2, 2.1, null }.Select(l => Together.IsLate(Flight(0, l))));
        var pair = Descents(12, 4, 50, 40);
        Assert.Equal(new PairView(new("late", 12, 4), new("notLate", 50, 40)), pair);
        Assert.Equal("Started down more than 2 min late: stable at 1,000 ft on 4 of 12 flights. All others: on 40 of 50.", Together.Say(pair));
    }

    [Fact]
    public void A_flight_where_one_of_the_two_cant_be_told_is_in_no_group()
    {
        var pair = Together.DescentAndStable(Book((8, d => Flight(d, 5)), (3, d => Flight(d, 5, null)), (4, d => Flight(d, null)),
            (9, d => Flight(d)), (2, d => Flight(d, type: "XQAD")), (2, d => Flight(d, type: null))), "XTWN");
        Assert.Equal((8, 9), (pair.First.Count, pair.Second.Count));
        Assert.Equal(new PairView(new("late", 0), new("notLate", 0)), Together.DescentAndStable(Book((9, d => Flight(d, type: null))), null));
    }

    [Theory]
    [InlineData(7, 8)]
    [InlineData(8, 7)]
    [InlineData(0, 30)]
    public void Under_8_in_a_group_there_are_only_the_counts(int late, int others)
    {
        var pair = Descents(late, 0, others, others);
        Assert.False(pair.Enough);
        Assert.Equal(new PairView(new("late", late), new("notLate", others)), pair);
        Assert.Null(Together.Say(pair));
        Assert.True(Descents(8, 0, 8, 8).Enough);
    }

    [Fact]
    public void The_sentence_comes_from_40_points_on_and_the_counts_at_any_difference()
    {
        Assert.NotNull(Together.Say(Descents(10, 5, 10, 9)));
        Assert.NotNull(Together.Say(Descents(10, 9, 10, 5)));
        var under = Descents(10, 6, 10, 9);
        Assert.Null(Together.Say(under));
        Assert.Equal((6, 9), (under.First.Met, under.Second.Met));
        var same = Descents(10, 9, 10, 9);
        Assert.Equal((9, 9), (same.First.Met, same.Second.Met));
    }

    [Fact]
    public void Crosswind_is_10_kt_and_more_from_either_side_against_under_5()
    {
        var rows = Book((4, d => Flight(d, wind: 10, off: 30)), (4, d => Flight(d, wind: -14, off: -50)), (5, d => Flight(d, wind: 7, off: 400)),
            (4, d => Flight(d, wind: 4.4, off: -10)), (4, d => Flight(d, wind: -0.3, off: 10)), (3, d => Flight(d, wind: null, off: 400)),
            (3, d => Flight(d, wind: 20, off: null)));
        var pair = Together.CrosswindAndCentreline(rows, "XTWN", _ => true);
        Assert.Equal(new PairView(new("across", 8, null, 40), new("calm", 8, null, 10)), pair);
        // Compared as it is shown: 9.6 kt is told as 10, and 4.6 as 5.
        Assert.Equal([10, 5], new[] { 9.6, -4.6 }.Select(w => Together.WindAcross(Flight(0, wind: w))!.Value));
        // A landing where the scenery spoils the centreline is in no group.
        var spoilt = Together.CrosswindAndCentreline(rows, "XTWN", r => r.Flight.Id != "f0");
        Assert.Equal((7, null, 8, null), (spoilt.First.Count, spoilt.First.Middle, spoilt.Second.Count, spoilt.Second.Middle));
    }

    [Fact]
    public void Night_is_the_sun_more_than_6_degrees_under_the_horizon_and_no_sim_time_is_neither()
    {
        Assert.Equal([true, false, false, null], new double?[] { -6.1, -6, 30, null }.Select(s => Together.AtNight(Flight(0, sun: s))));
        var pair = Together.NightAndTouchdown(Book((8, d => Flight(d, sun: -20, g: 1.2 + d * 0.02)), (9, d => Flight(d, g: 1.4)),
            (4, d => Flight(d, sun: null, g: 2)), (2, d => Flight(d, sun: -20, g: null))), "XTWN");
        // Between 1.26 and 1.28.
        Assert.Equal(new PairView(new("night", 8, null, 1.27), new("day", 9, null, 1.4)), pair);
    }

    [Fact]
    public void Changed_is_8_in_a_row_on_one_side_of_the_middle_of_the_20_before()
    {
        var over = Change(After20(Times(8, 1.31)))!;
        Assert.Equal((Usual.Touchdown, true, 1.3, false), (over.Measure, over.Over, over.Middle, over.Gaps));
        Assert.Equal("Your last 8 landings were all over the middle of the 20 before them.", Changed.Say(over));
        Assert.False(Change(After20(Times(8, 1.29)))!.Over);
        Assert.Null(Change(After20(Times(7, 1.31))));
        // The middle itself is on no side, and one on the other side ends it.
        Assert.Null(Change(After20([.. Times(7, 1.31), 1.3])));
        Assert.Null(Change(After20([.. Times(3, 1.31), 1.2, .. Times(4, 1.31)])));
        // Under 28 values nothing changed, whatever they are.
        Assert.Null(Change(After20(Times(8, 1.31)).Skip(1).ToList()));
    }

    [Fact]
    public void A_change_is_dated_by_the_flight_it_came_with_while_it_lasts()
    {
        Assert.Equal("f27", Change(After20(Times(8, 1.5)))!.Since.Flight.Id);
        Assert.Equal("f27", Change(After20(Times(11, 1.5)))!.Since.Flight.Id);
        // Broken by one flight, it is a new one.
        Assert.Equal("f36", Change(After20([.. Times(8, 1.5), 1.2, .. Times(8, 1.6)]))!.Since.Flight.Id);
    }

    [Fact]
    public void Values_that_cant_be_told_are_passed_over_and_the_sentence_says_so()
    {
        var gaps = Change(After20([.. Times(4, 1.4), null, .. Times(4, 1.4)]))!;
        Assert.True(gaps.Gaps);
        Assert.Equal("Your last 8 landings that can be told were all over the middle of the 20 before them.", Changed.Say(gaps));
        Assert.True(Change(After20([.. Times(8, 1.4), null]))!.Gaps);
        // One before the eight is no part of what is said of them.
        Assert.False(Change(After20([null, .. Times(8, 1.4)]))!.Gaps);
        // One that can't be read may have been of the type, also when the flight before it was not.
        var rows = After20([.. Times(4, 1.4), .. Times(5, 1.4)]);
        rows[24] = Flight(24, type: "XQAD") with { UnreadableAfter = true };
        Assert.True(Change(rows)!.Gaps);
        rows[24] = rows[24] with { UnreadableAfter = false };
        Assert.False(Change(rows)!.Gaps);
    }

    [Fact]
    public void A_change_counts_inside_the_type_but_for_air_time_and_the_ground()
    {
        var rows = Book((20, d => Flight(d, d % 3, air: d % 3, pushback: 40 + d % 3)), (8, d => Flight(d, 9, air: 9, pushback: 70, type: "XQAD")));
        Assert.Null(Change(rows, Usual.Descent));
        Assert.True(Change(rows, Usual.AirTime)!.Over);
        Assert.True(Change(rows, Usual.Pushback)!.Over);
        Assert.Null(Changed.Of(Book((20, d => Flight(d, d % 3, type: null)), (8, d => Flight(d, 9, type: null))), Usual.Descent, null, _ => true));
    }

    /// <summary>
    /// Books where the start of descent and the approach have nothing to do with each other. Only those that have
    /// both groups count, so the small ones don't thin the share out.
    /// </summary>
    [Theory]
    [InlineData(28, 28)]
    [InlineData(30, 60)]
    [InlineData(61, 300)]
    public void Risk_1_chance_alone_gives_the_goes_with_sentence_in_under_5_of_100_books(int from, int to)
    {
        var random = new Random(116);
        var (books, said) = (0, 0);
        while (books < 2000)
        {
            var (late, stable) = (0.1 + random.NextDouble() * 0.4, 0.5 + random.NextDouble() * 0.45);
            var pair = Together.DescentAndStable(Enumerable.Range(0, random.Next(from, to + 1))
                .Select(d => Flight(d, random.NextDouble() < late ? 5 : 0, random.NextDouble() < stable)).ToList(), "XTWN");
            if (!pair.Enough) continue;
            books++;
            if (Together.Say(pair) is not null) said++;
        }
        Assert.True(said < 0.05 * books, $"{said} of {books}");
    }

    [Fact]
    public void Risk_1_chance_alone_gives_changed_in_under_3_of_100_books_for_each_measure()
    {
        var random = new Random(116);
        // Near a bell: most values in the middle, few far out.
        double Some(double middle, double width) => middle + width * (random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5);
        var said = Measures.ToDictionary(m => m, _ => 0);
        for (var book = 0; book < 2000; book++)
        {
            var rows = Enumerable.Range(0, random.Next(28, 61)).Select(d => Flight(d, Some(1, 8), g: Some(1.35, 0.4), off: Some(0, 80),
                speed: Some(15, 20), point: Some(1700, 1500), air: Some(0, 12), pushback: Some(50, 40))).ToList();
            foreach (var measure in Measures)
                if (Change(rows, measure) is not null) said[measure]++;
        }
        Assert.All(said, s => Assert.True(s.Value is > 0 and < 60, $"{s.Key}: {s.Value} of 2000"));
    }

    [Fact]
    public void Risk_2_no_sentence_names_a_cause_or_calls_it_better()
    {
        var some = Change(After20(Times(8, 1.4)))!;
        List<string> said =
        [
            .. from measure in Measures from over in new[] { true, false } from gaps in new[] { true, false }
               select Changed.Say(some with { Measure = measure, Over = over, Gaps = gaps }),
            .. from late in Enumerable.Range(0, 9) from others in Enumerable.Range(0, 9)
               let sentence = Together.Say(Descents(8, late, 8, others)) where sentence is not null select sentence,
        ];
        Assert.Equal(28, said.Take(28).Distinct().Count());
        Assert.True(said.Count > 28);
        Assert.All(said, s => Assert.DoesNotMatch(new Regex(
            @"\b(because|leads? to|led to|due to|causes?|caused|makes?|made|therefore|thanks to|so that|results? in|better|worse|improved?)\b", RegexOptions.IgnoreCase), s));
        Assert.All(said, s => Assert.Matches(@"^[\x20-\x7E]+\.$", s));
    }
}
