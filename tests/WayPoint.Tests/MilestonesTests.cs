using WayPoint.Core.Insights;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

public class MilestonesTests
{
    private static IReadOnlyList<Milestone> From(IReadOnlyList<BookRow> rows) => Milestones.From(rows, ScoreDraft.Current);

    [Fact]
    public void Firsts_are_told_once()
    {
        var found = From([Row(0), Row(1, "XEXB", "XEXA"), Row(2)]);
        Assert.Equal(["XEXA", "XEXB"], found.Where(m => m.Kind == "firstLanding").Select(m => m.Code));
        Assert.Single(found, m => m.Kind == "firstType");
        var first = found.Single(m => m.Kind == "firstFlight");
        Assert.Equal(("XEXA", "XEXB"), (first.From, first.To));
        Assert.Equal("firstFlight", found[^1].Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(400d)]
    public void A_streak_ends_at_a_miss_and_at_cant_tell(double? break_)
    {
        Assert.DoesNotContain(From(Rows(6, i => Row(i, rate: i == 2 ? break_ : 150))), m => m.Kind == "bandStreak");
        Assert.Equal(5, From(Rows(6, i => Row(i, rate: i == 0 ? break_ : 150))).Single(m => m.Kind == "bandStreak").Count);
    }

    [Fact]
    public void Stable_in_a_row_counts_from_five()
    {
        Assert.DoesNotContain(From(Rows(4)), m => m.Kind == "stableStreak");
        Assert.Equal(5, From(Rows(5)).Single(m => m.Kind == "stableStreak").Count);
        Assert.DoesNotContain(From(Rows(6, i => Row(i, stable: i == 4 ? null : true))), m => m.Kind == "stableStreak");
    }

    [Fact]
    public void Round_numbers_of_flights_and_hours()
    {
        var found = From(Rows(100));
        Assert.Equal([100, 50, 25], found.Where(m => m.Kind == "flights").Select(m => m.Count!.Value));
        // An hour each: the 50th and the 100th flight reach the marks.
        Assert.Equal([100, 50], found.Where(m => m.Kind == "hours").Select(m => m.Count!.Value));
        Assert.Equal(new NextMilestone(150, 50, new(110, 10)), Next(Rows(100)));
    }

    private static NextMilestone? Next(IReadOnlyList<BookRow> rows) => Milestones.Next(rows, ScoreDraft.Current);

    [Theory]
    [InlineData(1, 10, 9)]
    [InlineData(9, 10, 1)]
    [InlineData(10, 20, 10)]
    [InlineData(19, 20, 1)]
    [InlineData(20, 30, 10)]
    [InlineData(21, 30, 9)]
    public void The_next_streak_is_the_next_full_ten(int flights, int landings, int toGo) =>
        Assert.Equal(new(landings, toGo), Next(Rows(flights))!.Streak);

    [Theory]
    // Too hard, too soft, can't be told: the newest flight, then the third from it.
    [InlineData(400d, 0, 10)]
    [InlineData(99d, 0, 10)]
    [InlineData(null, 0, 10)]
    [InlineData(400d, 2, 8)]
    [InlineData(null, 2, 8)]
    public void The_next_streak_starts_again_after_a_miss_and_after_cant_tell(double? rate, int since, int toGo) =>
        Assert.Equal(new(10, toGo), Next(Rows(6, i => Row(i, rate: i == 5 - since ? rate : 150)))!.Streak);

    private static RunView? Run(IReadOnlyList<BookRow> rows) => View(rows).Home.Run;

    /// <summary>A flight per letter, the oldest first: in the band, a hard one, or one without a rate.</summary>
    private static IReadOnlyList<BookRow> Flown(string flights) =>
        Rows(flights.Length, i => Row(i, rate: flights[i] switch { 'b' => 150, 'h' => 400, _ => null }));

    [Theory]
    [InlineData("bbb", 3, 3)]
    [InlineData("bbbbhbb", 2, 4)]
    // A gap in the middle: the run is the one after it, and none goes over it.
    [InlineData("bbbbb?bbb", 3, 5)]
    [InlineData("bb?bbbb", 4, 4)]
    [InlineData("bbbb?", 0, 4)]
    [InlineData("hhh", 0, 0)]
    public void The_run_now_and_the_longest(string flights, int now, int longest)
    {
        var rows = Flown(flights);
        Assert.Equal(new(now, longest), Run(rows));
        // One count: the next full ten and the milestone go by the same run.
        var next = Next(rows)!.Streak;
        Assert.Equal(now, next.Landings - next.ToGo);
        Assert.Equal(now >= 5 ? now : null, From(rows).SingleOrDefault(m => m.Kind == "bandStreak")?.Count);
    }

    [Fact]
    public void Below_three_flights_there_is_no_run()
    {
        Assert.All(new[] { "", "b", "bb" }, flights => Assert.Null(Run(Flown(flights))));
        Assert.NotNull(Run(Flown("bbb")));
    }

    [Fact]
    public void Days_without_a_flight_and_several_on_one_day_leave_the_streak()
    {
        // Nine landings on three days, across midnight and weeks apart; nothing flown today.
        double[] hours = [0, 2, 5.9, 6.1, 7, 400, 401, 1000, 1001];
        var rows = hours.Select((h, i) =>
        {
            var at = Day0.AddHours(h);
            var row = Row(0);
            return row with { Flight = row.Flight with { Id = "f" + i, At = at }, Local = at.DateTime };
        }).ToList();
        Assert.Equal(new(10, 1), Next(rows)!.Streak);
        Assert.Equal(Next(rows), View(rows, Today.AddYears(1)).You.Next);
        Assert.Null(Next([]));
    }
}
