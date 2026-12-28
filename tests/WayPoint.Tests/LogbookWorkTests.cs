using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Old flights are worked out again beside everything else, and until then nothing is said from half a book.</summary>
public sealed class LogbookWorkTests : IDisposable
{
    private const string Old = "metrics 1";
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static FlightSession Session(IFlightStore store, SimSourceKind source = SimSourceKind.Real) =>
        new(new FlightRecorder(store), new StageRules(), new SessionRules(), source, setup: () => Plans.Setup, plugins: SimBriefPlugged.Quiet);

    private static InsightsView View(FlightSession session) => session.Insights(At(3000), TimeZoneInfo.Utc).View!;

    /// <summary>A flight a day, f0 the newest, with rows of the method before this one's: each rate is 999 ft/min, which this method never says.</summary>
    private static void Flights(IFlightStore store, int count, string source = "real")
    {
        for (var day = count - 1; day >= 0; day--)
        {
            DebriefSessionTests.Store(store, "f" + day, day, source: source);
            store.SaveMetrics("f" + day, Rows(Old));
        }
    }

    /// <summary>Every key 1.0.15 kept, in their order in the file.</summary>
    private static Metric[] Rows(string method) => MetricMethods.All[0].Keys.Order(StringComparer.Ordinal).Select(k => k switch
    {
        "landing.rate" => new Metric(k, 999, "ft/min", Confidence.Measured, null, method, "track"),
        "landing.g" => new Metric(k, 1.9, "g", Confidence.Measured, null, method, "track"),
        _ => new Metric(k, null, null, Confidence.CantTell, Reasons.NotRecorded, method, "track"),
    }).ToArray();
    private static Metric[] Kept(IFlightStore store, string id) => store.LoadMetrics(id).OrderBy(m => m.Key, StringComparer.Ordinal).ToArray();

    /// <summary>One step of the background.</summary>
    private static bool Step(FlightSession session)
    {
        while (session.FillBook(10).More) { }
        while (true)
        {
            var (turn, work) = session.NextBookWork();
            if (turn is BookTurn.Done or BookTurn.Later) return false;
            if (work is null) continue;
            if (!session.ReadAll(work)) continue;
            session.BookWorked(work, work.WorkOut());
            return true;
        }
    }

