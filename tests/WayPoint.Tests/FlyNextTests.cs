using System.Reflection;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

public sealed class FlyNextTests
{
    private static FlyNextView View(OwnFlights own, (double Lat, double Lon)? sim = null, PlacesFlown? places = null) =>
        FlyNext.Of(own, places ?? GoBook.Known(), sim);

    private static BookRow Flight(int day, string? from, string? to, string? type = "XTWN") => GoBook.Flight(day, from, to, type);

    private static FlyNextOffer? Offer(FlyNextView view, string kind) => view.Offers.SingleOrDefault(o => o.Kind == kind);

    /// <summary>It ends at XEXA. XEXD was not seen for the longest time, and XREG not flown.</summary>
    private static readonly BookRow[] Rows =
    [
        Flight(0, "XEXA", "XEXD"), Flight(1, "XEXA", "XEXC", "XREG"), Flight(2, "XEXA", "XEXE", "XREG"), Flight(3, "XEXC", "XEXB"), Flight(4, "XEXB", "XEXA"),
    ];

    [Fact]
    public void Risk_1_after_a_diversion_the_pilot_stands_where_it_landed()
    {
        var view = View(GoBook.Own(Flight(0, "XEXA", "XEXD"), GoBook.Flight(1, "XEXA", "XEXB", ended: GoBook.At("XEXC", 1))));
        Assert.Equal(new("XEXC", false, null, Books.Row(1).Date), view.Stand);
        Assert.Equal(("XEXC", "XEXA"), (Offer(view, "way")!.From, Offer(view, "way")!.To));
        // XEXB, where it was to go, was never seen: it is no place to offer.
        Assert.Equal(("XEXD", 2), (Offer(view, "place")!.To, Offer(view, "place")!.Of));

        // Cut off in the air over an airport, or landed between two: nobody can say, and the flight before it is not asked.
        foreach (var last in new[]
        {
            GoBook.Flight(1, "XEXA", "XEXB", ended: GoBook.At("XEXC"), landed: false), GoBook.Flight(1, "XEXA", "XEXB", ended: GoBook.At("XEXF", -1.5)),
            GoBook.Flight(1, "XEXA", "XEXB", ended: GoBook.At("XEXC", 30)), Flight(1, "XEXA", null),
        })
            Assert.Equal("wayPoint doesn't know where your last flight ended. The sim is not read now.", Nothing(View(GoBook.Own(Flight(0, "XEXA", "XEXD"), last))));
    }

    private static string Nothing(FlyNextView view)
    {
        Assert.Null(view.Stand.Code);
        Assert.Empty(view.Offers);
        return FlyNext.Say(view.Stand);
    }

    [Fact]
    public void Risk_2_an_airport_the_directory_does_not_know_is_never_offered()
    {
        // XOLD was not seen for the longest time, and is where the last flight and the other type came from and went.
        var own = GoBook.Own(Flight(0, "XEXA", "XOLD"), Flight(1, "XEXA", "XOLD", "XREG"), Flight(2, "XEXA", "XEXC"), Flight(3, "XOLD", "XEXA"));
        var view = View(own);
        Assert.Equal([("place", "XEXC")], view.Offers.Select(o => (o.Kind, o.To)));
        Assert.Equal(1, view.Offers[0].Of);
        Assert.Equal("The one other airport wayPoint knows from your flights, 1 landing there. 1 since then may have been there: wayPoint doesn't know.", FlyNext.Say(view.Offers[0]));
        // From there nothing is offered either.
        Assert.Equal("Your last flight ended at an airport wayPoint does not know. The sim is not read now.", Nothing(View(GoBook.Own(Flight(0, "XEXA", "XOLD")))));
        // Placed by a plan it is the airport the file has under another code: that one is offered.
        var plan = new AirportSeen("XOLD", -38.002, -25, Books.Day0);
        Assert.Equal("XEXD", Offer(View(GoBook.Own(Flight(0, "XEXA", "XEXD"), Flight(1, "XEXD", "XOLD"), Flight(2, "XEXC", "XEXA")), places: GoBook.Known(plan)), "place")!.To);
    }

