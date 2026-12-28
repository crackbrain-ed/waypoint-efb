using WayPoint.Core.Insights;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

/// <summary>What is usual for the pilot, and what of a flight stood out.</summary>
public sealed class UsualTests
{
    private static readonly string[] Order =
        [Usual.Descent, Usual.Speed, Usual.Touchdown, Usual.Point, Usual.Centreline, Usual.AirTime, Usual.Pushback];

    /// <summary>A flight by its seven values, all inside the usual of <see cref="Spread"/> when not said otherwise. Null: can't tell. The speed is over the 130 kt at the contact.</summary>
    private sealed record Seven(double? Descent = 0, double? Speed = 15, double? G = 1.35, double? Point = 1500,
        double? Centreline = 10, double? AirTime = 0, double? Pushback = 45, string? Type = "XTWN")
    {
        public BookRow Row(int day)
        {
            var row = Books.Row(day, type: Type);
            return row with
            {
                Flight = row.Flight with
                {
                    StartAt = Pushback is { } minutes ? row.Flight.OffBlocks!.Value.AddMinutes(-minutes) : null,
                    Metrics =
                    [
                        Told("landing.rate", 150),
                        Told("flight.topOfDescent", 90 + Descent), Told("flight.topOfDescentPlan", 90),
                        Told("gate1000.speed", 130 + Speed), Told("landing.speed", 130),
                        Told("landing.g", G), Told("landing.point", Point), Told("landing.centreline", Centreline),
                        Told("flight.airTime", 60 + AirTime), Told("flight.airTimeExpected", 60),
                    ],
                },
            };
        }
    }

    /// <summary>Flights that spread evenly, so that each usual has a width: with 20 of them, two at each end are left out.</summary>
    private static Seven Spread(int i) => new(i % 10 - 5, 10 + i % 10, 1.3 + i % 10 * 0.01, 1000 + i % 10 * 100, i % 10 * 10, i % 10 - 5, 40 + i % 10);

    private static IReadOnlyList<UsualView> Views(IEnumerable<Seven> flights, Func<BookRow, bool>? told = null) =>
        Usual.Of(flights.Select((f, i) => f.Row(i)).ToList(), told ?? (_ => true));

    private static UsualView Last(IEnumerable<Seven> flights, Func<BookRow, bool>? told = null) => Views(flights, told)[^1];

    private static UsualView After20(Seven flight) => Last([.. Enumerable.Range(0, 20).Select(Spread), flight]);

    private static MeasureView Of(UsualView view, string id) => view.Measures.Single(m => m.Id == id);

    [Fact]
    public void The_seven_measures_come_in_their_order_as_they_are_shown()
    {
        var view = Last([new(2.5, 14.4, 1.304, 1649, -26, -3.5, 40.4)]);
        Assert.Equal(Order, view.Measures.Select(m => m.Id));
        Assert.Equal([3, 14, 1.3, 1600, 30, -4, 40], view.Measures.Select(m => m.Value!.Value));
        Assert.All(view.Measures, m => Assert.True(m is { Before.Count: 0, Usual: null, Outside: null }));
        // Never a minus before a zero.
        Assert.False(double.IsNegative(Of(Last([new(Descent: -0.4)]), Usual.Descent).Value!.Value));
    }

    [Fact]
    public void The_usual_leaves_out_two_at_each_end_of_20_and_one_from_10_on()
    {
        UsualRange? Range(int flights) => Of(Last(Enumerable.Range(1, flights + 1).Select(i => new Seven(Speed: i))), Usual.Speed).Usual;
        Assert.Null(Range(9));
        Assert.Equal(new(2, 9, 8, 10), Range(10));
        Assert.Equal(new(2, 18, 17, 19), Range(19));
        Assert.Equal(new(3, 18, 16, 20), Range(20));
        // The newest 20 only.
        Assert.Equal(new(8, 23, 16, 20), Range(25));
    }

    [Fact]
    public void Values_equal_to_an_end_are_inside_though_one_like_them_was_left_out()
    {
        // 1, 1, 1, 2 and so on: two of the three ones are left out, all three are inside.
        var view = Last([.. new[] { 1, 1, 1 }.Concat(Enumerable.Range(2, 17)).Select(v => new Seven(Speed: v)), new()]);
        Assert.Equal(new(1, 16, 18, 20), Of(view, Usual.Speed).Usual);
    }