    private void Sql(string sql)
    {
        using var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>Counts what is read, and fails the tracks it is told to.</summary>
    private sealed class Counting(IFlightStore inner, params string[] broken) : Wrapped(inner)
    {
        public readonly List<string> Tracks = [];
        public int Lists;
        public StoreException Fault = new("store-unreadable", "damaged");
        public override IReadOnlyList<EarlierFlight> LoadCompleted(string source) { Lists++; return base.LoadCompleted(source); }
        public override IReadOnlyList<TrackRow> LoadTrack(string id)
        {
            Tracks.Add(id);
            return broken.Contains(id) ? throw Fault : base.LoadTrack(id);
        }
    }

    [Fact]
    public void Risk_1_with_a_flight_open_the_book_takes_no_step_and_goes_on_after_it()
    {
        using var store = QuickStore.Open(_folder.Db);
        Flights(store, 3);
        var counting = new Counting(store);
        var session = Session(counting);
        Assert.True(Step(session));
        Assert.Equal(BookTurn.Work, session.BookNext);
        var (_, begun) = session.NextBookWork();
        Assert.True(session.ReadAll(begun!));
        var tracks = counting.Tracks.Count;

        Assert.Equal(CommandResult.Ok, session.Start(Plans.Start(Tools.SimBriefOffline), At(4000)));

        Assert.Equal((BookTurn.Later, null), session.NextBookWork());
        Assert.Equal(BookTurn.Later, session.BookNext);
        // The one that was being worked out when the flight opened is not written either.
        session.BookWorked(begun!, begun!.WorkOut());
        session.BookFailed(begun, "no");
        Assert.Equal(BookTurn.Later, session.ReadTrackOf(begun));
        Assert.Equal(Old, store.LoadMetrics("f1")[0].Method);
        Assert.Equal(tracks, counting.Tracks.Count);
        // The page says how many are to come, also then.
        Assert.Equal((2, 0), (View(session).Waiting, View(session).Unread));

        Assert.Equal(CommandResult.Ok, session.Cancel(session.PressedTicket().FlightId, At(4001)));
        Assert.Equal(["f1", "f2"], session.WorkOutBook());
        Assert.Equal(0, View(session).Waiting);
    }

    [Fact]
    public void Risk_2_a_program_ended_after_any_of_20_steps_leaves_each_flight_with_its_old_or_its_new_rows()
    {
        const int flights = 20;
        string[] track;
        using (var store = QuickStore.Open(_folder.Db))
        {
            Flights(store, flights);
            track = Track(store);
        }
        for (var step = 0; step <= flights; step++)
        {
            // Each step is a program of its own: it goes on where the one before ended.
            using var store = QuickStore.Open(_folder.Db);
            for (var day = 0; day < flights; day++)
            {
                var rows = Kept(store, "f" + day);
                // The newest flight goes first.
                Assert.Equal(day < step ? FlightMetrics.Method : Old, Assert.Single(rows.Select(r => r.Method).Distinct()));
                if (day >= step) Assert.Equal(Rows(Old), rows);
                // Every key is in the list of what the methods have, or the readers of it would not wait for it.
                else Assert.Equal(MetricMethods.All.SelectMany(m => m.Keys).Distinct().Order(StringComparer.Ordinal), rows.Select(r => r.Key));
                if (day < step) Assert.DoesNotContain(rows, r => r.Value == 999);
            }
            Assert.Equal(step < flights, Step(Session(store)));
        }
        using var after = QuickStore.Open(_folder.Db);
        Assert.Equal(track, Track(after));

        static string[] Track(IFlightStore store) => Enumerable.Range(0, flights).Select(i => JsonSerializer.Serialize(store.LoadTrack("f" + i))).ToArray();
    }

    [Fact]
    public void Risk_2_rows_that_can_be_written_only_in_part_leave_the_old_ones()
    {
        using var store = QuickStore.Open(_folder.Db);
        Flights(store, 1);
        Sql($"CREATE TRIGGER part BEFORE INSERT ON metrics WHEN NEW.key = 'landing.g' AND NEW.method <> '{Old}' BEGIN SELECT RAISE(ABORT, 'no'); END");
        var session = Session(store);
        session.WorkOutBook();
        Assert.Equal(Rows(Old), Kept(store, "f0"));
        // What was worked out holds for this run, and the next one does it again.
        Assert.Equal(0, View(session).Waiting);
        Sql("DROP TRIGGER part");
        Assert.Equal(["f0"], Session(store).WorkOutBook());
        Assert.Equal(FlightMetrics.Method, store.LoadMetrics("f0")[0].Method);
    }

    [Fact]
    public void Risk_3_the_file_grows_by_less_than_5_KB_a_flight()
    {
        const int flights = 20;
        // With names as long as the program gives them, and the rows of the version before: without what came with this method.
        string[] since = [MetricKeys.LandingSpeed, MetricKeys.LandingRunway, MetricKeys.LandingHeadwind, MetricKeys.LandingExact, MetricKeys.DescentLevel,
            MetricKeys.ToldStorm, MetricKeys.MetStorm, MetricKeys.ToldRough, MetricKeys.MetRough, MetricKeys.WindPassed, MetricKeys.LandingSunHeight, MetricKeys.GateAltimeter];
        using (var store = QuickStore.Open(_folder.Db))
        {
            var ids = Enumerable.Range(0, flights).Select(_ => Guid.NewGuid().ToString()).ToList();
            for (var day = 0; day < flights; day++) DebriefSessionTests.Store(store, ids[day], day);
            Session(store).WorkOutBook();
            foreach (var id in ids) store.SaveMetrics(id, store.LoadMetrics(id).Where(m => !since.Contains(m.Key)).Select(m => m with { Method = Old }).ToList());
        }
        Sql("VACUUM");
        var before = new FileInfo(_folder.Db).Length;
        using (var store = QuickStore.Open(_folder.Db)) Assert.Equal(flights, Session(store).WorkOutBook().Count);
        var grown = (new FileInfo(_folder.Db).Length - before) / flights;
        Assert.InRange(grown, 1, 5 * 1024);
    }

    [Theory]
    [InlineData("store-unreadable", 0)]
    [InlineData("store-unavailable", 11)]
    public void Risk_4_a_flight_that_fails_is_marked_and_not_read_again_before_the_next_method(string code, int error)
    {
        using var store = QuickStore.Open(_folder.Db);
        Flights(store, 6);
        Counting Failing() => new(store, "f1") { Fault = new(code, "damaged", new SqliteException("damaged", error)) };
        var first = Failing();
        var session = Session(first);
        Assert.Equal(["f0", "f2", "f3", "f4", "f5"], session.WorkOutBook());
        session.WorkOutBook();
        Assert.Single(first.Tracks, "f1");

        var again = Failing();
        var next = Session(again);
        Assert.Empty(next.WorkOutBook());
        var view = View(next);
        Assert.DoesNotContain("f1", again.Tracks);
        // What it had by the method before still stands, and nothing waits for what is new.
        Assert.Equal((6, 0, 0), (view.Flights, view.Unreadable, view.Waiting));
        Assert.Equal(999, view.Logbook.Single(r => r.Id == "f1").Rate);
        Assert.NotNull(view.Types[0].Rate.Value);
        Assert.Equal((6, 6), (view.Types[0].Rate.Counted, view.Types[0].Rate.Of));
        // Its old rows are still in the file, beside the mark.
        Assert.Equal(Rows(Old), Kept(store, "f1").Where(m => m.Key != MetricKeys.Failed));
        Assert.Contains(store.LoadMetrics("f1"), m => m.Key == MetricKeys.Failed && m.Method == FlightMetrics.Method);

        // A method after the one that failed tries it once more.
        Sql($"UPDATE metrics SET method = '{Old}' WHERE flight_id = 'f1'");
        Assert.Equal(["f1"], Session(store).WorkOutBook());
        Assert.DoesNotContain(store.LoadMetrics("f1"), m => m.Key == MetricKeys.Failed);
    }

    [Fact]
    public void Risk_4_a_fault_in_the_working_out_is_marked_and_a_locked_file_is_not()
    {
        using var store = QuickStore.Open(_folder.Db);
        Flights(store, 2);
        var session = Session(store);
        while (session.FillBook(10).More) { }
        session.BookFailed(session.NextBookWork().Work!, "ArgumentException");
        Assert.Equal(["f1"], session.WorkOutBook());
        Assert.Empty(Session(store).WorkOutBook());

        store.SaveMetrics("f1", Rows(Old));
        var locked = Session(new Counting(store, "f1") { Fault = new("store-unavailable", "locked", new SqliteException("locked", 5)) });
        while (locked.FillBook(10).More) { }
        Assert.Equal(BookTurn.Later, locked.ReadTrackOf(locked.NextBookWork().Work!));
        Assert.Equal(Rows(Old), Kept(store, "f1"));
        Assert.Equal(["f1"], Session(store).WorkOutBook());
    }

    /// <summary>A page of one flight's events is damaged after the flight was read.</summary>
    private sealed class DamagedLater(IFlightStore inner, string flight) : Wrapped(inner)
    {
        public bool Damaged;
        public override IReadOnlyList<EventRow> LoadEvents(string id) =>
            Damaged && id == flight ? throw new StoreException("store-unavailable", "damaged", new SqliteException("damaged", 11)) : base.LoadEvents(id);
    }

    [Fact]
    public void A_flight_that_can_no_longer_be_read_gives_the_next_one_its_turn()
    {
        using var store = QuickStore.Open(_folder.Db);
        Flights(store, 3);
        var damaged = new DamagedLater(store, "f0");
        var session = Session(damaged);
        while (session.FillBook(10).More) { }
        damaged.Damaged = true;
        Assert.Equal(BookTurn.Again, session.NextBookWork().Turn);
        Assert.Equal("f1", session.NextBookWork().Work!.FlightId);
        Assert.Equal(["f1", "f2"], session.WorkOutBook());
        Assert.Equal((3, 1, 0), (View(session).Flights + View(session).Unreadable, View(session).Unreadable, View(session).Waiting));
    }

    [Fact]
    public void What_1_0_15_had_is_told_at_once_and_what_is_new_waits_for_every_flight()
    {
        using var store = QuickStore.Open(_folder.Db);
        Flights(store, 12);
        var session = Session(store);
        View(session);
        Assert.Equal(CommandResult.Ok, session.SaveGoals([new("stable"), new("threshold")], "", At(2000), TimeZoneInfo.Utc).Result);
        for (var left = 12; left >= 0; left--)
        {
            var view = View(session);
            Assert.Equal((12, left, 0, 0), (view.Flights, view.Waiting, view.WithoutValues, view.Unread));
            Assert.Equal(left, view.Logbook.Count(r => r.Rate == 999));
            Assert.NotNull(view.Types.Single().Rate.Value);
            Assert.Equal((12, 12), (view.Types.Single().Rate.Counted, view.Types.Single().Rates.Count));
            Assert.NotNull(view.You.Rate.Last10.Value);
            Assert.NotNull(view.Home.Run);
            Assert.NotNull(view.You.Next!.Streak);
            Assert.Contains(view.You.Trend.Points, p => p.Median is not null);
            Assert.Equal([false, left > 0], view.Coaching.Goals.Select(g => g.Waits));
            Assert.Equal(left > 0, Step(session));
        }
    }

    [Fact]
    public void While_flights_have_no_value_at_all_nothing_is_said_from_the_others()
    {
        using var store = QuickStore.Open(_folder.Db);
        Flights(store, 12);
        // One of a method nobody knows here is as one without a row.
        for (var i = 1; i < 12; i++) store.SaveMetrics("f" + i, i % 2 == 0 ? [] : Rows("metrics 0"));
        var session = Session(store);
        for (var left = 11; left > 0; left--)
        {
            while (session.FillBook(10).More) { }
            var view = View(session);
            Assert.Equal((12, left + 1, left, 0), (view.Flights, view.Waiting, view.WithoutValues, view.Unread));
            Assert.Null(view.Types.Single().Rate.Value);
            Assert.Empty(view.Types.Single().Rates);
            Assert.Null(view.Types.Single().G.Value);
            Assert.Equal((null, null), (view.You.Rate.RangeFrom, view.You.Rate.First10));
            Assert.Null(view.Home.Run);
            Assert.Null(view.You.Next!.Streak);
            Assert.DoesNotContain(view.You.Milestones, m => m.Kind is "bandStreak" or "stableStreak" or "bestScore");
            Assert.DoesNotContain(view.You.Trend.Points, p => p.Median is not null);
            Assert.All(view.Airports.Airports, a => Assert.Null(a.Rate.Value));
            Assert.All(view.Coaching.Goals, g => Assert.True(g.Waits && g.Last.Count == 0));
            Assert.Empty(view.Coaching.Goals.Where(g => !g.Chosen));
            // The last ten are whole before the book is.
            Assert.Equal(left <= 2, view.You.Rate.Last10.Value is not null);
            // The debrief tells no run while an earlier flight waits.
            Assert.DoesNotContain(session.Debrief("f0", At(3000)).Debrief!.Notes, n => n.Count is not null);
            Assert.True(Step(session));
        }
        var done = View(session);
        // Those without a value went first: the newest still has its old one.
        Assert.Equal((1, 0, 999, 12), (done.Waiting, done.WithoutValues, done.Logbook[0].Rate, done.Types.Single().Rate.Counted));
        Assert.NotNull(done.Types.Single().Rate.Value);
        Assert.NotNull(done.Home.Run);
    }

    [Fact]
    public void A_look_reads_the_newest_flights_and_says_how_many_are_still_to_be_read()
    {
        using var store = QuickStore.Open(_folder.Db);
        Flights(store, 25);
        var counting = new Counting(store);
        var session = Session(counting);

        var view = View(session);

        Assert.Equal((25, 25, 5, 0), (view.Flights, view.Waiting, view.Unread, view.Unreadable));
        Assert.Equal(Enumerable.Range(0, 20).Select(i => "f" + i), view.Logbook.Select(r => r.Id));
        // Nothing is added up over a part of the book.
        Assert.Empty(view.Types);
        Assert.Empty(view.You.Calendar.Days);
        Assert.Equal(0, view.You.BlockMinutes.Of);
        Assert.Equal(5, view.Coaching.Waiting);
        Assert.True(view.Coaching.Open);
        Assert.DoesNotContain(counting.Tracks, t => t != "f0");

        // A goal is saved on such a book: only what it can open at is read.
        Assert.Equal(CommandResult.Ok, Session(store).SaveGoals([new("stable")], "", At(4000), TimeZoneInfo.Utc).Result);
        Assert.Single(store.LoadCoaching());
    }

    [Fact]
    public void The_list_of_flights_is_read_once_for_the_whole_book_and_again_after_a_flight()
    {
        using var store = QuickStore.Open(_folder.Db);
        Flights(store, 30);
        var counting = new Counting(store);
        var session = Session(counting);
        var turns = 1;
        while (session.FillBook(5).More) turns++;
        Assert.Equal((6, 1), (turns, counting.Lists));
        Assert.Empty(counting.Tracks);
        Assert.Equal(BookTurn.Work, session.BookNext);
    }

    [Fact]
    public async Task The_program_works_the_book_out_by_itself_and_goes_on_where_it_was()
    {
        const int flights = 8;
        using (var store = QuickStore.Open(_folder.Db)) Flights(store, flights, "replay");
        int Left()
        {
            using var file = FlightStore.Open(_folder.Db);
            return Enumerable.Range(0, flights).Count(i => file.LoadMetrics("f" + i)[0].Method == Old);
        }
        async Task Until(Func<bool> done)
        {
            for (var until = DateTime.UtcNow.AddSeconds(30); !done(); await Task.Delay(20)) Assert.True(DateTime.UtcNow < until);
        }
        // No page has asked.
        await using (var host = await Host.Start(new QuietSource(), "none", store: _ => FlightStore.Open(_folder.Db)))
        {
            _ = host.Worker.ReadAheadAsync();
            await Until(() => Left() < flights);
        }
        var left = Left();
        Assert.InRange(left, 0, flights - 1);
        await Task.Delay(300);
        // Nothing is done once the program has closed.
        Assert.Equal(left, Left());
        await using (var host = await Host.Start(new QuietSource(), "none", store: _ => FlightStore.Open(_folder.Db)))
        {
            // A page that asks starts it too.
            var view = await host.Http.GetFromJsonAsync<JsonElement>("/api/insights");
            Assert.InRange(view.GetProperty("waiting").GetInt32(), 0, left);
            await Until(() => Left() == 0);
        }
    }

    private sealed class Slow(IFlightStore inner) : Wrapped(inner)
    {
        public int Loads;
        public override StoredFlight? Load(string id) { Interlocked.Increment(ref Loads); Thread.Sleep(30); return base.Load(id); }
    }

    [Fact]
    public async Task A_press_on_a_goal_and_a_page_wait_for_no_book()
    {
        using (var store = QuickStore.Open(_folder.Db)) Flights(store, 100, "replay");
        Slow slow = null!;
        await using var host = await Host.Start(new QuietSource(), "none", store: _ => slow = new Slow(FlightStore.Open(_folder.Db)));
        using var saved = await host.Http.PostAsJsonAsync("/api/insights/goals", new { goals = new[] { new { id = "stable" } }, version = "" });
        Assert.True(saved.IsSuccessStatusCode);
        // The flights the goals open at, and no more.
        Assert.InRange(slow.Loads, 1, 25);
        var view = await host.Http.GetFromJsonAsync<JsonElement>("/api/insights");
        Assert.InRange(view.GetProperty("unread").GetInt32(), 1, 80);
    }
}

/// <summary>What is said over many flights waits for the ones that are still to come.</summary>
public sealed class HalfABookTests
{
    private static BookRow Flight(int day, double g = 1.3, bool late = false, bool stable = true, string type = "XTWN")
    {
        var row = Books.Row(day, stable: stable, type: type);
        return row with
        {
            Flight = row.Flight with
            {
                Metrics = [Books.Told("landing.rate", 150), Books.Told("landing.g", g), Books.Told("flight.topOfDescent", late ? 95 : 90), Books.Told("flight.topOfDescentPlan", 90)],
            },
        };
    }

