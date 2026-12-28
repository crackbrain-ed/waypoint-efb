using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Airports;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using static WayPoint.Tests.Books;

namespace WayPoint.Tests;

/// <summary>Which flights are behind a number.</summary>
public sealed class FlightSetTests
{
    /// <summary>The pilot's own band: another than the one a book without a goal is judged by.</summary>
    private static readonly GoalChoice Band = new(FocusGoals.Rate, 150, 250);
    private static readonly SetRules Rules = new(BookRow.CentrelineTold, Band);
    /// <summary>A type and a registration with every sign that means something in a set or an address.</summary>
    private const string OddType = "Example; type=A & <b> 100% +1", OddRegistration = "X=1;last=20";

    /// <summary>A flight of a book thrown by dice. With gaps, each of its values is missing now and then.</summary>
    private static BookRow Thrown(int day, Random dice, bool gaps)
    {
        double? Maybe(double value) => gaps && dice.Next(8) == 0 ? null : value;
        string? Text(string value) => gaps && dice.Next(12) == 0 ? null : value;
        double Any(int from, int to) => from + dice.NextDouble() * (to - from);
        bool? Gate() => gaps && dice.Next(8) == 0 ? null : dice.Next(3) > 0;
        string[] fields = ["XEXA", "XEXB", "XEXC"];
        var row = Row(day, Text(fields[dice.Next(3)]), Text(fields[dice.Next(3)]), type: Text(dice.Next(4) == 0 ? OddType : "XTWN"),
            registration: Text(dice.Next(2) == 0 ? OddRegistration : "X-EXMP"));
        var at = Day0.AddHours(day * 41 + dice.Next(24));
        var off = at.AddMinutes(Any(20, 70));
        // A whole knot, foot or minute often stands right at a limit.
        double Near(int from, int to) => dice.Next(2) == 0 ? dice.Next(from, to) : Any(from, to);
        var metrics = new[]
        {
            Told("landing.g", Maybe(Math.Round(Any(1, 2), 3))), Told("landing.rate", Maybe(Near(80, 320))), Told("landing.point", Maybe(Near(-300, 4000))),
            Told("landing.centreline", Maybe(Near(-60, 60))), Told("landing.crosswind", Maybe(Near(-16, 16))), Told("landing.runway", Maybe(new[] { 241, 60, 363 }[dice.Next(3)])),
            Told("flight.topOfDescent", Maybe(Near(95, 105))), Told("flight.topOfDescentPlan", 100), Told("flight.airTime", Maybe(Near(100, 140))),
            Told("flight.airTimePlan", 120), Told("approach.goArounds", Maybe(dice.Next(6) == 0 ? 1 : 0)),
        };
        // Every ninth landed at another airport than the one it was planned to, on a runway of that one.
        var elsewhere = day % 9 == 4 && row.To is { } planned ? fields[(Array.IndexOf(fields, planned) + 1) % 3] : null;
        return row with
        {
            To = elsewhere is null ? row.To : null, ToReason = elsewhere is null ? null : "endedElsewhere",
            Flight = row.Flight with
            {
                At = at, FirstSampleAt = at, StartAt = gaps && dice.Next(8) == 0 ? null : at, OffBlocks = off, TakeOff = off.AddMinutes(8), Landed = off.AddMinutes(128), OnBlocks = off.AddMinutes(133),
                Metrics = metrics, Gates = [new(1000, Gate(), null, []), new(500, Gate(), null, [])],
            },
            // Now and then it landed elsewhere than it was to.
            LandedAt = elsewhere ?? (row.To is null ? Text(fields[dice.Next(3)]) : null), Local = at.DateTime, SceneryBeside = gaps && dice.Next(10) == 0,
        };
    }

    private static List<BookRow> Book(int flights, int seed, bool gaps)
    {
        var dice = new Random(seed);
        return Enumerable.Range(0, flights).Select(d => Thrown(d, dice, gaps)).ToList();
    }

