using System.Text;
using System.Text.Json;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

/// <summary>What is inside the parts of an evening, over the flights before it, and what a flight is put beside.</summary>
public sealed class InsidePartsTests
{
    private static BookRow With(BookRow row, Func<LogbookFlight, LogbookFlight> change) => row with { Flight = change(row.Flight) };
    /// <summary>A flight whose steps, taxis and lengths differ from day to day: 40 minutes before off blocks, 10 of them boarding where it was read.</summary>
    private static BookRow Evening(int day, bool served = false, int taxi = 8) => With(Row(day), f => f with
    {
        TakeOff = f.OffBlocks!.Value.AddMinutes(taxi), OnBlocks = f.Landed!.Value.AddMinutes(taxi),
        Services = served ? [new(ServiceSource.Handling, StandService.Boarding, f.StartAt!.Value.AddMinutes(5), f.StartAt.Value.AddMinutes(15))] : [],
    });
    private static InsideView Of(IReadOnlyList<BookRow> rows, int? at = null) => InsideParts.Of(rows, at ?? rows.Count - 1, EveningAccount.Of(rows[at ?? rows.Count - 1]));
    private static StepMiddle Step(InsideView view, string id) => view.Steps.Single(s => s.Id == id);
    private static string Sent(object view) => JsonSerializer.Serialize(view, Snapshot.Json);

    [Theory]
    [InlineData(7, null, null)]
    [InlineData(8, 40d, 12d)]
    public void Risk_1_seven_evenings_or_taxis_before_it_have_no_middle(int before, double? step, double? taxi)
    {
        // Its own taxi of 60 minutes is not one of them.
        var view = Of([.. Rows(before, i => Evening(i, taxi: 9 + i)), Evening(before, taxi: 60)]);
        Assert.Equal(new StepMiddle(Evenings.Unknown, step, before), Step(view, Evenings.Unknown));
        foreach (var side in new[] { view.TaxiOut, view.TaxiIn })
            Assert.Equal((new AnswerFigure(taxi is null ? null : 13, before, before, 0), 8d + before), (side.Middle, side.Longest));
        Assert.Equal((null, 1), Of(Rows(2)).TaxiOut is var one ? (one.Longest, one.Middle.Count) : default);
    }

    [Fact]
    public void Risk_2_flight_20_says_the_same_with_300_flights_in_the_book_and_waits_while_some_are_to_be_read()
    {
        var rows = Rows(300, i => Evening(i, served: i % 2 == 0, taxi: 5 + i * 7 % 13 + (i > 20 ? 30 : 0)));
        var then = Of(rows.Take(20).ToList());
        Assert.NotNull(then.TaxiOut.Middle.Value);
        Assert.Equal(Sent(then), Sent(Of(rows, 19)));
        // The way to the flights of a middle leads to just these.
        var set = FlightSet.Read(then.TaxiIn.Sets!["middle.of"])!;
        Assert.Equal(rows.Take(19), set.In(rows, new(BookRow.CentrelineTold)));

        var waits = Of(rows.Select(r => r with { Unread = 4 }).ToList(), 19);
        Assert.Equal((4, 4, 4), (waits.ToGo, waits.TaxiOut.Middle.ToGo, waits.TaxiIn.Middle.ToGo));
        Assert.All(waits.Steps.Select(s => s.Middle).Concat([waits.TaxiOut.Middle.Value, waits.TaxiOut.Longest, waits.TaxiIn.Middle.Value, waits.TaxiIn.Longest]), Assert.Null);
        Assert.Null(waits.TaxiOut.Sets);
        // One whose plan is still being read may have begun here.
        var reading = Of(rows.Select((r, i) => i == 3 ? With(r, f => f with { Departure = null, PlanUnread = true }) : r).ToList(), 19);
        Assert.Equal((null, 1), (reading.TaxiOut.Middle.Value, reading.TaxiOut.Middle.ToGo));
    }

