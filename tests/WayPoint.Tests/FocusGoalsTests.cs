using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

public class FocusGoalsTests
{
    private static readonly GoalChoice Stable = new("stable");

    private static CoachingView View(IReadOnlyList<BookRow> rows, params CoachingRow[] stored) =>
        FocusGoals.View(rows, rows.Count, stored, Day0.AddDays(100), TimeZoneInfo.Utc, ScoreDraft.Current);

    [Fact]
    public void A_flight_that_cant_be_judged_is_not_a_miss()
    {
        var goal = View(Rows(20, i => Row(i, stable: i % 2 == 0 ? null : i != 19))).Goals.Single();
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
    [InlineData(19, false)]
    [InlineData(20, true)]
    public void Goals_start_at_20_flights(int flights, bool open)
    {
        var view = View(Rows(flights), new CoachingRow("goal", "stable", Day0, null, null, null));
        Assert.Equal((open, open ? 1 : 0), (view.Open, view.Goals.Count));
    }

    [Fact]
    public void The_pick_stays_until_the_next_full_20()
    {
        // Stable is met less often than the touchdown over the first 20; afterwards every touchdown is firm.
        var rows = Rows(40, i => Row(i, stable: i >= 20 || i % 2 == 0, g: i >= 20 ? 1.6 : 1.3));
        foreach (var flights in new[] { 20, 30, 39 })
            Assert.Equal("stable", FocusGoals.Suggest(rows.Take(flights).ToList())!.Id);
        Assert.Equal(new GoalChoice("touchdown"), FocusGoals.Suggest(rows));
    }

    [Fact]
    public void Pushback_is_never_picked_and_a_measure_needs_five_judged()
    {
        // Every evening took too long, and nothing else can be judged.
        var rows = Rows(20, i => Row(i, rate: 500, g: i < 4 ? 1.6 : null, stable: null));
        rows = rows.Select(r => r with { Flight = r.Flight with { OffBlocks = r.Flight.StartAt!.Value.AddHours(2) } }).ToList();
        Assert.Null(FocusGoals.Suggest(rows));
        Assert.False(FocusGoals.Judge(new("pushback"), rows[0]));
    }

    [Theory]
    [InlineData(2.0, true)]
    [InlineData(-2.5, false)]
    [InlineData(null, null)]
    public void Top_of_descent_within_two_minutes_of_the_plan(double? off, bool? met)
    {
        var row = Row(0);
        row = row with { Flight = row.Flight with { Metrics = [Told("flight.topOfDescent", 100 + off), Told("flight.topOfDescentPlan", 100)] } };
        Assert.Equal(met, FocusGoals.Judge(new("descent"), row));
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
        Assert.Equal(met, FocusGoals.Judge(new("touchdown"), Row(0, rate: 900, g: g)));
        Assert.Equal(met, FocusGoals.Judge(new("touchdown"), Row(0, rate: 150, g: g)));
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
