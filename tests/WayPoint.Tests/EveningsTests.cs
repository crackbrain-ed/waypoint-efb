using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

public class EveningsTests
{
    private static DateTimeOffset At(double minutes) => Day0.AddMinutes(minutes);
    private static AskRow Ask(string id, double from, double? to) => new(id, "ask", At(from), to is { } t ? At(t) : null, null, null);
    private static StartMark Mark(string state, double? tried, double raised = 0, double? closed = null, string? how = null) =>
        new("msfs2024", state, null, tried is { } t ? At(t) : null, At(raised), closed is { } c ? At(c) : null, how, null);

    /// <summary>Off blocks 40 minutes after Start; the first sample 10 minutes after it.</summary>
    private static LogbookFlight Flight(EveningFacts facts) =>
        Row(0).Flight with { FirstSampleAt = At(10), Evening = facts };

    private static List<(string, double, double)> Split(EveningFacts facts) =>
        Evenings.Split(Flight(facts)).Select(p => (p.Kind, p.From, p.To)).ToList();

    private static EveningFacts With(StartMark[]? tools = null, AskRow[]? asks = null, double[]? pressed = null, double[]? picked = null,
        (double, double)? booking = null) => EveningFacts.None with
    {
        Tools = tools ?? [], Asks = asks ?? [],
        PlanPressed = (pressed ?? []).Select(At).ToList(), PlanPicked = (picked ?? []).Select(At).ToList(),
        BookingPressed = booking is { } b ? At(b.Item1) : null, Booked = booking is { } c ? At(c.Item2) : null,
    };

    [Fact]
    public void A_filing_wayPoint_pressed_is_its_own_time_until_the_proof()
    {
        var facts = With(asks: [Ask("submitFiling", 0, 9)]) with { FilingPressed = At(6) };
        Assert.Contains((Evenings.WayPoint, 6.0, 9.0), Split(facts));
    }

    public static TheoryData<string> Cases() => new("nothing", "waypoint", "overlap", "tool", "origin", "everything");

    private static EveningFacts Facts(string name) => name switch
    {
        "nothing" => EveningFacts.None,
        "waypoint" => With(pressed: [1], picked: [4], booking: (5, 7)),
        "overlap" => With(asks: [Ask("makePlan", 0, 12), Ask("submitFiling", 8, 15)], pressed: [2], picked: [6]),
        "tool" => With(tools: [Mark("running", 1)]),
        "origin" => With(asks: [Ask("loadAtOrigin", 0, 20)]),
        _ => With([Mark("running", 1), Mark("didntStart", 2, 3, 9)], [Ask("loadAtOrigin", 0, 30), Ask("makePlan", 0, 2)], [0], [1], (20, 50)),
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_pieces_add_up(string name)
    {
        var pieces = Evenings.Split(Flight(Facts(name)));
        Assert.Equal((0d, 40d), (pieces[0].From, pieces[^1].To));
        Assert.All(pieces.Zip(pieces.Skip(1)), p => Assert.Equal(p.First.To, p.Second.From));
        Assert.All(pieces.Zip(pieces.Skip(1)), p => Assert.NotEqual(p.First.Kind, p.Second.Kind));
    }

    [Fact]
    public void Each_kind()
    {
        Assert.Equal([("unknown", 0, 40)], Split(Facts("nothing")));
        Assert.Equal([("unknown", 0, 1), ("waypoint", 1, 4), ("unknown", 4, 5), ("waypoint", 5, 7), ("unknown", 7, 40)], Split(Facts("waypoint")));
        // wayPoint's own step wins over an open ask.
        Assert.Equal([("pilot", 0, 2), ("waypoint", 2, 6), ("pilot", 6, 15), ("unknown", 15, 40)], Split(Facts("overlap")));
        Assert.Equal([("unknown", 0, 1), ("tool", 1, 10), ("unknown", 10, 40)], Split(Facts("tool")));
        // Loading at the airport can't be done before the flight is there.
        Assert.Equal([("unknown", 0, 10), ("pilot", 10, 20), ("unknown", 20, 40)], Split(Facts("origin")));
    }

    [Fact]
    public void A_program_left_to_the_pilot_is_the_pilots_time_and_another_program_gets_no_piece()
    {
        Assert.Equal([("pilot", 0, 4), ("unknown", 4, 40)], Split(With(tools: [Mark("left", null, 0, 4, "seen")])));
        Assert.Equal([("unknown", 0, 40)], Split(With(tools: [new("activeSky", "running", null, At(1), At(0), null, null, null)])));
    }

    [Fact]
    public void Without_a_Start_or_off_blocks_after_it_there_is_no_evening()
    {
        var flight = Row(0).Flight;
        foreach (var none in new[] { flight with { StartAt = null }, flight with { OffBlocks = null }, flight with { OffBlocks = At(-1) } })
        {
            Assert.Null(Evenings.Minutes(none));
            Assert.Empty(Evenings.Split(none));
        }
    }

    [Fact]
    public void Newer_plans_are_marked_and_caught()
    {
        var row = Row(0);
        row = row with
        {
            Flight = row.Flight with
            {
                Evening = With(picked: [5, 20, 200]) with
                {
                    Checks = [new("atOrigin", "differs", "3 nm from XEXA", null, null, At(40)), new("filing", "matches", "filed", null, null, At(40))],
                },
            },
        };
        Assert.Equal([20d], Evenings.NewPlans(row.Flight));
        var caught = Evenings.Caught([row], DateOnly.FromDateTime(Day0.DateTime), TimeZoneInfo.Utc);
        Assert.Equal((3, 1), (caught.Catches, caught.Days));
        Assert.Equal(["planRead", "atOrigin", "planRead"], caught.Items.Select(i => i.What));
        Assert.Equal(("3 nm from XEXA", true), (caught.Items[1].Note, caught.Items[1].StillSo));
        // Older than 30 days.
        Assert.Equal(0, Evenings.Caught([row], DateOnly.FromDateTime(Day0.DateTime).AddDays(30), TimeZoneInfo.Utc).Catches);
    }

    [Fact]
    public void The_median_of_the_last_20_and_a_rolling_median_of_5()
    {
        var rows = Rows(25, i => { var r = Row(i); return r with { Flight = r.Flight with { OffBlocks = r.Flight.StartAt!.Value.AddMinutes(10 + i) } }; });
        var evenings = Books.View(rows).Evenings;
        Assert.Equal((20, 24.5, true), (evenings.Bars.Count, evenings.Median.Value, evenings.Bars[^1].Latest));
        Assert.Equal(32, evenings.Bars[^1].Median);
    }

    [Fact]
    public void The_evening_median_counts_the_flights_it_could_not_be_told_for()
    {
        var rows = Rows(5, i => { var r = Row(i); return i < 3 ? r with { Flight = r.Flight with { StartAt = null } } : r with { Flight = r.Flight with { OffBlocks = r.Flight.StartAt!.Value.AddMinutes(10 + i) } }; });
        Assert.Equal(new Figure(13.5, 2, 5), Books.View(rows).Evenings.Median);
        Assert.Equal(new Figure(null, 0, 3), Books.View(rows.Take(3).ToList()).Evenings.Median);
    }
}