    [Fact]
    public void Values_that_cant_be_told_are_passed_over_and_the_window_reaches_further_back()
    {
        var view = Last(Enumerable.Range(1, 41).Select(i => new Seven(Speed: i % 2 == 0 ? null : i)));
        Assert.Equal(Enumerable.Range(0, 20).Select(i => 1.0 + 2 * i), Of(view, Usual.Speed).Before);
        Assert.Equal(new(5, 35, 16, 20), Of(view, Usual.Speed).Usual);
    }

    [Fact]
    public void A_type_is_compared_with_itself_and_air_time_and_the_ground_with_all()
    {
        var others = Enumerable.Range(0, 20).Select(i => Spread(i) with { Type = "XQAD" });
        var view = Last([.. others, .. Enumerable.Range(0, 10).Select(Spread), new()]);
        Assert.Equal([10, 10, 10, 10, 10, 20, 20], view.Measures.Select(m => m.Before.Count));
        Assert.Equal(10, view.OnType);
    }

    [Fact]
    public void Flights_of_a_type_that_is_not_known_are_no_type()
    {
        var view = Last(Enumerable.Range(0, 21).Select(i => Spread(i) with { Type = null }));
        Assert.Equal((0, false, null), (view.OnType, view.Ready, view.StoodOut));
        Assert.Equal([0, 0, 0, 0, 0, 20, 20], view.Measures.Select(m => m.Before.Count));
    }

    [Fact]
    public void A_landing_without_a_g_has_no_touchdown_and_is_not_filled_with_the_rate()
    {
        var view = Last([.. Enumerable.Range(0, 20).Select(i => Spread(i) with { G = i < 10 ? null : 1.3 + i * 0.01 }), new(G: null)]);
        Assert.Equal((null, null), (Of(view, Usual.Touchdown).Value, Of(view, Usual.Touchdown).Outside));
        Assert.Equal(10, Of(view, Usual.Touchdown).Before.Count);
        // A reading that can't be one is no G either.
        Assert.Null(Of(Last([new(G: 15)]), Usual.Touchdown).Value);
    }

    [Fact]
    public void A_centreline_that_the_scenery_spoils_counts_on_neither_side()
    {
        var flights = Enumerable.Range(0, 20).Select(Spread).Append(new(Centreline: 500)).ToList();
        Assert.Equal(Usual.Centreline, Last(flights).StoodOut);
        var without = Last(flights, r => r.Flight.Id != "f20");
        Assert.Equal((null, null, 6), (Of(without, Usual.Centreline).Value, without.StoodOut, without.Counted));
        // Each value that can't be told says why, and one that is there says nothing.
        Assert.Equal((Reasons.SceneryBeside, null), (Of(without, Usual.Centreline).Reason, Of(Last(flights), Usual.Centreline).Reason));
        Assert.All(Last([new(null, null, null, null, null, null, null)]).Measures, m => Assert.Equal(Reasons.NotRecorded, m.Reason));
        // Earlier landings there are no part of what is usual.
        Assert.Equal(15, Of(Last(flights, r => r.Flight.Id is not ("f0" or "f1" or "f2" or "f3" or "f4")), Usual.Centreline).Before.Count);
    }

    /// <summary>The same worked out the plain way: from the raw values, looking back from each flight.</summary>
    private static List<double> Raw(IReadOnlyList<Seven> flights, int at, int measure, Func<int, bool> told)
    {
        List<double> values = [];
        for (var i = at - 1; i >= 0 && values.Count < 20; i--)
        {
            if (measure < 5 && (flights[at].Type is null || flights[i].Type != flights[at].Type)) continue;
            if (Raw(flights[i], measure, told(i)) is { } v) values.Add(v);
        }
        return values;
    }

    private static double? Raw(Seven f, int measure, bool told) => measure switch
    {
        0 => f.Descent, 1 => f.Speed, 2 => f.G, 3 => f.Point, 4 => told && f.Centreline is { } c ? Math.Abs(c) : null, 5 => f.AirTime, _ => f.Pushback,
    };

