using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Insights;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

/// <summary>The questions of the Insights, each with its answer, its count and its state.</summary>
public sealed class AnswersTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static readonly Dictionary<(string Id, string? Type), DateTimeOffset> NeverSeen = [];

    /// <summary>A flight whose every value can be told. Off blocks is 40 min after its Dispatch, and it is 47 min in the air.</summary>
    private static BookRow Flight(int day, params (string Key, double? Value)[] other)
    {
        var row = Row(day);
        var values = new Dictionary<string, double?>
        {
            ["landing.g"] = 1.3, ["landing.point"] = 1500, ["landing.centreline"] = -10, ["landing.exact"] = 1, ["landing.crosswind"] = 2, ["landing.sunHeight"] = 20,
            ["approach.goArounds"] = 0, ["flight.topOfDescent"] = 30, ["flight.topOfDescentPlan"] = 30, ["descent.level"] = 2,
            ["flight.airTime"] = 47, ["flight.airTimePlan"] = 50, ["flight.airTimeExpected"] = 48, ["flight.tailwind"] = 20, ["flight.tailwindPlan"] = 10, ["flight.windPassed"] = 1,
            ["told.storm"] = 0, ["met.storm"] = 0, ["told.rough"] = 0, ["met.rough"] = 0,
        };
        foreach (var key in MetricKeys.Stable.Concat(MetricKeys.Stable500)) values[key] = 1;
        foreach (var (key, value) in other) values[key] = value;
        return row with
        {
            Flight = row.Flight with
            {
                Metrics = [.. values.Select(v => Told(v.Key, v.Value))],
                Atc = [new(AtcKind.Centre, "XEXX_CTR", null, false, row.Flight.OffBlocks!.Value, row.Flight.TakeOff!.Value.AddMinutes(12)),
                    new(AtcKind.NoneSeen, null, null, false, row.Flight.TakeOff.Value.AddMinutes(12), row.Flight.OnBlocks)],
            },
        };
    }

    private static List<BookRow> Book(int count, Func<int, BookRow>? of = null) => Enumerable.Range(0, count).Select(of ?? (d => Flight(d))).ToList();

    private static AnswersView All(IReadOnlyList<BookRow> rows, IReadOnlyDictionary<(string Id, string? Type), DateTimeOffset>? seen = null, int unread = 0) =>
        Answers.Of(rows, unread, _ => true, seen ?? NeverSeen);

    private static AnswerView One(string id, IReadOnlyList<BookRow> rows) => All(rows).Answers.Single(a => a.Id == id);

    private static AnswerPageView Asked(string id, IReadOnlyList<BookRow> rows, AnswerChoice choice) =>
        AnswerPages.Of(Answers.One(id, rows, 0, _ => true, NeverSeen, choice)!, rows, _ => true, choice);

    private static T Values<T>(string id, IReadOnlyList<BookRow> rows) where T : AnswerValues => Assert.IsType<T>(One(id, rows).Values);

    /// <summary>The flight with its values of the method before this one's, as a book has it right after the update.</summary>
    private static BookRow Older(BookRow row) => row with
    {
        Flight = row.Flight with
        {
            Metrics = row.Flight.Metrics.Where(m => MetricMethods.All[0].Keys.Contains(m.Key)).Select(m => m with { Method = MetricMethods.All[0].Method }).ToList(),
        },
    };

    [Fact]
    public void Risk_1_each_of_the_twelve_answers_names_what_it_rests_on()
    {
        var answers = All(Book(30)).Answers;
        Assert.Equal(["landing", "runway", "stable", "descent", "wind", "night", "plan", "told", "route", "fuel", "evening", "atc"], answers.Select(a => a.Id));
        Assert.Equal([6, 4, 2], answers.GroupBy(a => a.Group).Select(g => g.Count()));
        Assert.All(answers, a => Assert.NotEmpty(a.Sources));
        Assert.All(answers.SelectMany(a => a.Sources), s => Assert.Matches(new Regex("^(D([1-9]|1[0-9]|20)|N[1-8])$"), s));
    }

    [Fact]
    public void Risk_2_a_book_twice_as_long_takes_twice_the_work_and_no_more()
    {
        long Takes(int flights)
        {
            var rows = Book(flights, d => Flight(d, ("landing.sunHeight", d % 2 == 0 ? 20 : -20), ("landing.crosswind", d % 2 == 0 ? 2 : 12)));
            All(rows);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.Equal(12, All(rows).Answers.Count);
            foreach (var id in new[] { "landing", "runway", "stable", "descent" })
                foreach (var by in Split.Keys(id))
                    Assert.Equal(flights, Asked(id, rows, new(null, Split.All, by)).Answer.Count);
            var took = GC.GetAllocatedBytesForCurrentThread() - before;
            output.WriteLine($"{flights} flights: {watch.ElapsedMilliseconds} ms, {took / 1024} KB");
            return took;
        }
        Assert.InRange(Takes(1000), 0, 2.5 * Takes(500));
    }

    [Fact]
    public void Risk_3_under_5_flights_an_answer_is_that_of_the_last_one_alone()
    {
        BookRow Of(int d) => Flight(d, ("landing.g", 1.1 + d * 0.1), ("flight.topOfDescent", 30 + d), ("flight.airTime", 50 + d));
        var answers = All(Book(4, Of)).Answers;
        Assert.Equal(["landing", "runway", "stable", "descent", "plan", "told", "route", "evening", "atc"], answers.Where(a => a.State == Answers.Answered).Select(a => a.Id));
        Assert.All(answers.Where(a => a.State == Answers.Answered), a => Assert.Equal((true, 1, "f3"), (a.Alone, a.Count, a.Flight)));
        T Last<T>(string id) => Assert.IsType<T>((object)answers.Single(a => a.Id == id).Values!);
        Assert.Equal(new LandingAnswer(1.4, Touchdown.Good), Last<LandingAnswer>("landing"));
        Assert.Equal(new DescentAnswer(3, null, null, null, new(2, 1, 1, 0)), Last<DescentAnswer>("descent"));
        Assert.Equal(new AirTimeAnswer(3, null, new(5, null, 10, 20, 1, 1, 0)), Last<AirTimeAnswer>("plan"));
        // This flight and the one before it, each for itself.
        Assert.Equal(new RouteAnswer("XEXA", "XEXB", null, 53, 52, 52, 1), Last<RouteAnswer>("route"));
        Assert.Equal(new EveningAnswer(Evenings.Unknown, 40, 40, null, null), Last<EveningAnswer>("evening"));
        // From 5 on there is a middle, and one that can't be told is no fifth.
        Assert.Equal(new LandingAnswer(1.3, null), One("landing", Book(5, Of)).Values);
        var gap = One("landing", Book(5, d => d == 1 ? Flight(d, ("landing.g", null)) : Of(d)));
        Assert.Equal((true, 1), (gap.Alone, gap.Count));
        // The last one can't be told: no earlier one stands in for it.
        Assert.Equal((Answers.CantTell, Reasons.NotRecorded), One("landing", Book(4, d => Flight(d, ("landing.g", d == 3 ? null : 1.3)))) is var a ? (a.State, a.Reason) : default);
    }

    [Theory]
    [InlineData("wind", "landing.crosswind", 12)]
    [InlineData("night", "landing.sunHeight", -20)]
    public void Risk_3_with_7_landings_in_a_group_the_question_waits(string id, string key, double value)
    {
        List<BookRow> With(int count) => Book(30, d => d < count ? Flight(d, (key, value)) : Flight(d));
        var waits = One(id, With(7));
        Assert.Equal((Answers.Waiting, 7, 8, 0), (waits.State, waits.Count, waits.Need, waits.ToGo));
        var pair = waits.Values is WindAnswer wind ? wind.Centreline : ((NightAnswer)waits.Values!).Touchdown;
        Assert.Equal((7, 23, null, null), (pair.First.Count, pair.Second.Count, pair.First.Middle, pair.Second.Middle));
        var enough = One(id, With(8));
        Assert.Equal((Answers.Answered, 30, null), (enough.State, enough.Count, enough.Need));
        Assert.Equal(Answers.Waiting, One(id, Book(30, d => d < 23 ? Flight(d, (key, value)) : Flight(d))).State);
        // The flights of a group are there and none can tell: it would wait for ever. With 7 the eighth may be another.
        (string, string?) Untold(int count)
        {
            var never = Answers.Of(Book(30, d => d < count ? Flight(d, (key, value), ("landing.g", null)) : Flight(d)), 0, r => r.Flight.At >= Day0.AddDays(count), NeverSeen).Answers.Single(a => a.Id == id);
            return (never.State, never.Reason);
        }
        Assert.Equal((Answers.CantTell, id == "wind" ? Answers.SceneryBeside : Reasons.NotRecorded), Untold(8));
        Assert.Equal((Answers.Waiting, null), Untold(7));
        // The wind or the sun of no landing is known: no group ever fills. One that is known, or fewer flights, and it waits.
        (string, string?, int?) Unknown(int flights, int known) =>
            One(id, Book(flights, d => Flight(d, (key, d < known ? 0 : null)))) is var a ? (a.State, a.Reason, a.Need) : default;
        Assert.Equal((Answers.CantTell, Reasons.NotRecorded, null), Unknown(8, 0));
        // No landing before 1.0.16 has the sim's time: the night waits for those to come.
        var older = One(id, Book(30, d => Flight(d, (key, null)) with { FromEarlierVersion = d < 23 }));
        Assert.Equal((id == "wind" ? Answers.CantTell : Answers.Waiting, 0), (older.State, older.Count));
        Assert.All([Unknown(7, 0), Unknown(8, 1)], w => Assert.Equal((Answers.Waiting, null, 8), w));
    }

    [Fact]
    public void The_night_cant_be_told_only_after_8_landings_and_with_every_flight_worked_out()
    {
        BookRow Dark(int day) => Flight(day, ("landing.sunHeight", null));
        BookRow NoLanding(int day) => Dark(day) is var row ? row with { Flight = row.Flight with { Metrics = row.Flight.Metrics.Select(m => m.Value is null ? m with { Reason = Reasons.NoTouchdown } : m).ToList() } } : row;
        (string, string?, int) Night(int landings, params IEnumerable<BookRow> after) => One("night", [.. Book(landings, Dark), .. after]) is var a ? (a.State, a.Reason, a.ToGo) : default;
        Assert.Equal((Answers.Waiting, null, 0), Night(7, NoLanding(7)));
        Assert.Equal((Answers.CantTell, Reasons.NotRecorded, 0), Night(8, NoLanding(8)));
        Assert.Equal((Answers.Waiting, null, 1), Night(8, Older(Flight(8))));
    }

    [Fact]
    public void A_flight_is_from_before_1_0_16_until_the_moment_the_book_came_to_it()
    {
        var flights = Book(3).Select(r => r.Flight).ToList();
        bool[] Before(DateTimeOffset? since) => BookRow.Of(flights.Select(f => new EarlierFlight(f.Id, null, f.Type)).ToList(), flights.ToDictionary(f => f.Id), new KnownAirports(),
            TimeZoneInfo.Utc, ScoreDraft.Current, since).Select(r => r.FromEarlierVersion).ToArray();
        Assert.Equal([true, false, false], Before(flights[1].FirstSampleAt));
        Assert.Equal([true, true, true], Before(null));
    }

    [Fact]
    public void Risk_4_half_a_book_gives_no_answer_and_says_how_many_flights_are_to_go()
    {
        var answers = All(Book(30), unread: 7);
        Assert.Null(answers.GoesWith);
        Assert.All(answers.Answers.Where(a => a.Id != "fuel"), a => Assert.Equal((Answers.Waiting, 7, null), (a.State, a.ToGo, a.Values)));
        // Right after the update: what 1.0.15 had is told, what is new waits. The newest ten are worked out.
        var after = All(Book(30, d => d < 20 ? Older(Flight(d)) : Flight(d))).Answers.ToDictionary(a => a.Id);
        Assert.Equal(["runway", "wind", "night", "told"], after.Values.Where(a => a.State == Answers.Waiting).Select(a => a.Id));
        Assert.Equal([10, 20, 20], new[] { "runway", "wind", "told" }.Select(id => after[id].ToGo));
        Assert.Equal((20, 20), (after["landing"].Count, after["landing"].Of));
        // Inside an answer that is told its new values wait too, and are not those of the ten.
        Assert.Equal(new AnswerFigure(null, 10, 20, 10), ((DescentAnswer)after["descent"].Values!).Level);
        Assert.Equal(new WithoutWind(null, null, null, null, 0, 20, 10), ((AirTimeAnswer)after["plan"].Values!).Wind);
        // All of them wait too, and each flight that is to come is told: nothing is counted by the method before.
        var half = Book(30, d => d < 20 ? Older(Flight(d)) : Flight(d));
        var runway = Asked("runway", half, new(null, Split.All, "wind"));
        Assert.Equal((Answers.Waiting, 20, 30, null), (runway.Answer.State, runway.Answer.ToGo, runway.Answer.Of, runway.Answer.Values));
        Assert.Equal((20, 0, 10), runway.Asked!.Split is { } split ? (split.ToCome, split.CantTell, split.Groups!.Sum(g => g.Count)) : default);
        var untold = Asked("runway", half, new(null, Split.All, "eve")).Asked!.Split!.Groups!.Single(g => g.Count > 0).Middle;
        Assert.Equal(new AnswerFigure(null, 10, 30, 20), untold);
        // Each middle goes back into the flights before the range.
        var landing = Assert.IsType<LandingPage>(Asked("landing", Book(30).Select((r, i) => i < 10 ? r with { Flight = r.Flight with { NotWorkedOut = true } } : r).ToList(), new(null, "20")).Page);
        Assert.Equal((10, true), (landing.ToGo, landing.Landings.All(l => l.Middle is null)));
        // The old flights lie outside of the last 20.
        Assert.Equal(Answers.Answered, One("runway", Book(30, d => d < 10 ? Older(Flight(d)) : Flight(d))).State);
    }

    /// <summary>What a pilot's landings are like in the invented books: how far the G and the place go up and down.</summary>
    private sealed record Landings(double G, double Feet, double Middle);

    /// <summary>
    /// Landings one after the other on so many types, some of them at night and with a wind across, and how much higher and farther off those are.
    /// </summary>
    private static List<BookRow> Invented(Random random, int types, double share, Landings of, double higher = 0, double farther = 0) => Enumerable.Range(0, 100).Select(d =>
    {
        double Bell() => Enumerable.Range(0, 12).Sum(_ => random.NextDouble()) - 6;
        var other = random.NextDouble() < share;
        return Flight(d, ("landing.sunHeight", other ? -20 : 20), ("landing.crosswind", other ? 12 : 2), ("landing.g", 1.35 + of.G * Bell() + (other ? higher : 0)),
            ("landing.centreline", Math.Abs(of.Middle + of.Feet * Bell()) + (other ? farther : 0))) with { Aircraft = "XT" + random.Next(types) };
    }).ToList();

    /// <summary>The number of flights at the first look that tells a difference. A look is after every flight, for its type.</summary>
    private static int? First(List<BookRow> book, string id) => Enumerable.Range(16, book.Count - 15).Cast<int?>().FirstOrDefault(n =>
    {
        var (rows, type) = (book.GetRange(0, n!.Value), book[n.Value - 1].Aircraft);
        return id == "wind" ? Together.CrosswindAndCentreline(rows, type, _ => true).Difference == Together.There
            : Together.NightAndTouchdown(rows, type).Difference == Together.There || Together.NightAndCentreline(rows, type, _ => true).Difference == Together.There;
    });

    [Theory]
    [InlineData("night")]
    [InlineData("wind")]
    public void Risk_5_of_100_pilots_who_land_alike_about_5_at_most_ever_read_of_a_difference(string id)
    {
        const int Books = 1000;
        foreach (var types in new[] { 1, 2 })
            foreach (var of in new Landings[] { new(0.1, 10, 40), new(0.15, 25, 0), new(0.1, 40, 0) })
            {
                var ever = 0;
                Parallel.For(0, Books, i => { if (First(Invented(new(1160000 + i), types, 0.5, of), id) is not null) Interlocked.Increment(ref ever); });
                output.WriteLine($"{id}, {types} types, {of}: {100.0 * ever / Books} of 100");
                Assert.True(ever <= 0.05 * Books, $"{ever} of {Books}: {types} types, {of}");
            }
    }

    [Theory]
    [InlineData("night", 0.25, 0.1, 0, 65)]
    [InlineData("night", 0.25, 0.15, 0, 95)]
    [InlineData("night", 0.5, 0.1, 0, 90)]
    [InlineData("wind", 0.25, 0, 20, 90)]
    [InlineData("wind", 0.25, 0, 30, 95)]
    public void A_real_difference_is_seen(string id, double share, double higher, double farther, int leastOf100)
    {
        const int Books = 400;
        var seen = new System.Collections.Concurrent.ConcurrentBag<int>();
        Parallel.For(0, Books, i => { if (First(Invented(new(1160000 + i), 1, share, new(0.1, 10, 40), higher, farther), id) is { } at) seen.Add(at); });
        int? After(double of) => seen.Order().Cast<int?>().ElementAtOrDefault((int)(of * Books) - 1);
        output.WriteLine($"{id}, {share} of the landings, +{higher} G, +{farther} ft: {100.0 * seen.Count / Books} of 100, half after {After(0.5)}, 80 after {After(0.8)}");
        Assert.True(100 * seen.Count >= leastOf100 * Books, $"{seen.Count} of {Books}");
    }

    [Fact]
    public void Middles_that_may_be_apart_by_chance_are_no_difference()
    {
        string? Night(Func<int, double> atNight, Func<int, double> byDay, double off = 10) => Values<NightAnswer>("night", Book(20, d => d < 8
            ? Flight(d, ("landing.sunHeight", -20), ("landing.g", atNight(d)), ("landing.centreline", off)) : Flight(d, ("landing.g", byDay(d))))).Difference;
        Assert.Equal(Together.There, Night(_ => 1.35, _ => 1.3));
        Assert.Equal(Together.Not, Night(_ => 1.34, _ => 1.3));
        // Half of either are high and half low, so the middles say little.
        Assert.Equal(Together.MayBeChance, Night(d => d < 5 ? 1.5 : 1.1, d => d % 2 == 0 ? 1.4 : 1.2));
        // The place alone differs, by 20 ft.
        Assert.Equal(Together.There, Night(_ => 1.3, _ => 1.3, 30));
        Assert.Equal(Together.Not, Night(_ => 1.3, _ => 1.3, 20));
    }

    [Fact]
    public void The_flying_questions_count_the_last_20_flights_on_the_type_flown_last()
    {
        var gates = (bool high, bool low) => (IReadOnlyList<GateView>)[new(1000, high, null, []), new(500, low, null, [])];
        BookRow Of(int d)
        {
            // 5 before the last 20, then 3 late, 2 early, 1 not known, 14 within; 4 not stable at 1,000 ft, one of them not at 500 ft either.
            var i = d - 5;
            var row = Flight(d, ("landing.g", i < 0 ? 3 : 1.2 + i * 0.01), ("landing.point", 1000 + i * 100), ("landing.centreline", i % 2 == 0 ? -20 : 40),
                ("landing.exact", i == 4 ? 0 : 1), ("flight.topOfDescent", i < 0 ? 90 : i < 3 ? 32.1 : i < 5 ? 27.9 : i == 5 ? null : 32), ("approach.goArounds", i == 7 ? 1 : 0));
            return row with { Flight = row.Flight with { Gates = gates(i > 3, i != 0) } };
        }
        var rows = Book(25, Of);
        rows.InsertRange(20, Enumerable.Range(100, 30).Select(d => Flight(d, ("landing.g", 5)) with { Aircraft = "XQAD" }));
        rows.Add(Flight(200, ("landing.g", 5)) with { Aircraft = null });
        var landing = One("landing", rows);
        Assert.Equal(("XTWN", 20, 20, false, new LandingAnswer(1.3, null)), (landing.Type, landing.Count, landing.Of, landing.Alone, landing.Values));
        Assert.Equal(new RunwayAnswer(new(2000, 20, 20, 0), new(30, 20, 20, 0), true, false), One("runway", rows).Values);
        var stable = Values<StableAnswer>("stable", rows);
        Assert.Equal((16, 1, 20, 1, 20), (stable.Stable, stable.NotAt500, stable.Known500, stable.GoneAround, stable.KnownGoAround));
        var descent = One("descent", rows);
        Assert.Equal((19, 20, new DescentAnswer(null, 14, 3, 2, new(2, 20, 20, 0))), (descent.Count, descent.Of, descent.Values));
        // Scenery beside the list: the place along the runway stands, the centreline can't be told.
        var beside = Answers.Of(rows, 0, _ => false, NeverSeen).Answers.Single(a => a.Id == "runway").Values;
        Assert.Equal(new RunwayAnswer(new(2000, 20, 20, 0), new(null, 0, 20, 0), true, true), beside);
    }

    [Fact]
    public void What_is_usual_and_what_changed_do_not_follow_the_range()
    {
        static string Json(object? of) => JsonSerializer.Serialize(of, JsonSerializerOptions.Web);
        var changed = 0;
        for (var seed = 0; seed < 20; seed++)
        {
            var dice = new Random(60 + seed);
            var rows = Book(140, d => Flight(d, ("landing.g", 1.1 + 0.3 * dice.NextDouble() + (d < 114 ? 0 : 0.3)), ("landing.point", dice.Next(500, 3000)), ("landing.centreline", dice.Next(-60, 60)),
                ("flight.topOfDescent", dice.Next(20, 45)), ("flight.airTime", dice.Next(40, 60))) with { Aircraft = dice.Next(6) == 0 ? "XQAD" : "XTWN" });
            foreach (var type in new[] { "XTWN", "XQAD" })
                foreach (var id in new[] { "landing", "runway", "stable", "descent", "plan" })
                {
                    var on = rows.Where(r => r.Aircraft == type).ToList();
                    // As it was when the newest flight on the type was the last one of the book.
                    var own = AnswerPages.Of(One(id, on), on, _ => true);
                    changed += own.Answer.Changes.Count;
                    foreach (var range in Split.Ranges)
                    {
                        var asked = Asked(id, rows, new(type, range));
                        var told = range == Split.All ? on.Count : Math.Min(on.Count, int.Parse(range));
                        Assert.Equal((id, type, range, told, told), (id, asked.Answer.Type, asked.Asked!.Range, asked.Answer.Of, asked.Answer.Count));
                        Assert.Equal((id, range, Json(own.Answer.Changes)), (id, range, Json(asked.Answer.Changes)));
                        (string, string) Own(AnswerPage? page) => page switch
                        {
                            LandingPage p => (Json(p.Usual), Json(p.Form)), StablePage p => (Json(p.Descent with { Sets = null }), Json(p.Form)),
                            DescentPage p => (Json(p.Stable with { Sets = null }), Json(p.Form)), PlanPage p => ("", Json(p.Form)), _ => ("", ""),
                        };
                        Assert.Equal((id, range, Own(own.Page)), (id, range, Own(asked.Page)));
                        // The flights that are drawn follow it.
                        Assert.Equal((id, range, told), (id, range, asked.Page switch
                        {
                            LandingPage p => p.Landings.Count, RunwayPage p => p.Landings.Count, StablePage p => p.Flights.Count, DescentPage p => p.Flights.Count, PlanPage p => p.Flights.Count, _ => 0,
                        }));
                    }
                }
        }
        Assert.InRange(changed, 20, 1000);
    }

    [Fact]
    public void A_question_is_asked_of_a_type_a_range_and_a_split_only_where_it_has_them()
    {
        bool Has(string id, string? type = null, string? range = null, string? by = null) => Split.Fits(id, new(type, range, by));
        string[] ids = [.. Answers.Questions.Select(q => q.Id)];
        Assert.Equal(["landing", "runway", "stable", "descent", "wind", "night", "plan"], ids.Where(id => Has(id, "XTWN")));
        Assert.All(Split.Ranges, range => Assert.Equal(["landing", "runway", "stable", "descent", "plan"], ids.Where(id => Has(id, range: range))));
        Assert.All(["wind", "to", "len", "eve", "reg"], by => Assert.Equal(["landing", "runway", "stable", "descent"], ids.Where(id => Has(id, by: by))));
        Assert.Equal((3, 2), (ids.Count(id => Has(id, by: "down")), ids.Count(id => Has(id, by: "app"))));
        Assert.All(["", "0", "10", "020", "ALL", "20,50"], range => Assert.False(Has("landing", range: range)));
        Assert.All(["", "airport", "WIND", "word", "wind,to"], by => Assert.False(Has("landing", by: by)));

        // Only what the book has.
        IReadOnlyList<string> Ranges(int flights) => Asked("landing", Book(flights), new(Range: "20")).Asked!.Ranges;
        Assert.Equal(["20", "20 all", "20 all", "20 50 all"], new[] { 20, 21, 50, 51 }.Select(n => string.Join(" ", Ranges(n))));
        Assert.Equal((0, null), Asked("landing", Book(9), new(By: "wind")).Asked is { } few ? (few.Splits.Count, few.Split!.Groups) : default);
        // The pair and the row of another type are of that type.
        var rows = Book(40, d => Flight(d, ("landing.crosswind", d % 2 == 0 ? 2 : 12)) with { Aircraft = d < 30 ? "XTWN" : "XQAD" });
        var other = Answers.Of(rows, 0, _ => true, NeverSeen, "XTWN");
        Assert.Equal(("XTWN", 30, 5), (other.Type, other.Answers.Single(a => a.Id == "wind").Count, rows.TakeLast(10).Count(r => Together.WindAcross(r) > 10)));
        Assert.Equal((30, null), Asked("wind", rows, new("XTWN")) is { Page: WindPage page, Asked: { } wind } ? (page.Landings.Count, wind.Range) : default);
        // Half a book: the type may still come, and nothing is split.
        var unread = AnswerPages.Of(Answers.One("stable", rows, 3, _ => true, NeverSeen, new("XNEW", Split.All, "wind"))!, rows, _ => true, new("XNEW", Split.All, "wind"), 3);
        Assert.Equal((Answers.Waiting, 3, null), (unread.Answer.State, unread.Answer.ToGo, unread.Asked!.Split!.Groups));
    }

    [Fact]
    public void The_plan_s_wind_and_the_one_met_are_compared_only_where_enough_of_the_way_was_flown()
    {
        // 5 min off the plan is within, 6 is not. Without the wind all are 1 min off.
        List<BookRow> With(int passed) => Book(20, d => Flight(d, ("flight.airTime", 50 + (d < 12 ? -5 : 6)), ("flight.airTimeExpected", 51 + (d < 12 ? -5 : 6)),
            ("flight.windPassed", d < passed ? InsightsRules.WindPassedShare : 0.79)));
        Assert.Equal(new AirTimeAnswer(null, 12, new(null, 5, 10, 20, 5, 20, 0)), One("plan", With(5)).Values);
        Assert.Equal(new AirTimeAnswer(null, 12, new(null, null, null, null, 4, 20, 0)), One("plan", With(4)).Values);
    }

    [Fact]
    public void The_plan_is_judged_by_flights_that_ended_where_it_went_and_the_first_ten_stand_from_60_on()
    {
        var rows = Book(61, d => Flight(d, ("flight.airTime", d < 10 ? 44 : 49)));
        rows[60] = rows[60] with { To = null, ToReason = "endedElsewhere", LandedAt = "XEXC" };
        PlanPage Page(List<BookRow> of) => Assert.IsType<PlanPage>(AnswerPages.Of(One("plan", of), of, _ => true).Page);
        var (answer, page) = (One("plan", rows), Page(rows));
        Assert.Equal((19, 20, 19, 19), (answer.Count, answer.Of, page.Air.Count, page.Flights.Count(f => f.Calm is not null)));
        Assert.Equal((60, 6d, 1d), (page.Form.Told, page.Form.First10, page.Form.Last10.Value));
        Assert.Equal((null, 1d), Page(rows.Skip(1).ToList()).Form is var under ? (under.First10, under.Last10.Value) : default);
        var alone = One("plan", [rows[60]]);
        Assert.Equal((Answers.CantTell, "endedElsewhere"), (alone.State, alone.Reason));
    }

    [Fact]
    public void Told_says_did_not_come_and_none_told_only_from_what_was_read()
    {
        (double? Told, double? Met)[] flights = [(1, 1), (1, 1), (1, 0), (1, null), (0, 0), (0, 1), (0, null), (null, 1), (null, null)];
        var told = One("told", Book(9, d => Flight(d, ("told.storm", flights[d].Told), ("met.storm", flights[d].Met), ("told.rough", d < 8 ? 0 : null))));
        Assert.Equal((8, 9), (told.Count, told.Of));
        Assert.Equal(new ToldAnswer(new(4, 2, 1, 1, 3, 1, 1, 1), new(0, 0, 0, 0, 8, 0, 0, 0)), told.Values);
        var none = One("told", Book(9, d => Flight(d, ("told.storm", null), ("told.rough", null))));
        Assert.Equal((Answers.CantTell, Reasons.NotRecorded, null), (none.State, none.Reason, none.Values));
    }

    [Fact]
    public void The_same_route_is_the_same_from_to_and_type()
    {
        var rows = Book(9, d => Flight(d, ("flight.airTime", d == 1 ? null : 50 + d)));
        rows[2] = rows[2] with { Aircraft = "XQAD" };
        rows[3] = rows[3] with { To = "XEXC" };
        rows[4] = rows[4] with { Flight = rows[4].Flight with { Departure = "XEXC" } };
        var route = One("route", rows);
        Assert.Equal((6, "XTWN", new RouteAnswer("XEXA", "XEXB", 6, 58, 50, 57, 4)), (route.Count, route.Type, route.Values));
        var first = One("route", [.. rows, Flight(9) with { To = "XEXD" }]);
        Assert.Equal((Answers.Waiting, 1, 2), (first.State, first.Count, first.Need));
        var away = One("route", [.. rows, Flight(9) with { To = null, ToReason = "endedElsewhere" }]);
        Assert.Equal((Answers.CantTell, "endedElsewhere"), (away.State, away.Reason));
        // It landed at another airport than the plan's: it is on the route to that one, and the plan of the other says nothing of it.
        var diverted = rows[8] with { To = null, ToReason = "endedElsewhere", LandedAt = "XEXC" };
        List<BookRow> two = [.. rows.Take(8), diverted];
        var there = One("route", two);
        Assert.Equal((2, new RouteAnswer("XEXA", "XEXC", 2, 58, 53, 53, 1)), (there.Count, there.Values));
        Assert.Contains("to=XEXC", there.Sets!["count"]);
        Assert.Equal([("f3", "XEXC", 53d, 50d), ("f8", "XEXC", 58d, null)], Assert.IsType<RoutePage>(AnswerPages.Of(there, two, _ => true).Page).Flights.Select(f => (f.Id, f.To, f.Air, f.AirPlan)));
    }

    [Fact]
    public void The_evening_is_its_largest_step_beside_the_middle_of_the_evenings_where_it_was_read()
    {
        BookRow With(int d, int? boarding)
        {
            var row = Flight(d);
            var start = row.Flight.StartAt!.Value;
            return boarding is not { } minutes ? row : row with
            {
                Flight = row.Flight with { Services = [new(ServiceSource.Handling, StandService.Boarding, start.AddMinutes(1), start.AddMinutes(1 + minutes))] },
            };
        }
        // 8 of the 12 evenings before had the boarding read, from 10 to 17 min.
        var rows = Book(13, d => With(d, d == 12 ? 31 : d < 4 ? null : 6 + d));
        var evening = One("evening", rows);
        Assert.Equal((8, false, new EveningAnswer(EveningAccount.Services, 31, 40, 14, 8)), (evening.Count, evening.Alone, evening.Values));
        Assert.Equal(new EveningAnswer(EveningAccount.Services, 31, 40, null, null), One("evening", rows.Skip(5).ToList()).Values);
        // Without the services the time not told apart is compared with that of every evening before.
        Assert.Equal(12, Values<EveningAnswer>("evening", [.. rows.SkipLast(1), With(12, null)]).MiddleOf);
        var offline = One("evening", Book(3, d => Flight(d) is var r ? r with { Flight = r.Flight with { StartAt = null } } : r));
        Assert.Equal((Answers.CantTell, Reasons.NoTimes), (offline.State, offline.Reason));
    }

    [Fact]
    public void ATC_is_the_share_of_the_minutes_in_the_air_and_counts_only_flights_that_kept_it()
    {
        // 12 of 47 min in the air, but one flight of 470 min had it all the way. What was online on the ground is not counted.
        var rows = Book(9, d => d < 4 ? Flight(d) is var r ? r with { Flight = r.Flight with { Atc = [] } } : r : Flight(d));
        Assert.Equal((5, 9, new AtcAnswer(26)), One("atc", rows) is var a ? (a.Count, a.Of, a.Values) : default);
        var off = rows[8].Flight.TakeOff!.Value;
        rows[8] = rows[8] with { Flight = rows[8].Flight with { Landed = off.AddMinutes(470), Atc = [new(AtcKind.Centre, "XEXX_CTR", null, false, off, off.AddMinutes(470))] } };
        Assert.Equal(new AtcAnswer(79), One("atc", rows).Values);
        Assert.Equal((Answers.CantTell, Reasons.NotKept), One("atc", rows.Take(4).ToList()) is var none ? (none.State, none.Reason) : default);
    }

    [Fact]
    public void The_page_of_an_answer_draws_the_flights_the_answer_is_of()
    {
        var rows = Book(70, d => Flight(d, ("landing.crosswind", d % 3 == 0 ? -13.4 : 2), ("landing.sunHeight", d % 2 == 0 ? -20 : 20), ("landing.g", d < 60 ? 1.2 : 1.4),
            ("landing.point", d >= 65 ? 2600 : 1500), ("landing.centreline", d == 69 ? 20 : -10), ("told.storm", d == 60 ? 1 : 0), ("met.rough", d == 61 ? null : 0)));
        T Page<T>(string id) where T : AnswerPage => Assert.IsType<T>(AnswerPages.Of(One(id, rows), rows, _ => true).Page);

        var landing = Page<LandingPage>("landing");
        Assert.Equal((70, 1.2, 1.4, null, 1.4), (landing.Landings.Count, landing.Form.First10, landing.Form.Last10.Value, landing.Landings[3].Middle, landing.Landings[^1].Middle));
        Assert.Equal((-13d, "f0", 1.4), (landing.Landings[0].Across, landing.Landings[0].Id, landing.Usual!.Value));
        double? Middle(int of) => Assert.IsType<LandingPage>(AnswerPages.Of(One("landing", rows.Take(of).ToList()), rows.Take(of).ToList(), _ => true).Page).Form.Last10.Value;
        Assert.Equal((null, 1.2), (Middle(4), Middle(5)));
        var runway = Page<RunwayPage>("runway");
        Assert.Equal((20, 5, 20, 19, 1, 20), (runway.Landings.Count, runway.Beyond, runway.BeyondOf, runway.Left, runway.Right, runway.SideOf));
        Assert.Equal(20, runway.Landings[^1].Side);
        // Under ten landings the places are drawn and not counted.
        var few = Assert.IsType<RunwayPage>(AnswerPages.Of(One("runway", rows.Take(9).ToList()), rows.Take(9).ToList(), _ => true).Page);
        Assert.Equal((9, null, null, null), (few.Landings.Count, few.Beyond, few.Left, few.Right));
        Assert.All(Page<StablePage>("stable").Flights, f => Assert.Equal((2, false), (f.Gates.Count, f.GoneAround)));
        // The first ten and the last ten are those on the type; under five the last ten have no middle.
        var form = Page<StablePage>("stable").Form;
        Assert.Equal((70, 10d, 10d), (form.Told, form.First10, form.Last10.Value));
        Assert.Equal((70, 0d), Page<DescentPage>("descent").Form is var off ? (off.Told, off.First10) : default);
        var mixed = rows.Select((r, i) => i < 30 ? r with { Aircraft = "XQAD" } : r).ToList();
        Assert.Equal(40, Assert.IsType<StablePage>(AnswerPages.Of(One("stable", mixed), mixed, _ => true).Page).Form.Told);
        Assert.Null(Assert.IsType<StablePage>(AnswerPages.Of(One("stable", rows.Take(4).ToList()), rows.Take(4).ToList(), _ => true).Page).Form.Last10.Value);
        // A start of the descent counted late is not rounded into the band.
        var late = Book(20, d => Flight(d, ("flight.topOfDescent", 32.1)));
        Assert.Equal(20, ((DescentAnswer)One("descent", late).Values!).Late);
        Assert.All(Assert.IsType<DescentPage>(AnswerPages.Of(One("descent", late), late, _ => true).Page).Flights, f => Assert.True(f.Minutes > 2));
        // The flights of "stable" are there also when the last one can't be judged; those of another question are not.
        var unjudged = rows.Select((r, i) => i == rows.Count - 1 ? r with { Flight = r.Flight with { Gates = [new(1000, null, "notRecorded", []), new(500, null, "notRecorded", [])] } } : r).ToList();
        var few3 = unjudged.TakeLast(3).ToList();
        Assert.Equal(Answers.CantTell, One("stable", few3).State);
        Assert.Equal(3, Assert.IsType<StablePage>(AnswerPages.Of(One("stable", few3), few3, _ => true).Page).Flights.Count);
        Assert.Equal((20, 0d, 2d), Page<DescentPage>("descent").Flights is var down ? (down.Count, down[0].Minutes, down[0].Level) : default);
        // The two middles of the G, and nothing said of what lies between them.
        var wind = Page<WindPage>("wind");
        Assert.Equal((60, 24, 46, null), (wind.Landings.Count, wind.Touchdown.First.Count, wind.Touchdown.Second.Count, wind.Touchdown.Difference));
        // The logbook has the same two parts of it, each with its side.
        var blown = Books.View(rows.Select(r => r with { Flight = r.Flight with { Metrics = [Books.Told(MetricKeys.LandingCrosswind, -8.6), Books.Told(MetricKeys.LandingHeadwind, 7.6)] } }).ToList()).Logbook[0];
        Assert.Equal((9d, -9d, 8d), (blown.Across, blown.WindLeft, blown.WindAhead));
        Assert.Equal((60, 30), Page<NightPage>("night").Landings is var night ? (night.Count, night.Count(n => n.Night)) : default);
        var plan = Page<PlanPage>("plan");
        Assert.Equal((-3d, -1d, -3d, null), (plan.Flights[0].Air, plan.Flights[0].Calm, plan.Air.Value, plan.TaxiOut.Value));
        var told = Page<ToldPage>("told");
        Assert.Equal(("f69", "f60", 20), (told.Newest, Assert.Single(told.Flights).Id, told.Of));
        Assert.Equal(new ToldSide(null, Reasons.NotRecorded), WeatherSides.Of(rows[61]).RoughMet);
        Assert.Equal((70, 47d, 50d, 20d), Page<RoutePage>("route").Flights is var route ? (route.Count, route[0].Air, route[0].AirPlan, route[0].Wind) : default);
        var evening = Page<EveningPage>("evening");
        Assert.Equal((20, 40d, new StepMiddle("unknown", 40, 20)), (evening.Evenings.Count, evening.Evenings[^1].Middle, evening.Steps[^1]));
        var atc = Page<AtcPage>("atc");
        Assert.Equal(("XEXX_CTR", 20), (Assert.Single(atc.Positions).Callsign, atc.Flights.Count));
        Assert.Equal([("online", 12d), ("noneSeen", 35d)], atc.Flights[0].Along.Select(a => (a.State, (a.To - a.From).TotalMinutes)));
        // Without an answer there is nothing to draw, but for the approaches that are known.
        AnswerView Waits(List<BookRow> of, int unread) => All(of, unread: unread).Answers.Single(a => a.Id == "stable");
        var half = rows.Select((r, i) => i < 64 ? r with { Flight = r.Flight with { NotWorkedOut = true } } : r).ToList();
        foreach (var (of, unread, known) in new[] { (rows, 3, 20), (half, 0, 6) })
        {
            Assert.Equal(Answers.Waiting, Waits(of, unread).State);
            Assert.Equal(known, Assert.IsType<StablePage>(AnswerPages.Of(Waits(of, unread), of, _ => true).Page).Flights.Count);
        }
        Assert.Null(AnswerPages.Of(One("fuel", rows), rows, _ => true).Page);
        Assert.Null(AnswerPages.Of(All(rows, unread: 3).Answers[0], rows, _ => true).Page);
    }

    [Fact]
    public void Changed_stands_until_the_answer_is_opened_after_the_flight_it_began_with()
    {
        // From the 41st on higher and longer in the air without the wind; the change is there with the 60th.
        var rows = Book(70, d => Flight(d, ("landing.g", d < 40 ? 1.2 : 1.6), ("flight.airTime", d < 40 ? 48 : 58)));
        var ended = rows[59].Flight.OnBlocks!.Value;
        AnswerView At(string id, DateTimeOffset? opened, IReadOnlyList<BookRow>? of = null, string type = "XTWN") =>
            All(of ?? rows, opened is { } at ? Answers.Seen([new("goal", id, ended, null, null, null), new(Answers.SeenKind, Answers.SeenTopic(id, type), at, null, null, null)]) : NeverSeen).Answers.Single(a => a.Id == id);
        var change = Assert.Single(At("landing", null).Changes);
        Assert.Equal((Usual.Touchdown, true, "f59", true), (change.Measure, change.Over, change.Since, change.New));
        Assert.True(At("landing", ended.AddMinutes(-1)).Changed);
        var seen = At("landing", ended.AddMinutes(1));
        Assert.Equal((false, rows[59].Date), (seen.Changed, seen.ChangedOn));
        Assert.True(At("landing", ended.AddMinutes(1), type: "XQAD").Changed);
        Assert.Equal(Usual.AirTime, Assert.Single(At("plan", null).Changes).Measure);
        // Under 60 on the type there is none, whatever another type did, nor where the winds can't be compared.
        Assert.Empty(At("plan", null, rows.Select((r, i) => i < 15 ? r with { Aircraft = "XQAD" } : r).ToList()).Changes);
        Assert.Empty(At("plan", null, Book(70, d => Flight(d, ("flight.airTime", d < 40 ? 48 : 58), ("flight.windPassed", 0.5)))).Changes);
    }

    [Fact]
    public void Without_a_flight_all_wait_for_the_first_and_the_values_are_in_what_a_page_reads()
    {
        Assert.All(All([]).Answers, a => Assert.Equal((Answers.Waiting, 0, 1), (a.State, a.Count, a.Need)));
        var fuel = One("fuel", Book(30));
        Assert.Equal((Answers.CantTell, Reasons.FuelUnproven), (fuel.State, fuel.Reason));
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(All(Book(30)), JsonSerializerOptions.Web));
        var landing = json.RootElement.GetProperty("answers")[0];
        Assert.Equal(1.3, landing.GetProperty("values").GetProperty("g").GetDouble());
        Assert.False(landing.GetProperty("changed").GetBoolean());
    }
}