    private static BookRow Waiting(BookRow row, string how) => row with
    {
        Unread = how == "unread" ? 1 : 0,
        Flight = how switch
        {
            "old" => row.Flight with { Metrics = row.Flight.Metrics.Select(m => m with { Method = "metrics 0" }).ToList() },
            // As 1.0.15 kept it: with all its keys, and none that came later.
            "kept" => row.Flight with
            {
                Metrics = MetricMethods.All[0].Keys.Select(k => (row.Flight.Metrics.FirstOrDefault(m => m.Key == k)
                    ?? new(k, null, null, Confidence.CantTell, Reasons.NotRecorded, "", "track")) with { Method = "metrics 1" }).ToList(),
            },
            _ => row.Flight,
        },
    };

    /// <summary>As a book holds it: how many are unread is on every row.</summary>
    private static List<BookRow> With(IReadOnlyList<BookRow> rows, int at, string how) =>
        rows.Select((r, i) => how == "unread" || i == at ? Waiting(r, how) : r).ToList();

    public static TheoryData<string> Hows => ["old", "unread"];

    [Theory, MemberData(nameof(Hows))]
    public void No_usual_comes_from_half_a_book(string how)
    {
        var rows = Books.Rows(16, i => Flight(i, 1.3 + i % 10 * 0.01));
        Assert.True(Usual.Of(rows, _ => true)[^1] is { Ready: true, Waits: false });
        var last = Usual.Of(With(rows, 10, how), _ => true)[^1];
        Assert.Equal((how != "unread", true, null), (last.Ready, last.Waits, last.StoodOut));
        Assert.Null(last.Measures.Single(m => m.Id == Usual.Touchdown).Usual);
        // What 1.0.15 kept is enough for the G, and not for the place: which one stood out is said once both are there.
        var kept = Usual.Of(With(rows, 10, "kept"), _ => true)[^1];
        Assert.Equal((true, null), (kept.Waits, kept.StoodOut));
        Assert.NotNull(kept.Measures.Single(m => m.Id == Usual.Touchdown).Usual);
        // Twenty newer ones with a value, and it has no part in what is usual any more.
        var newer = Books.Rows(40, i => Flight(i, 1.3 + i % 10 * 0.01));
        Assert.NotNull(Usual.Of(With(newer, 10, how), _ => true)[^1].Measures.Single(m => m.Id == Usual.Touchdown).Usual);
        // One on another type has no part in it.
        if (how != "unread")
            Assert.NotNull(Usual.Of(With([.. rows, Flight(16, type: "XQAD"), Flight(17)], 16, how), _ => true)[^1].Measures.Single(m => m.Id == Usual.Touchdown).Usual);
    }