    [Fact]
    public void Risk_1_every_count_said_is_the_count_of_the_raw_values_in_500_random_books()
    {
        var random = new Random(116);
        var (ranges, stood) = (0, 0);
        for (var book = 0; book < 500; book++)
        {
            double? Some(double value) => random.Next(8) == 0 ? null : value;
            var flights = Enumerable.Range(0, random.Next(1, 60)).Select(_ => new Seven(
                Some(random.Next(-6, 9)), Some(random.Next(0, 25)), Some(random.Next(105, 180) / 100.0), Some(random.Next(5, 30) * 100),
                Some(random.Next(-6, 7) * 10), Some(random.Next(-8, 9)), Some(random.Next(20, 80)),
                random.Next(12) switch { 0 => null, < 4 => "XQAD", _ => "XTWN" })).ToList();
            var spoilt = Enumerable.Range(0, flights.Count).Select(_ => random.Next(10) == 0).ToList();
            bool Fits(int i) => !spoilt[i];
            var views = Views(flights, r => Fits(int.Parse(r.Flight.Id[1..])));
            Assert.Equal(flights.Count, views.Count);
            for (var i = 0; i < flights.Count; i++)
            {
                for (var m = 0; m < Order.Length; m++)
                {
                    var (told, raw, value) = (views[i].Measures[m], Raw(flights, i, m, Fits), Raw(flights[i], m, Fits(i)));
                    Assert.Equal(value, told.Value);
                    if (raw.Count < 10) { Assert.Null(told.Usual); Assert.Null(told.Outside); continue; }
                    var (from, to) = (told.Usual!.From, told.Usual.To);
                    var drop = raw.Count == 20 ? 2 : 1;
                    Assert.Equal((raw.Order().ElementAt(drop), raw.OrderDescending().ElementAt(drop)), (from, to));
                    Assert.Equal((raw.Count(v => v >= from && v <= to), raw.Count), (told.Usual.Inside, told.Usual.All));
                    Assert.Equal(value is { } v ? v > to || (v < from && m != 4) : null, told.Outside);
                    ranges++;
                }
                // "All N values inside" is true: N have a value and a usual, and none is outside.
                Assert.Equal(views[i].Measures.Count(x => x is { Value: not null, Usual: not null }), views[i].Counted);
                if (views[i].Ready) Assert.Equal(views[i].Measures.All(x => x.Outside != true), views[i].StoodOut is null);
                if (views[i].StoodOut is not { } id) continue;
                Assert.True(Of(views[i], id).Outside);
                stood++;
            }
        }
        Assert.True(ranges > 10_000 && stood > 1_000, $"{ranges} ranges and {stood} that stood out are too few to prove it");
    }

    [Fact]
    public void Risk_1_the_counts_are_of_the_values_as_they_are_shown()
    {
        // 10.4 is shown as 10, the lower end: it is inside, as the sentence says.
        var view = Last([.. Enumerable.Range(0, 19).Select(i => new Seven(Speed: i < 4 ? 10.4 : 10 + i)), new(Speed: 9.6), new(Speed: 9.6)]);
        Assert.Equal((10d, 20), (Of(view, Usual.Speed).Usual!.From, Of(view, Usual.Speed).Usual!.All));
        Assert.Equal(18, Of(view, Usual.Speed).Usual!.Inside);
        Assert.Equal((10d, false), (Of(view, Usual.Speed).Value, Of(view, Usual.Speed).Outside));
    }

    [Fact]
    public void Risk_2_a_flight_and_the_ones_after_it_leave_its_own_usual_as_it_was()
    {
        var before = Enumerable.Range(0, 20).Select(Spread).ToList();
        var extreme = new Seven(500, 500, 5, 9000, 900, 500, 900);
        var (calm, wild) = (Last([.. before, new()]), Last([.. before, extreme]));
        Assert.Equal(calm.Measures.Select(m => m.Usual), wild.Measures.Select(m => m.Usual));
        Assert.All(wild.Measures, m => Assert.True(m.Outside));
        var later = Views([.. before, extreme, .. Enumerable.Repeat(extreme, 30)])[20];
        Assert.Equal(wild.Measures.Select(m => (m.Value, m.Usual, m.Outside)), later.Measures.Select(m => (m.Value, m.Usual, m.Outside)));
        foreach (var (then, now) in wild.Measures.Zip(later.Measures)) Assert.Equal(then.Before, now.Before);
        Assert.Equal((wild.StoodOut, wild.OnType, wild.Counted), (later.StoodOut, later.OnType, later.Counted));
    }