    [Fact]
    public void The_way_back_the_place_and_the_type_with_what_they_count()
    {
        var view = View(GoBook.Own(Rows));
        Assert.Equal("From XEXA, where your last flight with wayPoint ended. The sim is not read now.", FlyNext.Say(view.Stand));
        Assert.Equal([("way", "XEXB"), ("place", "XEXD"), ("type", "XEXE")], view.Offers.Select(o => (o.Kind, o.To)));
        Assert.All(view.Offers, o => Assert.Equal("XEXA", o.From));
        Assert.Equal(["The way you came, 3:20 h in the air.", "Longest not seen of 4 airports from your flights with wayPoint, 1 landing there.",
            "XREG, longest not flown of 2 types with wayPoint."], view.Offers.Select(FlyNext.Say));
        Assert.Equal("The way you came. wayPoint doesn't know the air time.", FlyNext.Say(Offer(view, "way")! with { AirMinutes = null }));
        Assert.Equal([Rows[4].Date, Rows[0].Date, Rows[2].Date], view.Offers.Select(o => o.On));
        Assert.Equal(Rows[2].Date, view.Offers[2].RouteOn);
    }

    [Fact]
    public void No_place_is_offered_twice_and_never_the_one_the_pilot_stands_at()
    {
        // The type was flown last to XEXD, which is offered already: the next route it was flown on is taken.
        var view = View(GoBook.Own(Flight(0, "XEXA", "XEXC", "XREG"), Flight(1, "XEXA", "XEXD", "XREG"), Flight(2, "XEXC", "XEXB"), Flight(3, "XEXB", "XEXA")));
        Assert.Equal([("way", "XEXB"), ("place", "XEXD"), ("type", "XEXC")], view.Offers.Select(o => (o.Kind, o.To)));
        // A round trip came from here.
        Assert.Empty(View(GoBook.Own(Flight(0, "XEXA", "XEXA"))).Offers);
        // One airport under two codes, stood at and come from.
        Assert.Empty(View(GoBook.Own(Flight(0, "XEXG", "XEXH"))).Offers);
        // Seen by a session since, the others are no longer the longest: the way back is, and it is offered once.
        var seen = View(GoBook.Own(Flight(0, "XEXA", "XEXD"), Flight(1, "XEXB", "XEXA")) with { Sessions = [GoBook.Session(1, "XEXD", "XEXD")] });
        Assert.DoesNotContain(seen.Offers.GroupBy(o => o.To), g => g.Count() > 1);
    }

    [Fact]
    public void The_place_of_the_sim_counts_only_when_it_is_read_now()
    {
        var there = View(GoBook.Own(Rows), GoBook.Sim("XEXC"));
        Assert.Equal("From XEXC, where the sim stands now.", FlyNext.Say(there.Stand));
        // The pilot did not come to XEXC on the last flight, and no flight of the other type went from there.
        Assert.Equal([("place", "XEXD")], there.Offers.Select(o => (o.Kind, o.To)));
        Assert.Contains(View(GoBook.Own(Rows), GoBook.Sim("XEXA")).Offers, o => o.Kind == "way");
        // Read, and at no airport or between two: the last flight's stand is not where the aircraft is.
        Assert.Equal("Not known at which airport the sim stands.", Nothing(View(GoBook.Own(Rows), (10, 10))));
        Assert.Equal("Not known at which airport the sim stands.", Nothing(View(GoBook.Own(Rows), (-40.025, -25))));
    }

    [Fact]
    public void Ties_say_how_many_and_the_choice_stays()
    {
        // One flight: XEXC and XEXD were last seen on it.
        var same = Flight(0, "XEXC", "XEXD");
        var own = GoBook.Own(same, Flight(1, "XEXB", "XEXA"));
        var offer = Offer(View(own), "place")!;
        Assert.Equal(("XEXC", 0, 1, 3), (offer.To, offer.Landings, offer.AsLong, offer.Of));
        Assert.Equal("Longest not seen of 3 airports from your flights with wayPoint. 1 more last seen that day.", FlyNext.Say(offer));

        var types = GoBook.Own(Flight(0, "XEXA", "XEXE", "XREG"), Flight(0, "XEXA", "XEXD", "XJET"), Flight(1, "XEXB", "XEXA"));
        Assert.Equal((3, 1), (Offer(View(types), "type")!.Of, Offer(View(types), "type")!.AsLong));
    }