    /// <summary>What a condition means, said a second time from the bare values. Null: not known.</summary>
    private static bool? Meant(string key, string value, BookRow row)
    {
        double? M(string name) => row.Flight.Metrics.First(m => m.Key == name).Value;
        DateTime? start = row.Flight.StartAt is null ? null : row.Local;
        var (late, g) = (M("flight.topOfDescent") - 100, M("landing.g") is { } read ? Math.Round(read, 2, MidpointRounding.AwayFromZero) : (double?)null);
        var (high, low) = (row.Flight.Gates[0].Stable, row.Flight.Gates[1].Stable);
        return (key, value) switch
        {
            ("type", _) => row.Aircraft is { } type ? type == value : null,
            ("reg", _) => row.Flight.Registration is { } registration ? registration == value : null,
            ("from", _) => row.Flight.Departure is { } from ? from == value : null,
            ("to", _) => (row.To ?? row.LandedAt) is { } to ? to == value : null,
            ("route", _) => row.Flight.Departure is { } a && (row.To ?? row.LandedAt) is { } b ? value == $"{a}-{b}" || value == $"{b}-{a}" : null,
            ("rwy", _) => M("landing.runway") is { } code ? code == value switch { "24L" => 241, "06" => 60, "36R" => 363, _ => 0 } : null,
            ("since", _) => row.Flight.At.ToUnixTimeMilliseconds() >= long.Parse(value),
            ("before", _) => row.Flight.At.ToUnixTimeMilliseconds() < long.Parse(value),
            ("year", _) => $"{row.Local.Year}" == value,
            ("month", _) => row.Local.ToString("yyyy-MM", CultureInfo.InvariantCulture) == value,
            ("day", _) => row.Local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == value,
            ("wd", _) => start is { } s ? new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" }[int.Parse(value)] == s.DayOfWeek.ToString() : null,
            ("hour", _) => start is { } s ? $"{s.Hour}" == value : null,
            ("eve", _) => start is { } s ? s.Hour >= 18 == (value == "1") : null,
            ("len", _) => M("flight.airTime") is { } air ? air >= 119.5 == (value == "1") : null,
            ("wind", _) => M("landing.crosswind") is { } wind ? (Math.Abs(wind) >= 9.5 ? "2" : Math.Abs(wind) >= 4.5 ? "1" : "0") == value : null,
            ("down", "on") => late is { } l ? l is >= -2 and <= 2 : null,
            ("down", "late") => late is { } l ? l > 2 : null,
            ("down", "early") => late is { } l ? l < -2 : null,
            ("down", "off") => late is { } l ? l is > 2 or < -2 : null,
            ("down", "notlate") => late is { } l ? l <= 2 : null,
            ("app", "stable") => high,
            ("app", "un") => !high,
            ("app", "un5") => !low,
            ("app", "ga") => M("approach.goArounds") is { } n ? n > 0 : null,
            ("word", _) => g is { } w ? (w >= 1.75 ? "hard" : w > 1.5 ? "firm" : w >= 1.2 ? "good" : "soft") == value : null,
            ("missed", "stable") => !high,
            ("missed", "touchdown") => g is { } w ? w > 1.5 : null,
            ("missed", "rate") => M("landing.rate") is { } rate ? rate is < 150 or > 250 : null,
            ("missed", "descent") => late is { } l ? l is > 2 or < -2 : null,
            ("missed", "pushback") => row.Flight is { StartAt: { } began, OffBlocks: { } off } ? (off - began).TotalMinutes > 45 : null,
            ("missed", "threshold") => M("landing.point") is { } point ? point is < 0 or >= 2550 : null,
            ("missed", "centreline") => M("landing.centreline") is { } side && !row.SceneryBeside ? Math.Abs(side) >= 25 : null,
            _ => throw new ArgumentOutOfRangeException(nameof(key), $"{key}={value}", null),
        };
    }

    private static readonly (string Key, string[] Values)[] Conditions =
    [
        ("type", ["XTWN", OddType]), ("reg", ["X-EXMP", OddRegistration]), ("from", ["XEXA", "XEXB"]), ("to", ["XEXC", "XEXD"]), ("route", ["XEXA-XEXB", "XEXB-XEXC"]), ("year", ["2026", "2025"]), ("month", ["2026-03", "2026-05", "2025-03"]),
        ("day", ["2026-03-02", "2026-03-10"]), ("wd", ["0", "3", "6"]), ("hour", ["0", "18", "23"]), ("eve", ["0", "1"]), ("len", ["0", "1"]), ("wind", ["0", "1", "2"]),
        ("down", ["on", "late", "early", "off", "notlate"]), ("app", ["stable", "un", "un5", "ga"]), ("word", ["soft", "good", "firm", "hard"]), ("missed", [.. FocusGoals.Choices]),
    ];