    [Fact]
    public void Risk_3_a_flight_of_16_hours_has_120_points_and_little_more_to_send()
    {
        const int seconds = 16 * 3600;
        var off = Day0;
        var track = Enumerable.Range(0, seconds + 1).Select(s => new TrackRow(s, off.AddSeconds(s), false, 0, Support.Air(Math.Min(36000, Math.Min(s, seconds - s) * 20 + 440), 0))).ToList();
        var line = Beside.HeightOf(track, off, off.AddSeconds(seconds));
        Assert.Equal((InsightsRules.HeightPoints, -960d, 400d, 0d, 400d), (line.Points.Count, line.Points[0].Minute, line.Points[0].Feet, line.Points[^1].Minute, line.Points[^1].Feet));
        Assert.DoesNotContain(line.Points, p => p.Gap || p.Feet is null);
        // Broken off for three days in the middle: as many points, half of them on each side, and the highest second of all is one of them.
        track = track.Select(r => r with { At = r.Seq > seconds / 2 ? r.At.AddDays(3) : r.At, Sample = r.Seq == 30_001 ? r.Sample with { AltitudeFt = 37_000 } : r.Sample }).ToList();
        var resumed = Beside.HeightOf(track, off, off.AddDays(3).AddSeconds(seconds)).Points;
        Assert.Equal((InsightsRules.HeightPoints, 0d, 400d), (resumed.Count, resumed[^1].Minute, resumed[^1].Feet));
        Assert.InRange(resumed.Count(p => p.Minute < -4320), 59, 61);
        Assert.True(Assert.Single(resumed, p => p.Gap) == resumed.First(p => p.Minute >= -480));
        Assert.Single(resumed, p => p.Feet == 37_000);

        var rows = Rows(300, i => Row(i, from: i % 2 == 0 ? "XEXA" : "XEXC"));
        var beside = Beside.Of(rows, rows[^1]);
        Assert.Equal((6, 6), (beside.SameRoute.Count, beside.SameLanding.Count));
        Assert.InRange(Encoding.UTF8.GetByteCount(Sent(line) + Sent(beside) + Sent(Of(rows))), 1000, 60_000);
    }

    [Fact]
    public void Risk_4_the_services_and_what_is_not_told_apart_are_counted_over_evenings_of_their_own_kind()
    {
        // Of the 20 before it 11 had the services read. Those before the 20 count nowhere.
        IReadOnlyList<BookRow> Book(int read, bool served) => [.. Rows(5, i => Evening(i, true)), .. Rows(20, i => Evening(5 + i, i < read)), Evening(25, served)];
        var with = Of(Book(11, true));
        Assert.Equal((new StepMiddle("services", 10, 11), new StepMiddle("unknown", 30, 11), 20), (Step(with, "services"), Step(with, "unknown"), Step(with, "tool").Of));
        // The Logbook's evenings say the same of the last one, and its pieces have the services in them.
        var evenings = LogbookQueries.EveningsOf(Book(11, true), new(2030, 1, 1), TimeZoneInfo.Utc);
        Assert.Equal(with.Steps, evenings.Last!.Middles);
        Assert.Equal((10d, 10), (evenings.Last.Pieces.Where(p => p.Kind == "services").Sum(p => p.To - p.From), evenings.Last.Account.Steps.Single(s => s.Id == "services").Shown));
        Assert.Equal(evenings.Last.Id, evenings.Bars[^1].Id);
        var without = Book(11, false);
        Assert.Equal(new StepMiddle("unknown", 30, 20), Step(Of(without), "unknown"));
        Assert.Equal((null, Reasons.NotRecorded), EveningAccount.Of(without[^1]).Steps.Single(s => s.Id == "services") is var services ? (services.Shown, services.Reason) : default);
        var few = Of(Book(7, true));
        Assert.Equal((new StepMiddle("services", null, 7), new StepMiddle("unknown", null, 7)), (Step(few, "services"), Step(few, "unknown")));
    }