    [Fact]
    public void What_can_not_be_told_since_then_is_said()
    {
        var own = GoBook.Own(Flight(0, "XEXA", "XEXD", "XREG"), Flight(1, "XEXC", null, null), Flight(2, "XEXC", "XEXB"), Flight(3, "XEXB", "XEXA"))
            with { Unfinished = [Books.Day0.AddDays(2)], Sessions = [GoBook.Session(2, "XEXB", null), GoBook.Session(-5, null, null)] };
        var view = View(own);
        Assert.Equal(("XEXD", 3), (Offer(view, "place")!.To, Offer(view, "place")!.Unknown));
        Assert.EndsWith(" 3 since then may have been there: wayPoint doesn't know.", FlyNext.Say(Offer(view, "place")!));

        // A session that went there since then makes it seen, and says so where it stays the longest.
        var brought = View(own with { Sessions = [GoBook.Session(2, "XEXB", "XEXD")] });
        Assert.Equal("XEXC", Offer(brought, "place")!.To);
        var only = View(GoBook.Own(Flight(0, "XEXA", "XEXD"), Flight(3, "XEXA", "XEXA")) with { Sessions = [GoBook.Session(2, "XEXB", "XEXD")] });
        Assert.Equal((true, "The one other airport from your flights with wayPoint, 1 landing there. Last seen in a session brought in."),
            (Offer(only, "place")!.BySession, FlyNext.Say(Offer(only, "place")!)));
    }

    [Fact]
    public void Since_then_is_later_than_the_last_visit_and_what_can_not_be_read_is_said_apart()
    {
        // Last seen on a flight that was cut off, and on a session that does not say where it went: neither is "since".
        var cut = GoBook.Flight(0, "XEXD", "XEXC", "XREG", landed: false);
        var own = GoBook.Own(cut, Flight(1, "XEXB", "XEXA"), Flight(2, "XEXA", "XEXB"), Flight(3, "XEXB", "XEXA"));
        Assert.Equal((1, 0, "XEXD"), (Offer(View(own), "place")!.Of - 1, Offer(View(own), "place")!.Unknown, Offer(View(own), "place")!.To));
        // It may have landed there again, so no "0 landings".
        Assert.Equal("Longest not seen of 2 airports from your flights with wayPoint.", FlyNext.Say(Offer(View(own), "place")!));
        var brought = GoBook.Own(Flight(0, "XEXA", "XEXD"), Flight(4, "XEXA", "XEXA")) with { Sessions = [GoBook.Session(2, "XEXD", null)], Unfinished = [Books.Day0.AddDays(2)] };
        Assert.Equal((0, true), (Offer(View(brought), "place")!.Unknown, Offer(View(brought), "place")!.BySession));

        // Before the last visit, after it, and nobody knows when.
        BookRow[] rows = [Flight(0, "XEXA", "XEXD", "XREG"), Flight(1, "XEXA", "XEXD", "XREG"), Flight(2, "XEXA", "XEXC", "XREG"), Flight(3, "XEXA", "XEXC"), Flight(4, "XEXB", "XEXA")];
        FlyNextView With(int after, int unreadable) => View(GoBook.Own([.. rows.Select((r, i) => i == after ? r with { UnreadableAfter = true } : r)]) with { Unreadable = unreadable });
        Assert.Equal((0, 0), (Offer(With(0, 1), "place")!.Unreadable, Offer(With(0, 1), "type")!.Unreadable));
        Assert.Equal((1, 0), (Offer(With(1, 1), "place")!.Unreadable, Offer(With(1, 1), "type")!.Unreadable));
        Assert.Equal((1, 1), (Offer(With(-1, 1), "place")!.Unreadable, Offer(With(3, 1), "type")!.Unreadable));
        Assert.EndsWith(" there. 1 flight not read; it may have been there since.", FlyNext.Say(Offer(With(1, 1), "place")!));
        Assert.EndsWith(" wayPoint. 2 flights not read; they may have been on it since.", FlyNext.Say(Offer(With(3, 2), "type")!));
    }

