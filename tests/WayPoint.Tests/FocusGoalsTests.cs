using System.Text.RegularExpressions;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

public class FocusGoalsTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static readonly GoalChoice Stable = new("stable");

    private static CoachingView View(IReadOnlyList<BookRow> rows, params CoachingRow[] stored) =>
        FocusGoals.View(rows, rows.Count, stored, Day0.AddDays(100), TimeZoneInfo.Utc, ScoreDraft.Current, All);

    /// <summary>Every landing's centreline counts.</summary>
    private static readonly Func<BookRow, bool> All = _ => true;

    private static CoachingRow Picked(string id, int day = 0, double? from = null, double? to = null) => new("goal", id, Day0.AddDays(day), null, from, to);

    private static bool? Judge(string id, BookRow row) => FocusGoals.Judge(new(id), row, All);

    private static string? Pick(IReadOnlyList<BookRow> rows) => FocusGoals.Suggest(rows, All)?.Goal.Id;

    /// <summary>A flight with the values the goals look at.</summary>
    private static BookRow Flight(int day, bool? stable = true, double? g = 1.3, double? late = 0, double? point = 1500, double? off = 10,
        string? type = "XTWN", double? rate = 150)
    {
        var row = Row(day, stable: stable, type: type, rate: rate);
        return row with
        {
            Flight = row.Flight with
            {
                Metrics = [Told("landing.rate", rate), Told("landing.g", g), Told("flight.topOfDescent", 90 + late),
                    Told("flight.topOfDescentPlan", 90), Told("landing.point", point), Told("landing.centreline", off)],
            },
        };
    }

    /// <summary>
    /// A pilot who changes nothing: each goal is missed by its own share, one value in ten can't be told. The goal is the one
    /// wayPoint names, picked on the flight it is first named after so many flights. At each number of flights since: 1 for
    /// fewer misses of 100 than before, 0 for as many or more.
    /// </summary>
    private static Dictionary<int, bool>? NothingChanged(Random random, double[] shares, int after)
    {
        bool Missed(int i) => random.NextDouble() < shares[i];
        T? Maybe<T>(T value) where T : struct => random.NextDouble() < 0.1 ? null : value;
        var book = Enumerable.Range(0, after + 120).Select(day => Flight(day, Maybe(!Missed(0)), Maybe(Missed(1) ? 1.7 : 1.3),
            Maybe(Missed(2) ? 5d : 0), Maybe(Missed(3) ? 3000d : 1500), Maybe(Missed(4) ? 40d : 10))).ToList();
        for (var flights = after; flights <= after + 60; flights++)
        {
            if (FocusGoals.Suggest(book.GetRange(0, flights), All) is not { Goal: { } goal }) continue;
            Dictionary<int, bool> fewer = [];
            for (var now = flights + 1; now <= book.Count; now++)
            {
                var (since, before) = Counts(goal, flights, book.GetRange(0, now));
                fewer.TryAdd(since.Judged, (double)since.Missed / since.Judged < (double)before.Missed / before.Judged);
                if (since.Judged >= 40) return fewer;
            }
        }
        return null;
    }

    private static (MissView Since, MissView Before) Counts(GoalChoice goal, int picked, IReadOnlyList<BookRow> rows)
    {
        var view = FocusGoals.Since(goal, Day0.AddDays(picked).AddHours(-1), rows, All);
        return (view.Since, view.Before);
    }

    [Theory]
    [InlineData("alike", 10)]
    [InlineData("alike", 40)]
    [InlineData("own", 10)]
    [InlineData("own", 40)]
    [InlineData("noPlace", 10)]
    [InlineData("noPlace", 40)]
    public void A_goal_picked_after_a_weak_stretch_is_mostly_missed_less_without_any_change(string kind, int after)
    {
        const int Books = 500;
        var said = new System.Collections.Concurrent.ConcurrentBag<Dictionary<int, bool>>();
        // Two at a time: the tests of the program beside it wait for an answer.
        Parallel.For(0, Books, new ParallelOptions { MaxDegreeOfParallelism = 2 }, i =>
        {
            var random = new Random(1164000 + i);
            var shares = Enumerable.Range(0, 5).Select(m => kind == "alike" ? 0.25 : kind == "noPlace" && m > 2 ? 0 : 0.05 + random.NextDouble() * 0.45).ToArray();
            if (NothingChanged(random, shares, after) is { } fewer) said.Add(fewer);
        });
        double Share(int flights) => 100.0 * said.Count(f => f.GetValueOrDefault(flights)) / said.Count(f => f.ContainsKey(flights));
        var ever = 100.0 * said.Count(f => f.Any(x => x.Key >= 8 && x.Value)) / said.Count;
        output.WriteLine($"{kind} after {after}: {said.Count}: 8: {Share(8):0}, 12: {Share(12):0}, 20: {Share(20):0}, 40: {Share(40):0}, ever {ever:0}");
        // That is why the sentence never calls it a change.
        Assert.All([8, 12, 20, 40], n => Assert.True(Share(n) > 55, $"{n}: {Share(n)}"));
    }

    [Theory]
    [InlineData(1500.0, true)]
    // Judged as it is shown, to 100 ft: 2,500 and 2,600.
    [InlineData(2549.0, true)]
    [InlineData(2551.0, false)]
    [InlineData(0.0, true)]
    // Before the threshold, also where it is shown as 0.
    [InlineData(-1.0, false)]
    [InlineData(-30.0, false)]
    [InlineData(-80.0, false)]
    [InlineData(null, null)]
    public void Past_the_threshold_is_met_up_to_2500_ft(double? feet, bool? met) =>
        Assert.Equal(met, Judge("threshold", Flight(0, point: feet)));

    [Theory]
    [InlineData(20.0, true)]
    [InlineData(-24.0, true)]
    [InlineData(26.0, false)]
    [InlineData(-26.0, false)]
    [InlineData(null, null)]
    public void Off_the_centreline_is_met_up_to_20_ft_on_either_side(double? feet, bool? met)
    {
        Assert.Equal(met, Judge("centreline", Flight(0, off: feet)));
        // Scenery that does not fit the list: it can't be told.
        Assert.Null(FocusGoals.Judge(new("centreline"), Flight(0, off: feet), _ => false));
    }

    [Fact]
    public void A_goal_of_the_runway_is_on_offer_only_once_a_flight_can_be_judged_for_it()
    {
        string[] today = ["stable", "touchdown", "rate", "descent", "pushback"];
        Assert.Equal(today, View(Rows(20)).Choices);
        Assert.Equal([.. today, "threshold"], View([.. Rows(20), Flight(20, off: null)]).Choices);
        Assert.Equal([.. today, "threshold", "centreline"], View([Flight(0), .. Rows(20, i => Row(i + 1))]).Choices);
        // One the pilot has stays, and a flight without the value is neither met nor missed.
        var view = View(Rows(20), Picked("centreline"));
        Assert.Equal([.. today, "centreline"], view.Choices);
        Assert.Equal(("centreline", 0, 0, 20), (view.Goals.Single().Id, view.Goals.Single().Last.Count, view.Goals.Single().Met, view.Goals.Single().Unjudged));
        Assert.Equal(new MissView(0, 0, 20), FocusGoals.Misses(new("centreline"), Rows(20), All));
    }

    [Fact]
    public void The_goal_missed_most_often_is_named_from_10_flights_on_a_type_and_3_misses()
    {
        BookRow Of(int day, int unstable, int far) => Flight(day, stable: day >= unstable, point: day < far ? 3000 : 1500);
        Assert.Null(Pick(Rows(9, i => Of(i, 5, 6))));
        Assert.Equal("threshold", Pick(Rows(10, i => Of(i, 5, 6))));
        Assert.Equal("stable", Pick(Rows(10, i => Of(i, 6, 5))));
        // Equal: the first in their order.
        Assert.Equal("stable", Pick(Rows(10, i => Of(i, 5, 5))));
        Assert.Equal("stable", Pick(Rows(10, i => Of(i, 3, 2))));
        Assert.Null(Pick(Rows(10, i => Of(i, 2, 2))));
        Assert.Equal("centreline", Pick(Rows(10, i => Flight(i, off: i < 3 ? 40 : 10))));
        // Nothing missed three times at 10 flights: named with the flight that makes it so, and then it stays until 20.
        Assert.Null(Pick(Rows(12, i => Flight(i, late: i >= 10 ? 5 : 0))));
        var later = Rows(20, i => Flight(i, late: i is >= 10 and < 13 ? 5 : 0, g: i >= 13 ? 1.7 : 1.3));
        Assert.All([13, 16, 19], n => Assert.Equal("descent", Pick(later.Take(n).ToList())));
        Assert.Equal("touchdown", Pick(later));
    }

    [Fact]
    public void It_goes_by_the_type_flown_last_and_over_all_types_never_by_the_runway()
    {
        NamedGoal? Named(IReadOnlyList<BookRow> rows) => FocusGoals.Suggest(rows, All);
        BookRow Quad(int day, double g = 1.3) => Flight(day, type: "XQAD", point: 4000, off: 90, g: g);
        BookRow Twin(int day) => Flight(day, stable: day >= 4);
        // At 20 flights the type flown last has 8: all types, and none of the runway.
        Assert.Equal(new(new("stable"), null), Named(Rows(20, i => i < 12 ? Twin(i) : Quad(i))));
        Assert.Equal(new(new("touchdown"), null), Named(Rows(20, i => i < 12 ? Twin(i) : Quad(i, 1.7))));
        // It has 10.
        Assert.Equal(new(new("threshold"), "XQAD"), Named(Rows(20, i => i < 10 ? Twin(i) : Quad(i))));
        // One whose type is not known.
        Assert.Equal(new(new("stable"), null), Named([.. Rows(19, Twin), Flight(19, type: null, point: 4000)]));
    }

    [Fact]
    public void With_two_types_in_turn_the_name_and_its_type_change_only_at_a_step()
    {
        // The twin is never stable, the quad always lands long; from flight 30 on it is the other way round.
        BookRow Of(int i)
        {
            var twin = i % 2 == 0;
            return Flight(i, stable: twin == i >= 30, point: twin == i >= 30 ? 3000 : 1500, type: twin ? "XTWN" : "XQAD");
        }
        var rows = Rows(60, Of);
        var named = Enumerable.Range(1, 60).Select(n => FocusGoals.Suggest(rows.Take(n).ToList(), All)).ToList();
        // The twin's tenth flight is the 19th of all.
        Assert.All(named.Take(18), Assert.Null);
        Assert.Equal(new(new("stable"), "XTWN"), named[18]);
        Assert.All(Enumerable.Range(20, 41), n => Assert.Equal(named[n / 20 * 20 - 1], named[n - 1]));
        Assert.Equal(new(new("threshold"), "XQAD"), named[19]);
        Assert.Equal("XQAD", named[59]!.Type);
        Assert.NotEqual(named[19], named[59]);
        // The last five are of that type, also after a flight on the other one.
        var goal = View(rows.Take(25).ToList()).Goals.Single();
        Assert.Equal(("threshold", "XQAD", 0, 5, 0), (goal.Id, goal.Type, goal.Met, goal.Last.Count, goal.Unjudged));
        Assert.Null(View(rows, Picked("stable")).Goals.Single().Type);
    }

    [Fact]
    public void Once_the_pilot_has_picked_no_other_goal_is_named()
    {
        // Every flight is unstable, and the pilot's own goal is always met.
        var rows = Rows(60, i => Flight(i, stable: false));
        Assert.Equal(("stable", false), (View(rows).Goals.Single().Id, View(rows).Goals.Single().Chosen));
        foreach (var flights in new[] { 10, 20, 40, 60 })
            Assert.Equal(("descent", true), (View(rows.Take(flights).ToList(), Picked("descent")).Goals.Single().Id, View(rows.Take(flights).ToList(), Picked("descent")).Goals.Single().Chosen));
    }

    [Fact]
    public void The_misses_of_every_count_are_those_of_one_rule()
    {
        var random = new Random(1164);
        var rows = Rows(50, i => Flight(i, random.Next(4) == 0 ? null : random.Next(2) == 0, 1.2 + random.NextDouble() * 0.6, random.Next(-5, 6),
            random.Next(500, 4500), random.Next(-60, 61), rate: random.Next(50, 400)));
        foreach (var id in FocusGoals.Choices)
        {
            var stored = Picked(id, 30, id == "rate" ? 100 : null, id == "rate" ? 250 : null);
            var goal = new GoalChoice(id, stored.BandFrom, stored.BandTo);
            var view = FocusGoals.Since(goal, stored.At, rows, All);
            // Counted again, flight by flight.
            MissView Again(IEnumerable<BookRow> some) => new(some.Count(r => FocusGoals.Judge(goal, r, All) == false),
                some.Count(r => FocusGoals.Judge(goal, r, All) is not null), some.Count(r => FocusGoals.Judge(goal, r, All) is null));
            Assert.Equal(Again(rows.Skip(30)), view.Since);
            Assert.Equal(Again(rows.Skip(10).Take(20)), view.Before);
            var shown = View(rows, stored).Goals.Single();
            var last = rows.Where(r => FocusGoals.Judge(goal, r, All) is not null).TakeLast(5).ToList();
            Assert.Equal(last.Count - shown.Met, FocusGoals.Misses(goal, last, All).Missed);
        }
    }

    [Fact]
    public void Since_and_before_are_two_counts_on_the_type_the_goal_was_picked_on()
    {
        var goal = new GoalChoice("stable");
        SinceView At(int picked, IReadOnlyList<BookRow> rows) => FocusGoals.Since(goal, Day0.AddDays(picked), rows, All);
        var rows = Rows(27, i => Flight(i, stable: i % 3 != 0));
        Assert.Equal(new(new(2, 7, 0), new(7, 20, 0), "XTWN", false), At(20, rows));
        Assert.Equal("Missed on 2 of 7 flights since you picked it. Before: on 7 of 20 flights. Counted on the XTWN alone. Too few to call it a change.", FocusGoals.Say(At(20, rows)));
        Assert.Equal("Missed on 2 of 8 flights since you picked it. Before: on 7 of 19 flights. Counted on the XTWN alone. "
            + "Two counts, not a change. A goal is often picked after a weak stretch, and then part of a difference comes by itself.", FocusGoals.Say(At(19, rows)));
        // Too few before are too few as well.
        Assert.EndsWith(" Too few to call it a change.", FocusGoals.Say(At(7, rows)));

        // Picked on the twin: twelve flights on another type after it change nothing, nor does a type with few flights take others in.
        List<BookRow> other = [.. rows, .. Rows(12, i => Flight(27 + i, stable: false, type: "XQAD"))];
        Assert.Equal(At(20, rows), At(20, other));
        Assert.Equal(new(new(9, 9, 0), new(3, 3, 0), "XQAD", false), At(30, other));
        // What can't be judged is said, and is "more" only beside some that can.
        List<BookRow> gaps = [.. Rows(10, i => Flight(i)), Flight(10, stable: false), Flight(11, stable: null)];
        Assert.Equal("Missed on 1 of 1 flight since you picked it. Before: on 0 of 10 flights. Counted on the XTWN alone. 1 more can't be judged. Too few to call it a change.",
            FocusGoals.Say(At(10, gaps)));
        Assert.Equal("No flight since you picked it that can be judged. None before it that can be judged. Counted on the XTWN alone. 1 flight can't be judged. Too few to call it a change.",
            FocusGoals.Say(At(0, [Flight(0, stable: null)])));
        Assert.Contains(" 2 flights can't be judged. ", FocusGoals.Say(At(1, Rows(2, i => Flight(i, stable: null)))));
        Assert.StartsWith("Missed on 1 of 11 flights since you picked it. None before it that can be judged.", FocusGoals.Say(At(0, gaps)));

        // The ground has nothing to do with the type, and a type that is not known is none: all flights, and it says so.
        var ground = FocusGoals.Since(new("pushback"), Day0, other, All);
        Assert.Equal((null, true, 39), (ground.Type, ground.Mixed, ground.Since.Judged));
        Assert.Contains("Counted over all your types.", FocusGoals.Say(ground));
        Assert.Contains("Counted over all your types.", FocusGoals.Say(At(1, [Flight(0, type: null), Flight(1)])));
    }

    [Fact]
    public void What_is_said_since_credits_neither_the_goal_nor_the_pilot()
    {
        foreach (var since in Enumerable.Range(0, 13))
            foreach (var before in Enumerable.Range(0, 21))
            {
                var said = FocusGoals.Say(new(new(since, 12, 0), new(before, 20, 1), "XTWN", true));
                Assert.DoesNotMatch(new Regex(@"\b(pilots?|because|thanks to|due to|helps?|helped|works?|worked|better|worse|improved?|improvement|progress|fewer|so|well done)\b", RegexOptions.IgnoreCase), said);
                Assert.Contains("not a change", said);
                Assert.Matches(@"^[\x20-\x7E]+\.$", said);
            }
    }

    [Fact]
    public void Risk_2_a_goal_of_the_touchdown_also_says_the_place_on_the_runway_when_it_is_known()
    {
        NoteView? Note(IReadOnlyList<BookRow> rows, params CoachingRow[] stored) => View(rows, stored).Goals[0].Try;
        List<BookRow> Then(double? point) => [.. Rows(19, i => Flight(i, g: 1.7)), Flight(19, g: 1.05, point: point)];
        var note = Note(Then(3440), Picked("touchdown"))!;
        Assert.Equal(("place", "touchdownPlace", 3400d, 0d), (note.Kind, note.Topic, note.Values["point"], note.Values["before"]));
        Assert.All([-1d, -30], feet => Assert.Equal((0d, 1d), (Note(Then(feet), Picked("touchdown"))!.Values["point"], Note(Then(feet), Picked("touchdown"))!.Values["before"])));
        List<BookRow> Placed(double exact) => [.. Then(3440).Select(r => r with { Flight = r.Flight with { Metrics = [.. r.Flight.Metrics, Books.Told("landing.exact", exact)] } })];
        Assert.All([0d, 1], exact => Assert.Equal(exact, Note(Placed(exact), Picked("touchdown"))!.Values["exact"]));
        // Also with wayPoint's own pick.
        Assert.Equal("touchdown", View(Then(3440)).Goals.Single().Id);
        Assert.Equal(3400, Note(Then(3440))!.Values["point"]);
        Assert.Null(Note(Then(null), Picked("touchdown")));
        Assert.Null(FocusGoals.View([], 20, [Picked("touchdown")], Day0, TimeZoneInfo.Utc, ScoreDraft.Current, All).Goals.Single().Try);
        // Softer is not more: all up to 1.5 G meet it alike.
        Assert.All([0.9, 1.05, 1.3, 1.5], g => Assert.True(Judge("touchdown", Flight(0, g: g))));
    }

    [Theory]
    [InlineData("stable")]
    [InlineData("touchdown")]
    [InlineData("descent")]
    [InlineData("pushback")]
    [InlineData("threshold")]
    [InlineData("centreline")]
    [InlineData("rate")]
    public void Risk_4_the_seven_ids_are_taken_and_a_band_only_as_offered(string id)
    {
        Assert.Equal(7, FocusGoals.Choices.Count);
        Assert.Contains(id, FocusGoals.Choices);
        Assert.Equal(id != "rate", FocusGoals.IsValid([new(id)]));
        Assert.Equal(id == "rate", FocusGoals.IsValid([new(id, 100, 300)]) && !FocusGoals.IsValid([new(id)]));
        Assert.False(FocusGoals.IsValid([new(id.ToUpperInvariant(), 100, 300)]));
        Assert.False(FocusGoals.IsValid([new(id, 100, 300), new(id, 150, 300)]));
    }

    [Fact]
    public void A_goal_that_is_saved_again_keeps_the_moment_it_was_picked()
    {
        CoachingRow[] held = [Picked("stable", 3), Picked("rate", 4, 100, 250), new("mute", "descentLate", Day0, null, null, null)];
        var now = Day0.AddDays(9);
        // A band sent with another goal is not kept.
        Assert.Equal([held[1], held[0]], FocusGoals.Rows([new("rate", 100, 250), new("stable", 1, 2)], held, now));
        Assert.Equal([Picked("rate", 9, 150, 250), Picked("descent", 9)], FocusGoals.Rows([new("rate", 150, 250), new("descent")], held, now));
    }

    [Fact]
    public void A_flight_that_cant_be_judged_is_not_a_miss()
    {
        var goal = View(Rows(20, i => Row(i, stable: i % 2 == 0 ? null : i != 19)), Picked("stable")).Goals.Single();
        Assert.Equal([true, true, true, true, false], goal.Last);
        Assert.Equal(4, goal.Met);
    }

    [Theory]
    // Every second one of the newest nine is passed over to find five.
    [InlineData(20, 2, 5, 4)]
    // Fewer than five can be judged: every other flight was looked at.
    [InlineData(20, 10, 2, 18)]
    public void A_goal_counts_the_flights_it_passed_over(int flights, int every, int judged, int unjudged)
    {
        var goal = View(Rows(flights, i => Row(i, stable: i % every == 1 ? true : null)),
            new CoachingRow("goal", "stable", Day0, null, null, null)).Goals.Single();
        Assert.Equal((judged, unjudged), (goal.Last.Count, goal.Unjudged));
    }

    [Theory]
    [InlineData(9, 1, false)]
    [InlineData(10, 1, true)]
    [InlineData(19, 3, false)]
    [InlineData(20, 3, true)]
    public void Goals_start_at_10_flights_on_one_type_or_20_in_all(int flights, int types, bool open)
    {
        var view = View(Rows(flights, i => Row(i, type: "XTW" + i % types)), new CoachingRow("goal", "stable", Day0, null, null, null));
        Assert.Equal((open, open ? 1 : 0), (view.Open, view.Goals.Count));
    }

    [Fact]
    public void The_pick_stays_until_the_next_full_20()
    {
        // Stable is met less often than the touchdown over the first 20; afterwards every touchdown is firm.
        var rows = Rows(40, i => Row(i, stable: i >= 20 || i % 2 == 0, g: i >= 20 ? 1.6 : 1.3));
        foreach (var flights in new[] { 20, 30, 39 })
            Assert.Equal("stable", Pick(rows.Take(flights).ToList()));
        Assert.Equal("touchdown", Pick(rows));
    }

    [Fact]
    public void Pushback_is_never_picked_and_a_measure_needs_five_judged()
    {
        // Every evening took too long, and nothing else can be judged.
        var rows = Rows(20, i => Row(i, rate: 500, g: i < 4 ? 1.6 : null, stable: null));
        rows = rows.Select(r => r with { Flight = r.Flight with { OffBlocks = r.Flight.StartAt!.Value.AddHours(2) } }).ToList();
        Assert.Null(Pick(rows));
        Assert.False(Judge("pushback", rows[0]));
    }

    [Theory]
    [InlineData(2.0, true)]
    [InlineData(-2.5, false)]
    [InlineData(null, null)]
    public void Top_of_descent_within_two_minutes_of_the_plan(double? off, bool? met)
    {
        var row = Row(0);
        row = row with { Flight = row.Flight with { Metrics = [Told("flight.topOfDescent", 100 + off), Told("flight.topOfDescentPlan", 100)] } };
        Assert.Equal(met, Judge("descent", row));
    }

    [Theory]
    [InlineData("stable", null, null, true)]
    [InlineData("touchdown", null, null, true)]
    [InlineData("rate", 150.0, 250.0, true)]
    [InlineData("rate", 0.0, 100.0, false)]
    [InlineData("rate", null, null, false)]
    [InlineData("aiming", null, null, false)]
    [InlineData(null, null, null, false)]
    public void Only_the_offered_goals_and_bands(string? id, double? from, double? to, bool valid) =>
        Assert.Equal(valid, FocusGoals.IsValid([new(id, from, to)]));

    [Theory]
    [InlineData(1.05, true)]
    [InlineData(1.5, true)]
    [InlineData(1.51, false)]
    [InlineData(2.4, false)]
    // No reading, whatever the rate.
    [InlineData(null, null)]
    public void A_soft_or_good_touchdown_goes_by_the_g(double? g, bool? met)
    {
        Assert.Equal(met, Judge("touchdown", Row(0, rate: 900, g: g)));
        Assert.Equal(met, Judge("touchdown", Row(0, rate: 150, g: g)));
    }

    [Fact]
    public void Risk_4_a_stored_goal_of_the_landing_rate_is_read_shown_and_judged_by_the_rate()
    {
        var rows = Rows(20, i => Row(i, rate: i % 2 == 0 ? 200 : 280, g: 1.9));
        var view = View(rows, new CoachingRow("goal", "rate", Day0, null, 100, 250));
        var goal = view.Goals.Single();
        Assert.Equal(("rate", true, 100d, 250d), (goal.Id, goal.Chosen, goal.From, goal.To));
        Assert.Equal([false, true, false, true, false], goal.Last);
        Assert.Equal((2, 0), (goal.Met, goal.Unjudged));
        Assert.Equal(["stable", "touchdown", "rate", "descent", "pushback"], view.Choices);
        Assert.Contains(new(100, 250), view.Bands);
        // It can be saved again as it is.
        Assert.True(FocusGoals.IsValid([new("rate", 100, 250)]));
    }

    [Fact]
    public void Two_at_most_and_not_the_same_twice()
    {
        Assert.False(FocusGoals.IsValid([Stable, Stable]));
        Assert.False(FocusGoals.IsValid([Stable, new("descent"), new("pushback")]));
        Assert.True(FocusGoals.IsValid([]));
        Assert.True(FocusGoals.IsValid([Stable, new("descent")]));
    }

    [Fact]
    public void Chosen_goals_and_live_mutes_are_shown()
    {
        var view = View(Rows(20), new("goal", "pushback", Day0, null, null, null),
            new("mute", "slowEarlier", Day0, Day0.AddDays(130), null, null), new("mute", "descentLate", Day0, Day0.AddDays(100), null, null));
        Assert.Equal(("pushback", true), (view.Goals.Single().Id, view.Goals.Single().Chosen));
        Assert.Equal([new MutedView("slowEarlier", DateOnly.FromDateTime(Day0.AddDays(130).DateTime))], view.Muted);
        Assert.NotEqual("", view.Version);
    }
}
