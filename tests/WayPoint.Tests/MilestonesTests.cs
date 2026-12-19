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
        Assert.Equal(new NextMilestone(150, 50), Milestones.Next(Rows(100)));
    }
}