    /// <summary>Counted here a second way, from what the flight was made of.</summary>
    [Fact]
    public void Random_books_counted_a_second_way()
    {
        var random = new Random(5);
        string[] codes = ["XEXA", "XEXB", "XEXC", "XEXD", "XEXE"];
        string Any() => codes[random.Next(codes.Length)];
        for (var book = 0; book < 500; book++)
        {
            List<(BookRow Row, string From, string? End, bool Diverted, string Type)> flights = [];
            for (int day = 0, count = random.Next(1, 14); day < count; day++)
            {
                var (from, to, other, type, kind) = (Any(), Any(), Any(), random.Next(3) == 0 ? "XREG" : "XTWN", random.Next(8));
                flights.Add(kind switch
                {
                    0 => (GoBook.Flight(day, from, to, type, landed: false), from, null, false, type),
                    1 => (GoBook.Flight(day, from, to, type, ended: GoBook.At(other)), from, other, other != to, type),
                    _ => (GoBook.Flight(day, from, to, type), from, to, false, type),
                });
            }
            var own = GoBook.Own([.. flights.Select(f => f.Row)]);

            var target = Any();
            var before = BeforeYouGo.Of(new(codes[0], target, "XTWN"), own, GoBook.Known(), []);
            Assert.Equal((flights.Count(f => f.End == target), flights.Count(f => f.From == target), flights.Count(f => f.End is null && f.From != target)),
                (before.Been.Landings, before.Been.Starts, before.Been.MayHaveBeen));
            Assert.Equal(flights.FindLast(f => f.End == target).Row?.Flight.Id, before.Last?.Id);
            Assert.Equal(flights.Count(f => f.End == target && f.From == codes[0] && !f.Diverted && f.Type == "XTWN"), before.AirTime?.Of ?? 0);

            var view = View(own);
            Assert.Equal(flights[^1].End, view.Stand.Code);
            if (view.Stand.Code is not { } stand) { Assert.Empty(view.Offers); continue; }
            Assert.True(view.Offers.Count <= 3 && view.Offers.Select(o => o.To).Append(stand).Distinct().Count() == view.Offers.Count + 1);
            Assert.Equal(flights[^1].From == stand ? null : flights[^1].From, Offer(view, "way")?.To);
            int LastSeen(string code) => flights.FindLastIndex(f => f.From == code || f.End == code);
            var others = codes.Where(c => c != stand && LastSeen(c) >= 0).ToList();
            if (Offer(view, "place") is not { } place)
            {
                Assert.True(others.Count == 0 || others.Min(LastSeen) == LastSeen(flights[^1].From));
                continue;
            }
            var at = LastSeen(place.To);
            Assert.Equal((others.Min(LastSeen), others.Count, flights.Count(f => f.End == place.To), flights.Skip(at + 1).Count(f => f.End is null)),
                (at, place.Of, place.Landings, place.Unknown));
            Assert.Equal(others.Count(c => c != place.To && LastSeen(c) == at), place.AsLong);
        }
    }

    [Fact]
    public void The_way_is_not_said_when_something_came_after_the_last_flight()
    {
        var own = GoBook.Own(Rows);
        Assert.Null(Offer(View(own with { Sessions = [GoBook.Session(9, "XEXC", "XEXA")] }), "way"));
        Assert.Null(Offer(View(own with { Unfinished = [Books.Day0.AddDays(9)] }, GoBook.Sim("XEXA")), "way"));
        Assert.Equal("endUnknown", View(own with { Unfinished = [Books.Day0.AddDays(9)] }).Stand.Reason);
        Assert.Equal("endUnknown", View(GoBook.Own([.. Rows[..4], Rows[4] with { UnreadableAfter = true }]) with { Unreadable = 1 }).Stand.Reason);
    }

    [Fact]
    public void Books_of_no_flight_of_one_and_half_read()
    {
        Assert.Equal("No flight with wayPoint yet.", Nothing(View(GoBook.Own())));
        foreach (var some in new[] { GoBook.Own() with { Unreadable = 1 }, GoBook.Own() with { Unfinished = [Books.Day0] } })
            Assert.Equal("wayPoint doesn't know where your last flight ended. The sim is not read now.", Nothing(View(some)));
        Assert.Equal(("XEXC", 0), (View(GoBook.Own(), GoBook.Sim("XEXC")).Stand.Code, View(GoBook.Own(), GoBook.Sim("XEXC")).Offers.Count));
        Assert.Equal([("way", "XEXB")], View(GoBook.Own(Flight(0, "XEXB", "XEXA"))).Offers.Select(o => (o.Kind, o.To)));
        Assert.Equal("Your flights are still being read.", Nothing(View(GoBook.Own(Rows) with { ToCome = 3 })));
        Assert.Empty(View(GoBook.Own(Rows) with { ToCome = 3 }, GoBook.Sim("XEXA")).Offers);
    }

    [Fact]
    public void Nothing_here_can_plan_book_or_ask_the_network()
    {
        // All it is given is the book, the places and where the sim stands, and all it gives is a view.
        var asked = new[] { typeof(FlyNext), typeof(Suggestion), typeof(BeforeYouGo) }.SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .SelectMany(m => m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType));
        Assert.All(asked, t => Assert.False(typeof(Delegate).IsAssignableFrom(t) || typeof(Task).IsAssignableFrom(t)
            || t.Namespace is "WayPoint.Core.Session" or "WayPoint.Core.Plans" or "WayPoint.Core.Plugins.Contracts" || t == typeof(void), t.Name));
    }
}