    [Fact]
    public void A_taxi_has_the_minutes_of_the_plan_and_a_flight_without_an_evening_has_no_steps()
    {
        BookRow Planned(double pickedAfter, string? to = "XEXB") => With(Row(9, to: to), f => f with
        {
            StartAt = null, HasPlan = true, Metrics = [Told(MetricKeys.DescentLevel, 3.6)],
            PlanTimes = new(f.OffBlocks!.Value.AddMinutes(pickedAfter), f.OffBlocks, f.OffBlocks.Value.AddMinutes(11), f.Landed, f.Landed!.Value.AddMinutes(4)),
        });
        var view = Of([Planned(-20)]);
        Assert.Equal((11, 4, "XEXA", "XEXB", 0), (view.TaxiOut.Plan, view.TaxiIn.Plan, view.TaxiOut.Airport, view.TaxiIn.Airport, view.Steps.Count));
        Assert.Equal(new ToldSide(4, null), view.Level);
        // A plan it did not leave with says nothing, and the way to another airport nothing of the taxi in.
        Assert.Null(Of([Planned(5)]).TaxiOut.Plan);
        Assert.Equal((11, null, null), Of([Planned(-20, to: null)]) is var elsewhere ? (elsewhere.TaxiOut.Plan, elsewhere.TaxiIn.Plan, elsewhere.TaxiIn.Airport) : default);
    }

    [Fact]
    public void Beside_a_flight_stand_the_same_route_and_the_same_landing_on_its_type_the_newest_first()
    {
        List<BookRow> rows =
        [
            Row(0), Row(1, from: "XEXC"), Row(2, type: "XTRI"), Row(3), Row(4, to: "XEXD"), Row(5, from: null),
            // Meant for another airport and landed at this one.
            Row(6, from: "XEXC", to: null) with { LandedAt = "XEXB" }, Row(7), Row(8, from: "XEXB", to: "XEXA"),
        ];
        var view = Beside.Of(rows, rows[3]);
        Assert.Equal((new[] { "f7", "f0" }, new[] { "f6", "f1" }), (view.SameRoute.Select(f => f.Id).ToArray(), view.SameLanding.Select(f => f.Id).ToArray()), Same);
        Assert.Equal(("XEXB", rows[6].Flight.At), (view.SameLanding[0].To, view.SameLanding[0].At));
        // Nobody knows what a flight without a type is the same as.
        Assert.Equal((0, 0), Beside.Of(rows, Row(3, type: null)) is var none ? (none.SameRoute.Count, none.SameLanding.Count) : default);
    }
    private static bool Same((string[], string[]) a, (string[], string[]) b) => a.Item1.SequenceEqual(b.Item1) && a.Item2.SequenceEqual(b.Item2);

    [Fact]
    public void The_line_of_the_height_breaks_where_nothing_was_recorded()
    {
        // An hour up; the first gap is shorter than from one point to the next.
        var track = Enumerable.Range(0, 3601).Where(s => s is not (> 905 and < 920 or > 1800 and < 2100)).Select((s, i) => new TrackRow(i, Day0.AddSeconds(s), false, 0, Support.Air(10_000, 0))).ToList();
        var line = Beside.HeightOf(track, Day0, Day0.AddHours(1));
        Assert.Equal((120, null, -60d, 0d), (line.Points.Count, line.Reason, line.Points[0].Minute, line.Points[^1].Minute));
        Assert.DoesNotContain(line.Points, p => p.Feet is null || p.Minute is > -30 and < -25);
        var gaps = line.Points.Where(p => p.Gap).ToList();
        Assert.Equal(new[] { line.Points.First(p => p.Minute > -44.8), line.Points.First(p => p.Minute >= -25) }, gaps);
        // The recording ended before the landing: the line ends there, and the landing has no height.
        var lost = Beside.HeightOf(track, Day0, Day0.AddHours(2)).Points;
        Assert.Equal((120, new HeightPoint(0, null, true), -60d), (lost.Count, lost[^1], lost[^2].Minute));

        Assert.Equal(Reasons.NoTakeOff, Beside.HeightOf(track, null, Day0).Reason);
        Assert.Equal(Reasons.NoTimes, Beside.HeightOf(track, Day0, null).Reason);
        Assert.Equal(Reasons.NotRecorded, Beside.HeightOf([], Day0, Day0.AddHours(1)).Reason);
    }
}
