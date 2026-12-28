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
        double? g = 1.3, string? type = "XTWN", double? speed = 15, double? point = 1500, double? air = 0, double? pushback = 45)
    {
        var row = Row(day, stable: stable, type: type);
        return row with
        {
            Flight = row.Flight with
            {
                StartAt = pushback is { } minutes ? row.Flight.OffBlocks!.Value.AddMinutes(-minutes) : null,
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

    private static List<BookRow> DescentRows(int late, int lateStable, int others, int othersStable) => Book(
        (lateStable, d => Flight(d, 5)), (late - lateStable, d => Flight(d, 5, false)),
        (othersStable, d => Flight(d)), (others - othersStable, d => Flight(d, stable: false)));

    private static PairView Descents(int late, int lateStable, int others, int othersStable) =>
        Together.DescentAndStable(DescentRows(late, lateStable, others, othersStable), "XTWN");

    private static string? Say(int late, int lateStable, int others, int othersStable) => Say(DescentRows(late, lateStable, others, othersStable));

    private static string? Say(IReadOnlyList<BookRow> rows) => Together.DescentLink(rows) is { } link ? Together.Say(link) : null;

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
        Assert.Equal("Started down more than 2 min late: stable at 1,000 ft on 4 of 12 flights. All others: on 40 of 50.", Say(12, 4, 50, 40));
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
        Assert.Null(Say(late, 0, others, others));
        Assert.True(Descents(8, 0, 8, 8).Enough);
    }

    [Fact]
    public void The_sentence_comes_at_46_points_and_not_just_under_and_the_counts_at_any_difference()
    {
        Assert.NotNull(Say(20, 10, 20, 20));
        Assert.NotNull(Say(20, 20, 20, 10));
        // 50 of 100 against 96 of 100, and against 95.
        Assert.NotNull(Say(10, 5, 100, 96));
        var under = Descents(10, 5, 100, 95);
        Assert.Null(Say(10, 5, 100, 95));
        Assert.Equal((5, 95), (under.First.Met, under.Second.Met));
        // It needs what two groups of 10 carry.
        Assert.NotNull(Say(10, 0, 10, 10));
        Assert.Null(Say(10, 0, 9, 9));
        Assert.NotNull(Say(8, 0, 14, 14));
        Assert.Null(Say(8, 0, 13, 13));
        var same = Descents(10, 9, 10, 9);
        Assert.Equal((9, 9), (same.First.Met, same.Second.Met));
    }

    [Fact]
    public void The_sentence_is_over_all_types_together_and_the_question_over_one()
    {
        var rows = Book((5, d => Flight(d, 5, false)), (5, d => Flight(d, 5, false, type: "XQAD")), (6, d => Flight(d)), (5, d => Flight(d, type: "XQAD")),
            (1, d => Flight(d, type: null)));
        const string Counts = "Started down more than 2 min late: stable at 1,000 ft on 0 of 10 flights. All others: on 11 of 11.";
        Assert.Equal(Counts + " Counted over all your types.", Say(rows));
        // A type with flights in one group alone says nothing, and its flights are not in the counts.
        Assert.Equal(Counts + " Counted over 2 of your 3 types.", Say([.. rows, .. Enumerable.Range(22, 9).Select(d => Flight(d, stable: false, type: "XTRI"))]));
        Assert.Equal((5, 6), (Together.DescentAndStable(rows, "XTWN").First.Count, Together.DescentAndStable(rows, "XTWN").Second.Count));
    }

    /// <summary>For each type: late flights, how many of them stable, the others, how many of them stable.</summary>
    private static List<BookRow> OnTypes(params (int Late, int LateStable, int Others, int OthersStable)[] types) =>
        types.SelectMany((t, i) => DescentRows(t.Late, t.LateStable, t.Others, t.OthersStable).Select(r => r with { Aircraft = Types[i] })).ToList();

    [Fact]
    public void A_difference_between_the_types_and_not_inside_them_is_no_link()
    {
        // Late and never stable on one type, on time and always stable on the other: 1 of 25 against 40 of 48 in all.
        Assert.Null(Say(OnTypes((1, 1, 40, 40), (24, 0, 8, 0))));
        // 46 points inside each type.
        Assert.NotNull(Say(OnTypes((100, 54, 100, 100), (50, 0, 50, 23))));
        // The same inside each, but 108 of 208 against 56 of 110 in all: the counts would say the opposite.
        Assert.Null(Say(OnTypes((200, 108, 10, 10), (8, 0, 100, 46))));
        // About 50 points inside, and in all 60 of 200 against 110 of 200, then against 109: at 25 points the counts show it, under that not.
        Assert.NotNull(Say(OnTypes((150, 60, 50, 50), (50, 0, 150, 60))));
        Assert.Null(Say(OnTypes((150, 60, 50, 50), (50, 0, 150, 59))));
        Assert.NotNull(Say(OnTypes((50, 50, 150, 60), (150, 60, 50, 0))));
        // One late flight on a type says little beside its 40 others: 0 points on 20 and 20, 100 on 1 and 40.
        Assert.Null(Say(OnTypes((20, 20, 20, 20), (1, 0, 40, 40))));
    }

    [Fact]
    public void Crosswind_is_10_kt_and_more_from_either_side_against_under_5()
    {
        var rows = Book((4, d => Flight(d, wind: 10, off: 30)), (4, d => Flight(d, wind: -14, off: -50)), (5, d => Flight(d, wind: 7, off: 400)),
            (4, d => Flight(d, wind: 4.4, off: -10)), (4, d => Flight(d, wind: -0.3, off: 10)), (3, d => Flight(d, wind: null, off: 400)),
            (3, d => Flight(d, wind: 20, off: null)));
        var pair = Together.CrosswindAndCentreline(rows, "XTWN", _ => true);
        Assert.Equal(new PairView(new("across", 8, null, 40), new("calm", 8, null, 10)) { Difference = Together.There }, pair);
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
        Assert.Equal(new PairView(new("night", 8, null, 1.27), new("day", 9, null, 1.4)) { Difference = Together.There }, pair);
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
    public void A_change_off_the_centreline_is_told_only_from_20_ft_between_the_middles()
    {
        // 40 landings with their middle at 20 ft, 30 of them no farther than that, then 20 others, from either side.
        ChangedView? Then(double off) => Change(Book((10, d => Flight(d, off: 10)), (20, d => Flight(d, off: -20)), (10, d => Flight(d, off: 60)),
            (20, d => Flight(d, off: off))), Usual.Centreline);
        Assert.Null(Then(30));
        Assert.True(Then(40)!.Over);
        Assert.True(Then(-40)!.Over);
        // Half of them at 30 and half at 40: 15 ft between the middles.
        Assert.Null(Change(Book((10, d => Flight(d, off: 10)), (30, d => Flight(d, off: 20)), (20, d => Flight(d, off: d % 2 == 0 ? 30 : 40))), Usual.Centreline));
        // Nearer: from 40 to 30 is not told, to 20 is.
        ChangedView? Nearer(double off) => Change(Book((40, d => Flight(d, off: 40)), (20, d => Flight(d, off: off))), Usual.Centreline);
        Assert.Null(Nearer(30));
        Assert.False(Nearer(20)!.Over);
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
        Assert.Equal("20 of your last 20 landings wayPoint knows enough about were higher in G than 30 of the 40 before them.", Changed.Say(gaps));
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

    /// <summary>How a pilot flies one type: the middle start of descent, and the shares that are stable, after a late start and else.</summary>
    private sealed record Habit(double Descent, double Stable, double LateStable);

    private static readonly string[] Types = ["XTWN", "XQAD", "XTRI", "XREG"];

    /// <summary>One value in ten can't be told in the books that ask how often a sentence comes.</summary>
    private const double Unknown = 0.1;

    /// <summary>
    /// A book of as many types as there are habits, mixed. No value has to do with another, but for what is asked: the
    /// stable share after a late start of descent, and from one flight on every value so many spreads higher.
    /// </summary>
    private static List<BookRow> Invented(Random random, int flights, Habit[] habits, double unknown = 0, double higher = 0, int from = 0) =>
        Enumerable.Range(0, flights).Select(day =>
        {
            double Of(string measure, double middle)
            {
                // Twelve even ones make a bell with a spread of 1.
                var bell = Enumerable.Range(0, 12).Sum(_ => random.NextDouble()) - 6;
                return middle + Spread[measure] * (bell + (day >= from ? higher : 0));
            }
            bool Told() => unknown == 0 || random.NextDouble() >= unknown;
            double? Maybe(double value) => Told() ? value : null;
            var type = habits.Length == 1 ? 0 : random.Next(habits.Length);
            var habit = habits[type];
            var late = Of(Usual.Descent, habit.Descent);
            var stable = random.NextDouble() < (late > InsightsRules.DescentMinutes ? habit.LateStable : habit.Stable);
            return Flight(day, Maybe(late), Told() ? stable : null, g: Maybe(Of(Usual.Touchdown, 1.35)),
                off: Maybe(Of(Usual.Centreline, 40)), speed: Maybe(Of(Usual.Speed, 15)), point: Maybe(Of(Usual.Point, 2000)),
                air: Maybe(Of(Usual.AirTime, 0)), pushback: Maybe(Of(Usual.Pushback, 60)), type: Types[type]);
        }).ToList();

    /// <summary>On each type from a tenth to half of the flights start down late, and from 50 to 95 of 100 are stable, late or not.</summary>
    private static Habit[] NoLink(Random random, int types) => Enumerable.Range(0, types).Select(_ =>
    {
        var (descent, stable) = (-0.5 + random.NextDouble() * 2.5, 0.5 + random.NextDouble() * 0.45);
        return new Habit(descent, stable, stable);
    }).ToArray();

    /// <summary>
    /// Types that are flown quite differently, and no link inside any: every other one is started down late on 10 of 100
    /// flights and is stable on 95, the rest on 60 and 60.
    /// </summary>
    private static Habit[] Apart(int types) =>
        Enumerable.Range(0, types).Select(i => i % 2 == 0 ? new Habit(-0.56, 0.95, 0.95) : new Habit(2.51, 0.6, 0.6)).ToArray();

    /// <summary>
    /// The number of flights at the first look that has the sentence. Null: none ever has. A look is after every flight, and
    /// is for the type of that flight.
    /// </summary>
    private static int? First(List<BookRow> book, int from, Func<IReadOnlyList<BookRow>, string, bool> says) =>
        Enumerable.Range(from, book.Count - from + 1).Cast<int?>()
            .FirstOrDefault(n => says(book.GetRange(0, n!.Value), book[n.Value - 1].Aircraft!));

    private static bool Changes(IReadOnlyList<BookRow> rows, string type, string measure) => Changed.Of(rows, measure, type, _ => true) is not null;

    private static bool GoesWith(IReadOnlyList<BookRow> rows, string _) => Together.DescentLink(rows) is not null;

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(4, false)]
    [InlineData(2, true)]
    [InlineData(4, true)]
    public void Risk_1_of_100_pilots_without_a_change_or_a_link_about_5_at_most_ever_read_one_of_the_sentences(int types, bool apart)
    {
        const int Books = 2000;
        var said = new System.Collections.Concurrent.ConcurrentBag<string>();
        var any = 0;
        Parallel.For(0, Books, i =>
        {
            var random = new Random(1160000 + i);
            var book = Invented(random, 100, apart ? Apart(types) : NoLink(random, types), Unknown);
            List<string> wrong = [.. Measures.Where(m => First(book, InsightsRules.ChangedFrom, (rows, type) => Changes(rows, type, m)) is not null)];
            if (First(book, 2 * InsightsRules.GroupFlights, GoesWith) is not null) wrong.Add("goesWith");
            foreach (var id in wrong) said.Add(id);
            if (wrong.Count > 0) Interlocked.Increment(ref any);
        });
        var each = string.Join(", ", said.CountBy(s => s).OrderBy(s => s.Key).Select(s => $"{s.Key} {s.Value}"));
        output.WriteLine($"{types} types{(apart ? " apart" : "")}: {any} of {Books}: {each}");
        Assert.True(any <= 0.05 * Books, $"{any} of {Books}: {each}");
    }

    /// <summary>What the limits cost: so many of 100 pilots at least see a change as large as this within 60 flights, fewer off the centreline.</summary>
    [Theory]
    [InlineData(1.5, 50, 0)]
    [InlineData(1.75, 75, 0)]
    [InlineData(2, 90, 45)]
    [InlineData(2.5, 95, 90)]
    [InlineData(3, 95, 95)]
    public void A_real_change_is_seen(double spreads, int leastOf100, int leastOffTheCentreline)
    {
        const int Books = 400;
        var seen = Measures.ToDictionary(m => m, _ => new System.Collections.Concurrent.ConcurrentBag<int>());
        Parallel.For(0, Books, i =>
        {
            var book = Invented(new Random(1160000 + i), 120, [new(0, 0.8, 0.8)], higher: spreads, from: 60);
            foreach (var measure in Measures)
                if (First(book, 61, (rows, _) => Change(rows, measure) is { Over: true }) is { } at) seen[measure].Add(at - 60);
        });
        foreach (var (measure, flights) in seen)
        {
            int? After(double share) => flights.Order().Cast<int?>().ElementAtOrDefault((int)(share * Books) - 1);
            output.WriteLine($"{measure} +{spreads * Spread[measure]}: {100.0 * flights.Count / Books} of 100, half after {After(0.5)}, 80 after {After(0.8)}");
            Assert.True(100 * flights.Count >= (measure == Usual.Centreline ? leastOffTheCentreline : leastOf100) * Books, $"{measure}: {flights.Count} of {Books}");
        }
    }

    /// <summary>Three of ten start down late, 90 of 100 others are stable: at least so many of 100 pilots see it within 100 flights.</summary>
    [Theory]
    [InlineData(1, 0.4, 80)]
    [InlineData(1, 0.3, 90)]
    [InlineData(1, 0.2, 95)]
    [InlineData(2, 0.4, 80)]
    [InlineData(2, 0.3, 90)]
    [InlineData(2, 0.2, 95)]
    [InlineData(4, 0.4, 80)]
    [InlineData(4, 0.3, 90)]
    [InlineData(4, 0.2, 95)]
    public void A_real_link_is_seen(int types, double lateStable, int leastOf100)
    {
        const int Books = 1000;
        var habits = Enumerable.Repeat(new Habit(0.95, 0.9, lateStable), types).ToArray();
        var told = Enumerable.Range(0, Books).Select(i => First(Invented(new Random(1160000 + i), 100, habits, Unknown), 2 * InsightsRules.GroupFlights, GoesWith))
            .OfType<int>().Order().ToList();
        int? After(double share) => told.Cast<int?>().ElementAtOrDefault((int)(share * Books) - 1);
        output.WriteLine($"{types} types, 0.9 against {lateStable}: {100.0 * told.Count / Books} of 100, half after {After(0.5)}, 80 after {After(0.8)}");
        Assert.True(100 * told.Count >= leastOf100 * Books, $"{told.Count} of {Books}");
    }

    [Fact]
    public void Risk_2_no_sentence_names_a_cause_or_calls_it_better()
    {
        var some = Change(After40(Times(20, 1.5)))!;
        List<string> said =
        [
            .. from measure in Measures from over in new[] { true, false } from gaps in new[] { true, false }
               select Changed.Say(some with { Measure = measure, Over = over, Gaps = gaps }),
            .. from late in Enumerable.Range(0, 11) from others in Enumerable.Range(0, 11)
               let sentence = Say(10, late, 10, others) where sentence is not null select sentence,
        ];
        Assert.Equal(28, said.Take(28).Distinct().Count());
        Assert.True(said.Count > 28);
        Assert.All(said, s => Assert.DoesNotMatch(new Regex(
            @"\b(because|leads? to|led to|due to|causes?|caused|makes?|made|therefore|thanks to|so that|results? in|better|worse|improved?)\b", RegexOptions.IgnoreCase), s));
        Assert.All(said, s => Assert.Matches(@"^[\x20-\x7E]+\.$", s));
    }
}