    private static string Write(params (string Key, string Value)[] conditions) => string.Join(";", conditions.Select(c => $"{c.Key}={Uri.EscapeDataString(c.Value)}"));
    private static FlightSet Set(string written) => FlightSet.Read(written) ?? throw new ArgumentException(written);
    private static IEnumerable<string> Ids(IEnumerable<BookRow> rows) => rows.Select(r => r.Flight.Id);

    [Fact]
    public void A_set_holds_the_flights_its_conditions_mean()
    {
        var book = Book(120, 1, gaps: true);
        foreach (var (key, values) in Conditions)
            foreach (var value in values)
                foreach (var last in new int?[] { null, 20, 50 })
                    foreach (var type in key == "type" ? [null] : new[] { null, OddType })
                    {
                        // The last ones are cut from the type, and the rest is asked of these, however it is written.
                        List<(string, string)> written = [(key, value)];
                        if (last is { } l) written.Add(("last", $"{l}"));
                        if (type is not null) written.Add(("type", type));
                        var on = book.Where(r => (key == "type" ? value : type) is not { } asked || r.Aircraft == asked);
                        var meant = (last is { } n ? on.TakeLast(n) : on).Where(r => Meant(key, value, r) == true);
                        Assert.Equal((Write([.. written]), string.Join(" ", Ids(meant))), (Write([.. written]), string.Join(" ", Ids(Set(Write([.. written])).In(book, Rules)))));
                    }
        // A runway is one of an airport, and the last ones before a moment are cut from what was before it.
        var there = book.Where(r => Meant("to", "XEXB", r) == true && Meant("rwy", "24L", r) == true).ToList();
        Assert.NotEmpty(there);
        Assert.Equal(Ids(there), Ids(Set("rwy=24L;to=XEXB").In(book, Rules)));
        var at = FlightSet.Moment(book[70].Flight.At);
        var twins = book.Where(r => r.Aircraft == "XTWN").ToList();
        Assert.Equal(Ids(twins.Where(r => Meant("before", at, r) == true).TakeLast(20)), Ids(Set($"last=20;before={at};type=XTWN").In(book, Rules)));
        Assert.Equal(Ids(twins.Where(r => Meant("since", at, r) == true)), Ids(Set($"since={at};type=XTWN").In(book, Rules)));
        // Several at once, and it is written one way whatever the order was.
        var many = Write(("word", "good"), ("last", "50"), ("app", "stable"), ("type", "XTWN"));
        Assert.Equal(Ids(book.Where(r => r.Aircraft == "XTWN").TakeLast(50).Where(r => Meant("app", "stable", r) == true && Meant("word", "good", r) == true)), Ids(Set(many).In(book, Rules)));
        Assert.Equal("type=XTWN;last=50;app=stable;word=good", Set(many).Text);
    }

    private static List<JsonNode> Pages(IReadOnlyList<BookRow> book)
    {
        var now = book[^1].Flight.At.AddDays(1);
        // Picked between two flights, and at the very moment one began.
        var (between, began) = (book[book.Count / 2].Flight.At.AddMinutes(-5), book[book.Count / 3].Flight.At);
        CoachingRow[] goals = [new("goal", Band.Id!, between, null, Band.From, Band.To), new("goal", FocusGoals.Descent, began, null, null, null), new("goal", FocusGoals.Pushback, began, null, null, null)];
        var coaching = FocusGoals.View(book, book.Count, goals, now, TimeZoneInfo.Utc, ScoreDraft.Current, BookRow.CentrelineTold);
        var view = LogbookQueries.View(book, book.Count, 0, coaching, now, TimeZoneInfo.Utc, ScoreDraft.Current,
            beside: new(new(AirportDirectory.Empty, new()), new("XEXA", "XEXB", "XTWN"), [], null, new Dictionary<(string, string?), DateTimeOffset>()));
        List<object> sent = [view, .. view.Answers.Answers.Select(a => AnswerPages.Of(a, book, BookRow.CentrelineTold)),
            // Without a goal of the pilot's own it is counted on the type.
            new { named = FocusGoals.View(book, book.Count, [], now, TimeZoneInfo.Utc, ScoreDraft.Current, BookRow.CentrelineTold).Goals },
            .. Asked(book, book.Count > 100 ? 3 : 7).SelectMany(a => new object[] { new { asked = a.Page.Answer }, a.Page.Asked! })];
        return sent.Select(s => JsonNode.Parse(JsonSerializer.Serialize(s, Snapshot.Json))!).ToList();
    }