    [Theory, MemberData(nameof(Hows))]
    public void No_link_and_no_pair_comes_from_half_a_book(string how)
    {
        var rows = Books.Rows(40, i => Flight(i, late: i % 2 == 0, stable: i % 2 == 1));
        Assert.NotNull(Together.DescentLink(rows));
        Assert.True(Together.DescentAndStable(rows, "XTWN").Enough);
        var half = With(rows, 3, how);
        Assert.Null(Together.DescentLink(half));
        Assert.NotNull(Together.DescentLink(With(rows, 3, "kept")));
        Assert.True(Together.CrosswindAndCentreline(With(rows, 3, "kept"), "XTWN", _ => true).Waits);
        var pair = Together.DescentAndStable(half, "XTWN");
        Assert.True(pair is { Waits: true, Enough: false, First.Met: null, Second.Met: null });
    }

    [Theory, MemberData(nameof(Hows))]
    public void No_change_comes_from_half_a_book(string how)
    {
        var rows = Books.Rows(60, i => Flight(i, i < 40 ? 1.3 + i % 5 * 0.01 : 1.6));
        Assert.NotNull(Changed.Of(rows, Usual.Touchdown, "XTWN", _ => true));
        Assert.Null(Changed.Of(With(rows, 5, how), Usual.Touchdown, "XTWN", _ => true));
        Assert.NotNull(Changed.Of(With(rows, 5, "kept"), Usual.Touchdown, "XTWN", _ => true));
    }

