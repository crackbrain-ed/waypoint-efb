using WayPoint.Core.Insights;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

public class MilestonesTests
{
    /// <summary>Good landings by their G.</summary>
    private static IReadOnlyList<BookRow> Good(int count) => Rows(count, i => Row(i, g: 1.3));

    private static IReadOnlyList<Milestone> From(IReadOnlyList<BookRow> rows) => Milestones.From(rows);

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

    [Fact]
    public void A_streak_ends_at_a_firm_landing()
    {
        Assert.DoesNotContain(From(Rows(6, i => Row(i, g: i == 2 ? 1.6 : 1.3))), m => m.Kind == "bandStreak");
        Assert.Equal(5, From(Rows(6, i => Row(i, g: i == 0 ? 1.6 : 1.3))).Single(m => m.Kind == "bandStreak").Count);
    }

    [Fact]
    public void A_streak_has_the_day_of_the_newest_flight_it_counts()
    {
        var rows = Rows(7, i => Row(i, g: i < 5 ? 1.3 : null));
        var streak = From(rows).Single(m => m.Kind == "bandStreak");
        Assert.Equal((5, rows[4].Date), (streak.Count, streak.Date));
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
        var found = From(Good(100));
        Assert.Equal([100, 50, 25], found.Where(m => m.Kind == "flights").Select(m => m.Count!.Value));
        // An hour each: the 50th and the 100th flight reach the marks.
        Assert.Equal([100, 50], found.Where(m => m.Kind == "hours").Select(m => m.Count!.Value));
        Assert.Equal(new NextMilestone(150, 50, new(110, 10)), Next(Good(100)));
    }

    private static NextMilestone? Next(IReadOnlyList<BookRow> rows) => Milestones.Next(rows);

    [Theory]
    [InlineData(1, 10, 9)]
    [InlineData(9, 10, 1)]
    [InlineData(10, 20, 10)]
    [InlineData(19, 20, 1)]
    [InlineData(20, 30, 10)]
    [InlineData(21, 30, 9)]
    public void The_next_streak_is_the_next_full_ten(int flights, int landings, int toGo) =>
        Assert.Equal(new(landings, toGo), Next(Good(flights))!.Streak);

    [Theory]
    // Firm and hard, the newest flight, then the third from it. Without a G it is passed over, whatever its rate.
    [InlineData(1.51, 0, 10)]
    [InlineData(2.4, 0, 10)]
    [InlineData(1.51, 2, 8)]
    [InlineData(null, 0, 5)]
    [InlineData(null, 2, 5)]
    public void The_next_streak_starts_again_after_a_firm_landing_and_not_after_one_without_a_g(double? g, int since, int toGo) =>
        Assert.Equal(new(10, toGo), Next(Rows(6, i => Row(i, g: i == 5 - since ? g : 1.3, rate: i == 5 - since ? 900 : 150)))!.Streak);

    private static RunView? Run(IReadOnlyList<BookRow> rows) => View(rows).Home.Run;

    /// <summary>
    /// A flight per letter, the oldest first: soft (1.05 G), good (1.45 G), firm, one with a rate and no G (r), one nothing
    /// was recorded of (?), and one whose rows can't be read (x), which has no row.
    /// </summary>
    private static IReadOnlyList<BookRow> Flown(string flights)
    {
        List<BookRow> rows = [];
        for (var i = 0; i < flights.Length; i++)
            if (flights[i] != 'x')
                rows.Add(Row(i, rate: flights[i] == '?' ? null : 400, g: flights[i] switch { 's' => 1.05, 'g' => 1.45, 'f' => 1.6, _ => null })
                    with { UnreadableAfter = i + 1 < flights.Length && flights[i + 1] == 'x' });
        return rows;
    }

    [Theory]
    [InlineData("ggg", 3, 3)]
    // Soft and good count the same.
    [InlineData("sgsgsg", 6, 6)]
    [InlineData("ggsgfgg", 2, 4)]
    // A gap in the middle: the run is the one after it, and none goes over it.
    [InlineData("ggggg?ggg", 3, 5)]
    [InlineData("gg?gggg", 4, 4)]
    [InlineData("gggg?", 0, 4)]
    [InlineData("fff", 0, 0)]
    // Known by its rate alone: passed over.
    [InlineData("gggrggr", 5, 5)]
    [InlineData("rrr", 0, 0)]
    // Its rows can't be read: as a gap.
    [InlineData("gggggxggg", 3, 5)]
    [InlineData("gggxgggggg", 6, 6)]
    [InlineData("gggggx", 0, 5)]
    [InlineData("ggrxggr", 2, 2)]
    [InlineData("xggg", 3, 3)]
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
        Assert.All(new[] { "", "g", "gg" }, flights => Assert.Null(Run(Flown(flights))));
        Assert.NotNull(Run(Flown("ggg")));
    }

    [Fact]
    public void Days_without_a_flight_and_several_on_one_day_leave_the_streak()
    {
        // Nine landings on three days, across midnight and weeks apart; nothing flown today.
        double[] hours = [0, 2, 5.9, 6.1, 7, 400, 401, 1000, 1001];
        var rows = hours.Select((h, i) =>
        {
            var at = Day0.AddHours(h);
            var row = Row(0, g: 1.3);
            return row with { Flight = row.Flight with { Id = "f" + i, At = at }, Local = at.DateTime };
        }).ToList();
        Assert.Equal(new(10, 1), Next(rows)!.Streak);
        Assert.Equal(Next(rows), View(rows, Today.AddYears(1)).You.Next);
        Assert.Null(Next([]));
    }
}