    /// <summary>Every question of every type in every range, by each of its splits.</summary>
    private static IEnumerable<(string Id, AnswerChoice Choice, AnswerPageView Page)> Asked(IReadOnlyList<BookRow> book, int splits = 7) =>
        from type in book.Select(r => r.Aircraft).OfType<string>().Distinct()
        from id in new[] { "landing", "runway", "stable", "descent" }
        from range in Split.Ranges
        from key in Split.Keys(id).Take(splits)
        let choice = new AnswerChoice(type, range, key)
        select (id, choice, Page(id, book, choice));

    private static AnswerPageView Page(string id, IReadOnlyList<BookRow> book, AnswerChoice choice) => AnswerPages.Of(
        Answers.One(id, book, 0, BookRow.CentrelineTold, new Dictionary<(string, string?), DateTimeOffset>(), choice)!, book, BookRow.CentrelineTold, choice);

    [Fact]
    public void Every_flight_of_a_range_is_in_one_group_or_told_apart_and_a_group_says_what_its_page_says()
    {
        for (var seed = 0; seed < 8; seed++)
        {
            var book = Book(90, 700 + seed, gaps: seed % 2 == 1);
            book[80] = book[80] with { Flight = book[80].Flight with { NotWorkedOut = true } };
            foreach (var (id, (type, range, by), page) in Asked(book))
            {
                var (asked, split, at) = (page.Asked!, page.Asked!.Split!, $"{seed} {id} {type} {range} {by}");
                var on = book.Where(r => r.Aircraft == type).ToList();
                if (range != Split.All) on = on.TakeLast(int.Parse(range!)).ToList();
                Assert.Equal((at, on.Count >= 10), (at, split.Groups is not null));
                if (split.Groups is not { } groups) continue;
                Assert.Equal((at, on.Count), (at, groups.Sum(g => g.Count) + split.CantTell + split.ToCome));
                // What is not known, looked up once more in the bare values.
                bool? Known(BookRow r) => by switch
                {
                    "to" => (r.To ?? r.LandedAt) is not null, "reg" => r.Flight.Registration is not null, "eve" => r.Flight.StartAt is not null,
                    _ => r.Flight.NotWorkedOut ? null : by == "app" ? r.Flight.Gates[0].Stable is not null
                        : r.Flight.Metrics.First(m => m.Key == by switch { "wind" => "landing.crosswind", "down" => "flight.topOfDescent", _ => "flight.airTime" }).Value is not null,
                };
                Assert.Equal((at, on.Count(r => Known(r) == false), on.Count(r => Known(r) is null)), (at, split.CantTell, split.ToCome));
                foreach (var group in groups.Where(g => g.Count > 0))
                {
                    var behind = FlightSetView.Of(Set(group.Sets!["count"]), book, Rules, 0);
                    Assert.Equal((at, group.Id, group.Count), (at, group.Id, behind.Count));
                    if (id switch { "landing" => behind.These!.G, "stable" => behind.These!.Stable, "descent" => behind.These!.Descent, _ => null } is { } same) Assert.Equal((at, same), (at, group.Middle));
                    Assert.Equal((at, group.Middle.Count), (at, group.Values.Count));
                    if (group.Values.Count < 8) Assert.Null(group.Middle.Value);
                }
            }
        }
    }

