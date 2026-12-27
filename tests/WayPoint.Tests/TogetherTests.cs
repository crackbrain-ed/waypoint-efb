using System.Text.RegularExpressions;
using WayPoint.Core.Insights;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

/// <summary>Two groups of flights side by side, and what changed.</summary>
public sealed class TogetherTests(Xunit.Abstractions.ITestOutputHelper output)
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

    /// <summary>40 landings from 1.00 to 1.39 G, 30 of them up to 1.29 and 30 from 1.10 on, then others.</summary>
    private static List<BookRow> After40(params double?[] g) =>
        Book([(40, d => Flight(d, g: 1 + (d * 7 % 40) * 0.01)), .. g.Select(v => (1, (Func<int, BookRow>)(d => Flight(d, g: v))))]);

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
    public void The_sentence_comes_at_42_points_and_not_just_under_and_the_counts_at_any_difference()
    {
        Assert.NotNull(Together.Say(Descents(20, 10, 20, 19)));
        Assert.NotNull(Together.Say(Descents(20, 19, 20, 10)));
        // 50 of 100 against 92 of 100, and against 91.
        Assert.NotNull(Together.Say(Descents(10, 5, 100, 92)));
        var under = Descents(10, 5, 100, 91);
        Assert.Null(Together.Say(under));
        Assert.Equal((5, 91), (under.First.Met, under.Second.Met));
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
    public void Changed_is_16_of_the_last_20_beyond_30_of_the_40_before()
    {
        var over = Change(After40([.. Times(16, 1.3), .. Times(4, 1.2)]))!;
        Assert.Equal((Usual.Touchdown, true, 16, false), (over.Measure, over.Over, over.Count, over.Gaps));
        Assert.Equal("16 of your last 20 landings were higher in G than 30 of the 40 before them.", Changed.Say(over));
        var under = Change(After40([.. Times(3, 1.39), .. Times(17, 1.09)]))!;
        Assert.Equal("17 of your last 20 landings were lower in G than 30 of the 40 before them.", Changed.Say(under));
        // One fewer, and as high or as low as the 30th.
        Assert.Null(Change(After40([.. Times(15, 1.3), .. Times(5, 1.2)])));
        Assert.Null(Change(After40([.. Times(15, 1.09), .. Times(5, 1.2)])));
        Assert.Null(Change(After40(Times(20, 1.29))));
        Assert.Null(Change(After40(Times(20, 1.1))));
        // Under 60 values nothing changed, whatever they are.
        Assert.NotNull(Change(After40(Times(20, 1.5))));
        Assert.Null(Change(After40(Times(20, 1.5)).Skip(1).ToList()));
    }

    [Fact]
    public void A_change_is_dated_by_the_flight_it_came_with_while_it_lasts()
    {
        Assert.Equal("f59", Change(After40(Times(20, 1.5)))!.Since.Flight.Id);
        Assert.Equal("f59", Change(After40(Times(23, 1.5)))!.Since.Flight.Id);
        // Five as before are too many. When the first of the others is out of the 20 it is one, from that flight on.
        Assert.Equal("f61", Change(After40([1.2, 1.2, .. Times(13, 1.5), .. Times(4, 1.2), .. Times(3, 1.5)]))!.Since.Flight.Id);
    }

    [Fact]
    public void Values_that_cant_be_told_are_passed_over_and_the_sentence_says_so()
    {
        var gaps = Change(After40([.. Times(10, 1.5), null, .. Times(10, 1.5)]))!;
        Assert.True(gaps.Gaps);
        Assert.Equal("20 of your last 20 landings that can be told were higher in G than 30 of the 40 before them.", Changed.Say(gaps));
        Assert.True(Change(After40([.. Times(20, 1.5), null]))!.Gaps);
        // One before the twenty is no part of what is said of them.
        Assert.False(Change(After40([null, .. Times(20, 1.5)]))!.Gaps);
        // One that can't be read may have been of the type, also when the flight before it was not.
        var rows = After40(Times(21, 1.5));
        rows[50] = Flight(50, type: "XQAD") with { UnreadableAfter = true };
        Assert.True(Change(rows)!.Gaps);
        rows[50] = rows[50] with { UnreadableAfter = false };
        Assert.False(Change(rows)!.Gaps);
    }

    [Fact]
    public void A_change_counts_inside_the_type_but_for_air_time_and_the_ground()
    {
        var rows = Book((40, d => Flight(d, d % 3, air: d % 3, pushback: 40 + d % 3)), (20, d => Flight(d, 9, air: 9, pushback: 70, type: "XQAD")));
        Assert.Null(Change(rows, Usual.Descent));
        Assert.True(Change(rows, Usual.AirTime)!.Over);
        Assert.True(Change(rows, Usual.Pushback)!.Over);
        Assert.Null(Changed.Of(Book((40, d => Flight(d, d % 3, type: null)), (20, d => Flight(d, 9, type: null))), Usual.Descent, null, _ => true));
    }

    /// <summary>How far each measure goes up and down from flight to flight in the invented books, in its unit.</summary>
    private static readonly Dictionary<string, double> Spread = new()
    {
        [Usual.Descent] = 2, [Usual.Speed] = 5, [Usual.Touchdown] = 0.1, [Usual.Point] = 400,
        [Usual.Centreline] = 10, [Usual.AirTime] = 3, [Usual.Pushback] = 10,
    };

    /// <summary>
    /// A book of one type where no value has to do with another, but for what is asked: a share that is stable after a late
    /// start of descent, and from one flight on every value so many spreads higher.
    /// </summary>
    private static List<BookRow> Invented(Random random, int flights, double descent, double stable, double lateStable, double higher = 0, int from = 0) =>
        Enumerable.Range(0, flights).Select(day =>
        {
            double Of(string measure, double middle)
            {
                // Twelve even ones make a bell with a spread of 1.
                var bell = Enumerable.Range(0, 12).Sum(_ => random.NextDouble()) - 6;
                return middle + Spread[measure] * (bell + (day >= from ? higher : 0));
            }
            var late = Of(Usual.Descent, descent);
            return Flight(day, late, random.NextDouble() < (late > 2 ? lateStable : stable), g: Of(Usual.Touchdown, 1.35),
                off: Of(Usual.Centreline, 40), speed: Of(Usual.Speed, 15), point: Of(Usual.Point, 2000), air: Of(Usual.AirTime, 0),
                pushback: Of(Usual.Pushback, 60));
        }).ToList();

    /// <summary>From a tenth to half of the flights start down late, and from 50 to 95 of 100 are stable.</summary>
    private static (double Descent, double Stable) Pilot(Random random) => (-0.5 + random.NextDouble() * 2.5, 0.5 + random.NextDouble() * 0.45);

    /// <summary>The number of flights at the first look that has the sentence. Null: none ever has.</summary>
    private static int? First(List<BookRow> book, int from, Func<IReadOnlyList<BookRow>, bool> says) =>
        Enumerable.Range(from, book.Count - from + 1).Cast<int?>().FirstOrDefault(n => says(book.GetRange(0, n!.Value)));

    private static bool GoesWith(IReadOnlyList<BookRow> rows) => Together.Say(Together.DescentAndStable(rows, "XTWN")) is not null;

    [Fact]
    public void Risk_1_of_100_pilots_without_a_change_or_a_link_about_5_at_most_ever_read_one_of_the_sentences()
    {
        const int Books = 2000;
        var said = new System.Collections.Concurrent.ConcurrentBag<string>();
        var any = 0;
        Parallel.For(0, Books, i =>
        {
            var random = new Random(1160000 + i);
            var (descent, stable) = Pilot(random);
            var book = Invented(random, 100, descent, stable, stable);
            List<string> wrong = [.. Measures.Where(m => First(book, InsightsRules.ChangedFrom, rows => Change(rows, m) is not null) is not null)];
            if (First(book, 2 * InsightsRules.GroupFlights, GoesWith) is not null) wrong.Add("goesWith");
            foreach (var id in wrong) said.Add(id);
            if (wrong.Count > 0) Interlocked.Increment(ref any);
        });
        var each = string.Join(", ", said.CountBy(s => s).OrderBy(s => s.Key).Select(s => $"{s.Key} {s.Value}"));
        output.WriteLine($"{any} of {Books}: {each}");
        Assert.True(any <= 0.05 * Books, $"{any} of {Books}: {each}");
    }

    /// <summary>What the limits cost: so many of 100 pilots at least see a change as large as this within 60 flights, whatever the measure.</summary>
    [Theory]
    [InlineData(1.5, 25)]
    [InlineData(1.75, 40)]
    [InlineData(2, 60)]
    [InlineData(2.5, 80)]
    public void A_real_change_is_seen(double spreads, int leastOf100)
    {
        const int Books = 400;
        var seen = Measures.ToDictionary(m => m, _ => new System.Collections.Concurrent.ConcurrentBag<int>());
        Parallel.For(0, Books, i =>
        {
            var book = Invented(new Random(1160000 + i), 120, 0, 0.8, 0.8, spreads, 60);
            foreach (var measure in Measures)
                if (First(book, 61, rows => Change(rows, measure) is { Over: true }) is { } at) seen[measure].Add(at - 60);
        });
        foreach (var (measure, flights) in seen)
        {
            int? After(double share) => flights.Order().Cast<int?>().ElementAtOrDefault((int)(share * Books) - 1);
            output.WriteLine($"{measure} +{spreads * Spread[measure]}: {100.0 * flights.Count / Books} of 100, half after {After(0.5)}, 80 after {After(0.8)}");
            Assert.True(100 * flights.Count >= leastOf100 * Books, $"{measure}: {flights.Count} of {Books}");
        }
    }

    [Theory]
    [InlineData(0.9, 0.5)]
    [InlineData(0.9, 0.4)]
    [InlineData(0.9, 0.3)]
    [InlineData(0.9, 0.2)]
    public void A_real_link_is_seen(double stable, double lateStable)
    {
        const int Books = 1000;
        // 3 of 10 start down late.
        var seen = Enumerable.Range(0, Books).Select(i => First(Invented(new Random(1160000 + i), 100, 0.95, stable, lateStable), 16, GoesWith))
            .Order().ToList();
        var told = seen.OfType<int>().ToList();
        int? After(double share) => told.Cast<int?>().ElementAtOrDefault((int)(share * Books) - 1);
        output.WriteLine($"{stable} against {lateStable}: {100.0 * told.Count / Books} of 100, half after {After(0.5)}, 80 after {After(0.8)}");
        Assert.True(told.Count >= Books / 2);
    }

    [Fact]
    public void Risk_2_no_sentence_names_a_cause_or_calls_it_better()
    {
        var some = Change(After40(Times(20, 1.5)))!;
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