    [Fact]
    public void Risk_3_with_9_flights_on_the_type_nothing_stands_out_whatever_the_ground_did()
    {
        var others = Enumerable.Range(0, 20).Select(i => Spread(i) with { Type = "XQAD" }).ToList();
        var flight = new Seven(500, 500, 5, 9000, 900, 500, 900);
        var nine = Last([.. others, .. Enumerable.Range(0, 9).Select(Spread), flight]);
        Assert.Equal((9, false, null), (nine.OnType, nine.Ready, nine.StoodOut));
        Assert.All(nine.Measures.Take(5), m => Assert.True(m is { Before.Count: 9, Usual: null, Outside: null }));
        Assert.True(Of(nine, Usual.Pushback) is { Outside: true, Before.Count: 20 });
        var ten = Last([.. others, .. Enumerable.Range(0, 10).Select(Spread), flight]);
        Assert.True(ten.Ready);
        Assert.NotNull(ten.StoodOut);
    }

    // The usual of Spread is from its second to its ninth value: 7 steps wide for each measure.
    [Fact]
    public void Risk_4_the_flying_leads_however_far_out_the_ground_is() =>
        Assert.Equal(Usual.Descent, After20(new(Descent: 4, Pushback: 900)).StoodOut);

    [Fact]
    public void Risk_4_of_two_of_the_flying_the_farther_one_leads()
    {
        Assert.Equal(Usual.AirTime, After20(new(Descent: 5, AirTime: 6, Pushback: 900)).StoodOut);
        Assert.Equal(Usual.Descent, After20(new(Descent: 6, AirTime: 5, Pushback: 900)).StoodOut);
        // By the width of its own usual and not by the number: 0.04 G is farther than 200 ft.
        Assert.Equal(Usual.Touchdown, After20(new(G: 1.42, Point: 2000)).StoodOut);
    }

    [Fact]
    public void Risk_4_only_the_ground_outside_leads() => Assert.Equal(Usual.Pushback, After20(new(Pushback: 49)).StoodOut);

    [Fact]
    public void Risk_4_nothing_outside_is_nothing()
    {
        var view = After20(new());
        Assert.Equal((true, 7, null), (view.Ready, view.Counted, view.StoodOut));
    }

    [Fact]
    public void Risk_4_a_value_of_the_flying_that_cant_be_told_leaves_the_place_to_the_ground()
    {
        var view = After20(new(Descent: null, Pushback: 900));
        Assert.Equal((6, Usual.Pushback), (view.Counted, view.StoodOut));
    }

    [Fact]
    public void Risk_4_the_edge_of_the_usual_is_not_outside()
    {
        var usual = Of(After20(new()), Usual.Descent).Usual!;
        foreach (var edge in new[] { usual.From, usual.To })
            Assert.Null(After20(new(Descent: edge)).StoodOut);
        Assert.Equal(Usual.Descent, After20(new(Descent: usual.To + 1)).StoodOut);
        Assert.Equal(Usual.Descent, After20(new(Descent: usual.From - 1)).StoodOut);
    }

    [Fact]
    public void Two_equally_far_go_by_the_order_also_where_fractions_would_differ()
    {
        // Each three steps out of a usual of the same width.
        var usual = After20(new());
        double Out(string id, double step) => Of(usual, id).Usual!.To + 3 * step;
        Assert.Equal(Usual.Touchdown, After20(new(G: Out(Usual.Touchdown, 0.01), Point: Out(Usual.Point, 100), AirTime: Out(Usual.AirTime, 1))).StoodOut);
        Assert.Equal(Usual.Speed, After20(new(Speed: Out(Usual.Speed, 1), G: Out(Usual.Touchdown, 0.01))).StoodOut);
    }

    [Fact]
    public void A_usual_without_a_width_counts_as_one_step()
    {
        // The descent always the same, 2 min out are 2 widths; the air time 7 wide, 9 out are less.
        var before = Enumerable.Range(0, 20).Select(i => Spread(i) with { Descent = 0 }).ToList();
        Assert.Equal(Usual.Descent, Last([.. before, new(Descent: 2, AirTime: 12)]).StoodOut);
        Assert.Equal(Usual.AirTime, Last([.. before, new(Descent: 1, AirTime: 12)]).StoodOut);
    }

    [Fact]
    public void Nearer_to_the_centreline_than_usual_is_not_outside()
    {
        var before = Enumerable.Range(0, 20).Select(i => Spread(i) with { Centreline = 50 + i }).ToList();
        var near = Last([.. before, new(Centreline: 0)]);
        Assert.Equal((false, null), (Of(near, Usual.Centreline).Outside, near.StoodOut));
        // On either side of it.
        Assert.Equal(Usual.Centreline, Last([.. before, new(Centreline: -90)]).StoodOut);
    }
}