    [Fact]
    public void Risk_1_a_split_holds_values_and_counts_and_no_word_of_a_difference()
    {
        // Late starts are never stable and the others always are: as plain a difference as there can be.
        var book = Rows(24, d => Row(d, to: "XEX" + (char)('A' + (d < 21 ? d % 7 : 6)), stable: d % 3 != 0) is var r ? r with
        {
            Flight = r.Flight with { Metrics = [Told("landing.g", d % 3 == 0 ? 1.6 : 1.2), Told("flight.topOfDescent", d % 3 == 0 ? 104 : 100), Told("flight.topOfDescentPlan", 100)] },
        } : r);
        var by = Page("stable", book, new("XTWN", Split.All, "down"));
        Assert.Equal([("late", 8, 0d), ("notlate", 16, 16d)], by.Asked!.Split!.Groups!.Select(g => (g.Id!, g.Count, g.Middle.Value!.Value)));
        var field = Page("landing", book, new("XTWN", Split.All, "to"));
        // Those landed at most by name, the rest together: no set names these, so they have no way.
        Assert.Equal([("XEXG", 6, "type=XTWN;to=XEXG"), ("XEXA", 3, "type=XTWN;to=XEXA"), ("XEXB", 3, "type=XTWN;to=XEXB"), ("XEXC", 3, "type=XTWN;to=XEXC"), ("XEXD", 3, "type=XTWN;to=XEXD"), (null, 6, null)],
            field.Asked!.Split!.Groups!.Select(g => (g.Id, g.Count, g.Sets?["count"])));
        foreach (var page in new[] { by, field })
        {
            var split = JsonNode.Parse(JsonSerializer.Serialize(page.Asked!.Split, Snapshot.Json))!;
            Assert.Equal(["by", "cantTell", "groups", "toCome"], split.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal));
            Assert.All(split["groups"]!.AsArray(), g => Assert.Equal(["count", "id", "middle", "sets", "values"], g!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal)));
            Assert.All(split["groups"]!.AsArray(), g => Assert.Equal(["count", "of", "toGo", "value"], g!["middle"]!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal)));
        }
        StageSnapshotTests.Matches("insights-pages", "split-stable", JsonNode.Parse(JsonSerializer.Serialize(by, Snapshot.Json))!);
        StageSnapshotTests.Matches("insights-pages", "split-landing", JsonNode.Parse(JsonSerializer.Serialize(field, Snapshot.Json))!);
    }

    /// <summary>Every count that has a set, wherever it stands in what is sent.</summary>
    private static IEnumerable<(string Name, int Count, string Set)> Counts(JsonNode? node, string at)
    {
        if (node is JsonArray list) return list.SelectMany(n => Counts(n, at));
        if (node is not JsonObject body) return [];
        var here = (body["sets"] as JsonObject ?? []).Select(s => ($"{at} {s.Key}", s.Key.Split('.').Aggregate((JsonNode)body, (n, step) => n[step]!).GetValue<int>(), s.Value!.GetValue<string>()));
        return here.Concat(body.Where(p => p.Key != "sets").SelectMany(p => Counts(p.Value, p.Key)));
    }

    [Fact]
    public void Risk_1_every_count_with_a_set_is_the_count_of_its_flights()
    {
        HashSet<string> named = [];
        foreach (var (flights, seeds) in new[] { (1, 2), (4, 3), (25, 4), (60, 4), (300, 1) })
            for (var seed = 0; seed < 2 * seeds; seed++)
            {
                var gaps = seed % 2 == 1;
                var book = Book(flights, 100 * flights + seed, gaps);
                // An airport, a runway and a route always have the way to theirs, those that landed elsewhere among them.
                var airports = LogbookQueries.Airports(book);
                Assert.All(airports.Airports.Where(a => a.Visits > 0), a => Assert.Equal((a.Code, $"to={a.Code}"), (a.Code, a.Sets?["visits"])));
                Assert.All(airports.Airports.SelectMany(a => a.Runways?.Runways ?? []), r => Assert.NotNull(r.Sets?["landings"]));
                Assert.All(airports.Routes, r => Assert.NotNull(r.Sets?["flights"]));
                // So has the route flown most of a month and of a year, and that of the last flight.
                var chapters = Chapters.Of(book, 0);
                Assert.All(chapters.Months.Concat(chapters.Years.Select(y => y.Year)).Where(c => c.Route is not null), c => Assert.NotNull(c.Sets?["route.flights"]));
                if (Answers.One("route", book, 0, BookRow.CentrelineTold, new Dictionary<(string, string?), DateTimeOffset>()) is { State: Answers.Answered, Alone: false } route)
                    Assert.NotNull(route.Sets?["count"]);
                foreach (var (name, count, set) in Pages(book).SelectMany(s => Counts(s, "")))
                {
                    named.Add(name);
                    var conditions = set.Split(';').Select(c => c.Split('=')).Select(c => (Key: c[0], Value: Uri.UnescapeDataString(c[1]))).ToList();
                    // Counted once more, without a line of what counted them.
                    string[] first = ["type", "since", "before"];
                    var on = book.Where(r => conditions.Where(c => first.Contains(c.Key)).All(c => Meant(c.Key, c.Value, r) == true));
                    foreach (var last in conditions.Where(c => c.Key == "last")) on = on.TakeLast(int.Parse(last.Value));
                    var again = on.Count(r => conditions.Where(c => c.Key != "last").All(c => Meant(c.Key, c.Value, r) == true));
                    Assert.Equal((flights, seed, name, set, count), (flights, seed, name, set, again));
                    Assert.Equal((name, set, count), (name, set, FlightSetView.Of(Set(set), book, Rules, 0).Count));
                }
            }
        Assert.Equal(
        [
            "airframes flights", "airports runways.counted", "airports runways.of", "airports stable.judged", "airports stable.stable", "airports taxiOut.of", "airports visits",
            "answer count", "answer of", "answer values.early", "answer values.goneAround", "answer values.late", "answer values.notAt500", "answer values.stable", "answer values.times", "answer values.within",
            "answers count", "answers of", "answers values.early", "answers values.goneAround", "answers values.late", "answers values.notAt500", "answers values.stable", "answers values.times", "answers values.within",
            "asked count", "asked of", "asked values.early", "asked values.goneAround", "asked values.late", "asked values.notAt500", "asked values.stable", "asked values.within",
            "before been.landings", "before been.starts", "before stable.judged", "before stable.stable", "byHour flights", "byWeekday flights",
            "centreline first.count", "centreline second.count", "days flights", "descent first.count", "descent first.met", "descent second.count", "descent second.met",
            "goals misses.judged", "goals misses.missed", "groups count", "missed misses.judged", "missed misses.missed", "months flights", "months route.flights", "months stable.judged", "months stable.stable", "named misses.judged", "named misses.missed",
            "routes flights", "runways landings", "since before.judged", "since before.missed", "since since.judged", "since since.missed",
            "stable first.count", "stable first.met", "stable second.count", "stable second.met", "touchdown first.count", "touchdown second.count",
            "types flights", "types stable.judged", "types stable.stable", "year flights", "year route.flights", "year stable.judged", "year stable.stable", "you stable.judged", "you stable.stable",
        ], named.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Risk_1_a_count_whose_flights_no_set_can_name_has_none()
    {
        // The wind of the third is known and its place is not: the group counts one flight less than the set would show.
        BookRow Of(int day, double? off) => Row(day) with { Flight = Row(day).Flight with { Metrics = [Told("landing.crosswind", 12), Told("landing.centreline", off)] } };
        var book = Rows(20, d => Of(d, d == 3 ? null : 10));
        var ways = new SetWays(book, Rules);
        Assert.Equal((19, null), Together.CrosswindAndCentreline(book, "XTWN", _ => true, ways) is var pair ? (pair.First.Count, pair.Sets) : default);
        Assert.Equal("type=XTWN;wind=2", Together.CrosswindAndCentreline(book.Where(r => r.Flight.Id != "f3").ToList(), "XTWN", _ => true, new(book.Where(r => r.Flight.Id != "f3").ToList(), Rules)).Sets!["first.count"]);
        // As many flights, and not the same ones.
        Assert.Null(ways.To(book.Take(20 - 1).Append(Of(77, 10)), ("type", "XTWN")));
        // A book that is not read to its end, a count of nothing, and a value nobody knows.
        Assert.Null(new SetWays(book.Select(r => r with { Unread = 3 }).ToList(), Rules).To(book, ("type", "XTWN")));
        Assert.Null(ways.To([], ("type", "XTRI")));
        Assert.Null(ways.To(book, ("type", null)));
        Assert.Null(ways.To(book, ("type", new string('x', 401))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("type=XTWN;")]
    [InlineData(";type=XTWN")]
    [InlineData("type")]
    [InlineData("type=")]
    [InlineData("type=XTWN;type=XTWN")]
    [InlineData("type=XTWN;wind=1;wind=2")]
    [InlineData("type=XTWN;flaps=1")]
    [InlineData("Type=XTWN")]
    [InlineData("type=XTWN&last=20")]
    [InlineData("type=XTWN last=20")]
    [InlineData("type=a=b")]
    [InlineData("type=<b>")]
    [InlineData("type=100%")]
    [InlineData("type=XTWN\n")]
    [InlineData("last=10")]
    [InlineData("last=020")]
    [InlineData("last=-20")]
    [InlineData("from=XEXA%27--")]
    [InlineData("route=XEXB-XEXA")]
    [InlineData("route=XEXA-XEXA")]
    [InlineData("route=XEXA")]
    [InlineData("route=XEXA-XEXB-XEXC")]
    [InlineData("rwy=24L")]
    [InlineData("to=XEXA;rwy=37")]
    [InlineData("to=XEXA;rwy=6")]
    [InlineData("to=XEXA;rwy=24l")]
    [InlineData("since=0")]
    [InlineData("since=2026-12-24")]
    [InlineData("before=99999999999999999999")]
    [InlineData("before=01766600000000")]
    [InlineData("year=26")]
    [InlineData("year=0000")]
    [InlineData("month=2026-13")]
    [InlineData("month=2026-1")]
    [InlineData("day=2026-02-30")]
    [InlineData("wd=7")]
    [InlineData("hour=24")]
    [InlineData("hour=%D9%A1")]
    [InlineData("eve=2")]
    [InlineData("len=")]
    [InlineData("wind=3")]
    [InlineData("down=later")]
    [InlineData("app=Stable")]
    [InlineData("word=softest")]
    [InlineData("missed=flaps")]
    public void Risk_2_a_set_that_is_not_known_to_its_last_part_is_none(string? written) => Assert.Null(FlightSet.Read(written));

    [Fact]
    public void Risk_2_a_type_and_a_registration_come_back_whole_and_a_set_has_an_end()
    {
        var book = Book(60, 5, gaps: false);
        var set = Write(("type", OddType), ("reg", OddRegistration));
        Assert.Equal(Ids(book.Where(r => r.Aircraft == OddType && r.Flight.Registration == OddRegistration)), Ids(Set(set).In(book, Rules)));
        Assert.Equal(set, Set(set).Text);
        Assert.False(Set(set).NamesAnUnknown(book));
        Assert.True(Set(Write(("type", "XTWN"), ("reg", "X-NONE"))).NamesAnUnknown(book));
        Assert.True(Set("type=XNOT;last=20").NamesAnUnknown(book));
        Assert.NotNull(FlightSet.Read("type=" + new string('x', 395)));
        Assert.Null(FlightSet.Read("type=" + new string('x', 396)));
    }

    [Fact]
    public void Risk_4_a_flight_whose_value_is_not_known_is_in_no_group_and_is_counted_apart()
    {
        var whole = Book(40, 6, gaps: false);
        List<BookRow> book = [.. whole];
        // Each value missing once.
        foreach (var key in whole[0].Flight.Metrics.Select(m => m.Key).Where(k => !k.EndsWith("Plan")))
            book.Add(whole[0] with { Flight = whole[0].Flight with { Id = key, Metrics = whole[0].Flight.Metrics.Select(m => m.Key == key ? Told(key, null) : m).ToList() } });
        book.Add(whole[0] with { Flight = whole[0].Flight with { Id = "gates", Gates = [] } });
        book.Add(whole[0] with { Flight = whole[0].Flight with { Id = "start", StartAt = null } });
        book.Add(whole[0] with { Aircraft = null, Flight = whole[0].Flight with { Id = "type" } });
        book.Add(whole[0] with { SceneryBeside = true, Flight = whole[0].Flight with { Id = "beside" } });

        foreach (var (key, groups, untold) in new (string, string[], string[])[]
        {
            ("type", ["XTWN", OddType], ["type"]), ("eve", ["0", "1"], ["start"]), ("wd", ["0", "1", "2", "3", "4", "5", "6"], ["start"]), ("len", ["0", "1"], ["flight.airTime"]),
            ("wind", ["0", "1", "2"], ["landing.crosswind"]), ("down", ["on", "late", "early"], ["flight.topOfDescent"]), ("down", ["off", "on"], ["flight.topOfDescent"]),
            ("down", ["late", "notlate"], ["flight.topOfDescent"]), ("app", ["stable", "un"], ["gates"]), ("word", ["soft", "good", "firm", "hard"], ["landing.g"]),
        })
        {
            var parts = groups.Select(g => Set(Write((key, g))).Part(book, Rules)).ToList();
            Assert.All(parts, p => Assert.Equal((key, string.Join(" ", untold)), (key, string.Join(" ", Ids(p.CantTell)))));
            Assert.All(parts, p => Assert.Empty(p.ToCome));
            Assert.Equal(Ids(book).Except(untold).Order(), parts.SelectMany(p => Ids(p.Met)).Order());
        }
        // A runway of an airport, and a route with one end that can't be told.
        var field = whole[0].To!;
        var ends = new[] { "24L", "06", "36R" }.Select(e => Set($"to={field};rwy={e}").Part(book, Rules)).ToList();
        Assert.All(ends, p => Assert.Equal(["landing.runway"], Ids(p.CantTell)));
        Assert.Equal(book.Count(r => r.End == field) - 1, ends.Sum(p => p.Met.Count));
        List<BookRow> noStart = [.. new[] { "XEXA", "XEXB", "XEXC" }.Select(to => Row(1, null, to))];
        Assert.Equal((0, 2), Set("route=XEXA-XEXB").Part(noStart, Rules) is var way ? (way.Met.Count, way.CantTell.Count) : default);
        // Neither missed nor met.
        foreach (var (goal, untold) in new[] { ("stable", new[] { "gates" }), ("touchdown", ["landing.g"]), ("rate", ["landing.rate"]), ("descent", ["flight.topOfDescent"]),
            ("pushback", ["start"]), ("threshold", ["landing.point"]), ("centreline", ["landing.centreline", "beside"]) })
            Assert.Equal((goal, string.Join(" ", untold)), (goal, string.Join(" ", Ids(Set("missed=" + goal).Part(book, Rules).CantTell))));

        // One that is still being worked out is named, and is not among those that can't be told.
        var waits = book.Select(r => r.Flight.Id == "f7" ? r with { Flight = r.Flight with { NotWorkedOut = true } } : r).ToList();
        var view = FlightSetView.Of(Set("wind=0"), waits, Rules, 0);
        Assert.Equal(["f7"], view.ToCome);
        Assert.Equal(1, view.CantTell);
        Assert.DoesNotContain("f7", view.Ids);
        // What does not rest on it is told of it all the same.
        Assert.Empty(FlightSetView.Of(Set("eve=1"), waits, Rules, 0).ToCome);
        // Half a book is no book: the last 20 may be others.
        var half = FlightSetView.Of(Set("last=20"), book, Rules, 9);
        Assert.Equal((null, 0, 9), (half.Count, half.Ids.Count, half.Unread));
    }

    [Fact]
    public void What_stands_beside_a_set_is_of_the_same_type_and_from_8_flights_on()
    {
        // The newest eight are late, unstable and firm; before them twelve on time, and before those five of the same type and five of another.
        BookRow Of(int d)
        {
            var late = d >= 22;
            var row = Row(d, type: d < 5 ? "XTRI" : "XTWN", stable: !late);
            return row with { Flight = row.Flight with { Metrics = [Told("landing.g", late ? 1.6 : 1.2), Told("flight.topOfDescent", late ? 104 : 101), Told("flight.topOfDescentPlan", 100)] } };
        }
        var book = Rows(30, Of);
        FlightSetView View(string set, IReadOnlyList<BookRow>? of = null) => FlightSetView.Of(Set(set), of ?? book, Rules, 0);

        var late = View("type=XTWN;last=20;down=late");
        Assert.Equal((8, "f29", "f22", "XTWN"), (late.Count, late.Ids[0], late.Ids[^1], late.Type));
        Assert.Equal(new SetSide(8, new(1.6, 8, 8, 0), new(0, 8, 8, 0), new(4, 8, 8, 0)), late.These);
        // The others are of the same twenty: the five before them are not in it.
        Assert.Equal(new SetSide(12, new(1.2, 12, 12, 0), new(12, 12, 12, 0), new(1, 12, 12, 0)), late.Others);
        // For the last twenty alone they are the older ones, and five say nothing.
        Assert.Equal(new SetSide(5, new(null, 5, 5, 0), new(null, 5, 5, 0), new(null, 5, 5, 0)), View("type=XTWN;last=20").Others);
        Assert.Null(View("type=XTWN;down=late", book.SkipLast(1).ToList()).These!.G.Value);
        // Two types are never in one middle, also when no type was asked for.
        Assert.Equal((null, null, null, 30), View("month=2026-03") is var mixed ? (mixed.Type, mixed.These, mixed.Others, mixed.Count) : default);
        Assert.Equal((0, null, null), View("to=XEXD") is var none ? (none.Count, none.Type, none.These) : default);
        // One value is still to come: no middle is told without it.
        var waits = View("type=XTWN;last=20;down=late", book.Select(r => r.Flight.Id == "f25" ? r with { Flight = r.Flight with { Metrics = r.Flight.Metrics.Where(m => m.Key != "landing.g").Append(Told("landing.rate", 1) with { Method = "metrics 0" }).ToList() } } : r).ToList());
        Assert.Equal((null, 1), (waits.These!.G.Value, waits.These.G.ToGo));

        // As the page gets them.
        StageSnapshotTests.Matches("insights-pages", "set-late", JsonNode.Parse(JsonSerializer.Serialize(late, Snapshot.Json))!);
        StageSnapshotTests.Matches("insights-pages", "set-mixed", JsonNode.Parse(JsonSerializer.Serialize(View("last=20;from=XEXA"), Snapshot.Json))!);
    }
}