    [Theory, MemberData(nameof(Hows))]
    public void No_goal_is_named_and_none_is_counted_from_half_a_book(string how)
    {
        var rows = Books.Rows(20, i => Flight(i, stable: i % 2 == 1));
        Assert.NotNull(FocusGoals.Suggest(rows, _ => true));
        var half = With(rows, 18, how);
        Assert.Null(FocusGoals.Suggest(half, _ => true));
        var since = FocusGoals.Since(new("stable"), Books.Day0.AddDays(10), half, _ => true);
        Assert.True(since is { Waits: true, Enough: false });
        Assert.Equal([false, true], new[] { "stable", "threshold" }.Select(id => FocusGoals.Since(new(id), Books.Day0.AddDays(10), With(rows, 18, "kept"), _ => true).Waits));
        Assert.Equal("Some of these flights are still being worked out. Until then nothing is counted.", FocusGoals.Say(since));
        CoachingRow[] chosen = [new("goal", "stable", Books.Day0, null, null, null)];
        var view = FocusGoals.View(half, half.Count, chosen, Books.Day0.AddDays(30), TimeZoneInfo.Utc, ScoreDraft.Current, _ => true);
        // Five newer ones are judged: the older flights have no part in the last five.
        Assert.Equal(how != "unread", view.Goals.Single().Waits);
        Assert.Equal(how == "unread" ? 5 : 0, view.Goals.Single().Last.Count);
    }

    [Theory, MemberData(nameof(Hows))]
    public void No_month_middle_and_no_run_comes_from_half_a_book(string how)
    {
        var rows = Books.Rows(12, i => Flight(i));
        Assert.NotNull(Marks.Of(rows, 0)!.Run);
        var half = With(rows, 4, how);
        Assert.Null(Marks.Of(half, 0)?.Run);
        Assert.Equal(how == "unread", Marks.Of(half, 0) is null);
        var chapters = Chapters.Of(half, 0);
        Assert.Equal(how == "unread" ? 1 : 0, chapters.Unread);
        Assert.All(chapters.Months, m => Assert.InRange(m.Waiting, 0, 1));
        Assert.All(chapters.Years, y => Assert.True(y.Year.Waiting == 1 && y.Touchdowns.All(t => t.G.Value is null)));
        Assert.Equal(how == "unread", chapters.Months.Count == 0);
        var kept = Chapters.Of(With(rows, 4, "kept"), 0).Years.Single();
        Assert.Equal((1, true), (kept.Year.Waiting, kept.Touchdowns.Single().G.Value is not null));
    }
}
