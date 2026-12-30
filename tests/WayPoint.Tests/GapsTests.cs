using WayPoint.Core.Insights;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>Pauses, times away and lost contact, each kept with its stage. The times away of a session are in <see cref="PlanSessionAwayTests"/>.</summary>
public sealed class GapsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private Rig? _rig;

    public void Dispose()
    {
        _rig?.Dispose();
        _folder.Dispose();
    }

    private static readonly DateTimeOffset Before = At(-1000);

    private static StoredFlight Flight(params GapRow[] gaps) => new()
    {
        Id = "a", Source = "real", StartedAt = At(0), EndedAt = At(1000), Status = FlightStatus.Completed, Gaps = gaps,
        Stages = [new(0, S.Prepare, null, StageBasis.Inferred, At(0), 0), new(1, S.Climb, At(100), StageBasis.Observed, At(105), 0), new(2, S.Cruise, At(500), StageBasis.Observed, At(505), 0)],
    };

    /// <summary>One sample a second to 1000, but none in the stretches that are left out.</summary>
    private static List<TrackRow> Track(params (int From, int To)[] without) =>
        [.. Enumerable.Range(0, 1001).Where(s => without.All(w => s <= w.From || s >= w.To)).Select((s, i) => new TrackRow(i, At(s), false, 0, Ground()))];

    private static List<EventRow> Events(params (int At, EventKind Kind)[] events) =>
        [.. events.Select((e, i) => new EventRow(i, At(e.At), e.Kind, null, 0))];

    private static Gap Told(GapKind kind, S? stage, int from, int to) => new(kind, stage, At(from), At(to));

    [Fact]
    public void Each_pause_time_away_and_lost_contact_is_told_with_the_stage_it_began_in()
    {
        var gaps = Gaps.Of(Flight(new(GapKind.Away, At(600), At(700), S.Cruise, 0), new(GapKind.NoContact, At(200), At(260), S.Climb, 0)),
            Track((200, 260)), Events((10, EventKind.PauseOn), (40, EventKind.PauseOff), (800, EventKind.PauseOn), (810, EventKind.PauseOff)), Before);
        Assert.Equal([Told(GapKind.Paused, S.Prepare, 10, 40), Told(GapKind.NoContact, S.Climb, 200, 260), Told(GapKind.Away, S.Cruise, 600, 700),
            Told(GapKind.Paused, S.Cruise, 800, 810)], gaps.All);
        Assert.Equal((TimeSpan.FromSeconds(200), false), (gaps.Total, gaps.OnlyLastAway));
    }

    [Fact]
    public void Risk2_a_pause_inside_a_time_away_counts_once_in_the_sum()
    {
        var gaps = Gaps.Of(Flight(new GapRow(GapKind.Away, At(500), At(800), S.Cruise, 0)), Track((600, 700)),
            Events((600, EventKind.PauseOn), (700, EventKind.PauseOff), (780, EventKind.PauseOn), (900, EventKind.PauseOff)), Before);
        Assert.Equal(3, gaps.All.Count);
        Assert.Equal(TimeSpan.FromSeconds(400), gaps.Total);
    }

    [Fact]
    public void Risk2_the_silence_of_a_paused_sim_is_the_pause_and_no_lost_contact()
    {
        // The first sample comes a second after the pause ends.
        var gaps = Gaps.Of(Flight(new GapRow(GapKind.NoContact, At(299), At(401), S.Climb, 0)), Track((299, 401)),
            Events((300, EventKind.PauseOn), (400, EventKind.PauseOff)), Before);
        Assert.Equal([Told(GapKind.Paused, S.Climb, 300, 400)], gaps.All);
        // Short ones are kept of a restart alone.
        Assert.Equal([Told(GapKind.NoContact, S.Climb, 200, 205)], Gaps.Of(Flight(NoContact(200, 205, S.Climb)), Track((200, 205)), [], Before).All);
    }

    [Fact]
    public void A_pause_nobody_saw_end_lasts_until_contact_is_lost()
    {
        var flight = Flight(new GapRow(GapKind.NoContact, At(350), At(500), S.Climb, 0));
        Gap[] told = [Told(GapKind.Paused, S.Climb, 300, 350), Told(GapKind.NoContact, S.Climb, 350, 500)];
        Assert.Equal(told, Gaps.Of(flight, Track((300, 500)), Events((300, EventKind.PauseOn)), Before).All);
        // Paused once more after it.
        Assert.Equal([.. told, Told(GapKind.Paused, S.Cruise, 600, 650)],
            Gaps.Of(flight, Track((300, 500)), Events((300, EventKind.PauseOn), (600, EventKind.PauseOn), (650, EventKind.PauseOff)), Before).All);
        // Without a loss, until the aircraft is seen unpaused; without that, to the last sample.
        Assert.Equal([Told(GapKind.Paused, S.Climb, 300, 340)], Gaps.Of(Flight(), Track((300, 340)), Events((300, EventKind.PauseOn)), Before).All);
        Assert.Equal([Told(GapKind.Paused, S.Cruise, 990, 1000)],
            Gaps.Of(Flight(), [.. Track().Select(r => r with { Paused = r.At > At(990) })], Events((990, EventKind.PauseOn)), Before).All);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_flight_from_before_the_rows_has_every_time_away_its_state_has(bool unknown)
    {
        var flight = Flight();
        flight.State.Away = new(At(590), "XAMPLE1", "XTWN", null, null, null, false) { GoneAt = At(600), BackAt = At(650), EndedAt = At(700) };
        DateTimeOffset? since = unknown ? null : At(1);
        // The last one alone, from before 1.0.14: it says so.
        var only = Gaps.Of(flight, Track(), [], since);
        Assert.Equal([Told(GapKind.Away, S.Cruise, 600, 650)], only.All);
        Assert.True(only.OnlyLastAway);

        flight.State.Aways = [new(At(200), At(250), null, null), new(At(600), At(655), null, null)];
        var each = Gaps.Of(flight, Track(), [], since);
        Assert.Equal([Told(GapKind.Away, S.Climb, 200, 250), Told(GapKind.Away, S.Cruise, 600, 655)], each.All);
        Assert.False(each.OnlyLastAway);
        // One that has a row by now, whose time is to the millisecond, is told once.
        flight.State.Aways = [new(At(200), At(250), null, null), new(At(600).AddTicks(7), At(655), null, null)];
        flight.Gaps = [new(GapKind.Away, At(600), At(655), S.Cruise, 0)];
        Assert.Equal(each.All, Gaps.Of(flight, Track(), [], since).All);
        Assert.Single(Gaps.WithAways(flight.Gaps, [flight.State.Aways[1]], []), g => g.Stage == S.Cruise);

        var none = Gaps.Of(Flight(), Track(), [], since);
        Assert.Equal((0, false), (none.All.Count, none.OnlyLastAway));
    }

    [Fact]
    public void A_flight_from_before_the_rows_has_its_lost_contact_from_the_events()
    {
        var events = Events((150, EventKind.SilentFrom), (180, EventKind.SilentTo), (300, EventKind.Interrupted), (610, EventKind.Interrupted),
            (609, EventKind.SilentFrom), (640, EventKind.SilentTo), (700, EventKind.Interrupted), (1000, EventKind.Interrupted));
        // A silence, a close, a load that is noted as both, a load at once, and what ended the flight.
        var track = Track((150, 180), (300, 400), (609, 640));
        Gap[] told = [Told(GapKind.NoContact, S.Climb, 150, 180), Told(GapKind.NoContact, S.Climb, 300, 400), Told(GapKind.NoContact, S.Cruise, 609, 640)];
        Assert.Equal(told, Gaps.Of(Flight(), track, events, At(1)).All);
        Assert.Equal(TimeSpan.FromSeconds(161), Gaps.Of(Flight(), track, events, At(1)).Total);

        // Under way at the step: what has a row is told once, as the row has it, and what came before it is not lost.
        var flight = Flight(NoContact(299, 400, S.Climb), NoContact(609, 640, S.Cruise));
        Assert.Equal([told[0], Told(GapKind.NoContact, S.Climb, 299, 400), told[2]], Gaps.Of(flight, track, events, At(1)).All);
        // One that began since has its rows, and nothing else counts.
        Assert.Equal(2, Gaps.Of(flight, track, events, Before).All.Count);
        // A silence that began before the flight is not the flight's; that of a paused sim is the pause.
        Assert.Empty(Gaps.Of(Flight(), Track(), Events((-50, EventKind.SilentFrom), (0, EventKind.SilentTo)), At(1)).All);
        Assert.Equal([Told(GapKind.Paused, S.Climb, 150, 180)], Gaps.Of(Flight(), Track((149, 181)),
            Events((150, EventKind.PauseOn), (180, EventKind.PauseOff), (149, EventKind.SilentFrom), (181, EventKind.SilentTo)), At(1)).All);
    }

    private Rig Start(int t = 0)
    {
        _rig?.Dispose();
        return _rig = new Rig(_folder) { T = t };
    }

    private Rig Airborne() => Start().Connect().Parked().Taxi().Climb(60);

    private IReadOnlyList<GapRow> Kept(string id)
    {
        _rig!.Session.Shutdown(At(_rig.T));
        return _rig.Store.Load(id)!.Gaps;
    }

    private static GapRow NoContact(int from, int? to, S? stage) => new(GapKind.NoContact, At(from), to is { } t ? At(t) : null, stage, 0);

    [Fact]
    public void Every_silence_is_kept_with_its_stage_and_a_short_one_is_none()
    {
        var rig = Airborne();
        var first = rig.T;
        rig.T += 30;
        rig.Climb(20, 3000);
        rig.T += 5;
        rig.Climb(20, 3700);
        var second = rig.T;
        rig.T += 60;
        rig.Climb(5, 4500);
        Assert.Equal([NoContact(first - 1, first + 30, S.Climb), NoContact(second - 1, second + 60, S.Climb)], Kept(rig.Id));
    }

    [Fact]
    public void A_sim_that_closes_twice_before_the_answer_is_away_each_time()
    {
        var rig = Airborne();
        var (id, first) = (rig.Id, rig.T);
        rig.Close();
        rig.T += 100;
        rig.Connect().Climb(20, 3000);
        var second = rig.T;
        rig.Close();
        Assert.Null(Kept(id)[^1].To);
        rig.T += 50;
        // Closed once more before anything was read: it is still the same stretch.
        rig.Connect().Close();
        rig.T += 50;
        rig.Connect().Climb(20, 3500);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(id, At(rig.T)));
        rig.Climb(5, 4200);
        Assert.Equal([(At(first), (DateTimeOffset?)At(first + 100), 0), (At(second), At(second + 100), 0)], Kept(id).Select(g => (g.From, g.To, g.Segment)));
        Assert.Equal(S.Climb, Kept(id)[0].Stage);
    }

    [Fact]
    public void Resume_before_the_sim_is_back_ends_the_stretch_at_the_first_sample()
    {
        var rig = Airborne();
        var (id, lost) = (rig.Id, rig.T);
        rig.Close();
        rig.T += 20;
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(id, At(rig.T)));
        rig.T += 40;
        rig.Connect().Climb(5, 3000);
        Assert.Equal((id, FlightStatus.Open), (rig.Id, rig.Now.Flight!.Status));
        Assert.Equal([NoContact(lost, lost + 60, S.Climb)], Kept(id));
    }

    [Fact]
    public void Risk1_a_crash_leaves_no_stretch_open_when_the_flight_goes_on()
    {
        var rig = Airborne();
        rig.Session.Shutdown(At(rig.T - 1));
        var (id, lost) = (rig.Id, rig.T - 1);
        rig = Start(rig.T + 300);
        Assert.Equal([(At(lost), (DateTimeOffset?)null)], Kept(id).Select(g => (g.From, g.To)));
        var back = rig.T;
        rig.Connect().Climb(5, 3000);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(id, At(rig.T)));
        Assert.Equal([NoContact(lost, back, S.Climb)], Kept(id));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(1, false, true)]
    public void What_a_crash_took_is_marked_however_short_it_was_and_a_stutter_after_it_is_not(int crashes, bool simClosed, bool savedLater = false)
    {
        var rig = Airborne();
        var id = rig.Id;
        if (savedLater)
        {
            while (rig.Recorder.LastSavedAt == At(rig.T - 1)) rig.Climb(1, 2600);
            rig.T += 4;
            rig.Session.Tick(At(rig.T - 1));
            Assert.Equal(At(rig.T - 1), rig.Recorder.LastSavedAt);
        }
        var lost = rig.Store.LoadTrack(id)[^1].At;
        for (var i = 0; i < crashes; i++) rig = Start(rig.T + 3);
        var back = rig.T;
        rig.Connect().Climb(5, 3000);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(id, At(rig.T)));
        rig.T += 6;
        rig.Climb(20, 3500);
        if (simClosed)
        {
            rig.Close().T += 4;
            rig.Connect().Climb(5, 4300);
            Assert.Equal(CommandResult.Ok, rig.Session.Resume(id, At(rig.T)));
        }
        Assert.Null(rig.Store.Load(id)!.State.ReportMarks is { } marks && !simClosed ? marks : null);
        var gap = Assert.Single(Kept(id));
        Assert.Equal((lost, (DateTimeOffset?)At(back), 0), (gap.From, gap.To, gap.Segment));
        Assert.InRange((back - (int)(lost - At(0)).TotalSeconds), 3, 10);
        var told = Gaps.Of(rig.Store.Load(id)!, rig.Store.LoadTrack(id), rig.Store.LoadEvents(id), Before);
        Assert.Equal((gap.From, gap.To!.Value), (told.All[0].From, told.All[0].To));
        Assert.Single(told.All);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Risk1_a_flight_ended_by_a_crash_closes_its_stretch_at_the_last_sample(bool read)
    {
        var rig = Airborne();
        var id = rig.Id;
        // Off the network when it stopped, as the file has it.
        rig.Query($"INSERT INTO gaps VALUES ('{id}',0,'away',{At(40).ToUnixTimeMilliseconds()},NULL,'climb',0)");
        var last = rig.T - 1;
        rig = Start(rig.T + 300);
        if (read) rig.Connect().Climb(5, 3000);
        Assert.Equal(CommandResult.Ok, rig.Session.EndAsIncomplete(id, At(rig.T)));
        var flight = rig.Store.Load(id)!;
        var gap = Assert.Single(flight.Gaps);
        Assert.Equal((FlightStatus.Incomplete, GapKind.Away, At(40), S.Climb), (flight.Status, gap.Kind, gap.From, gap.Stage!.Value));
        var ended = rig.Store.LoadTrack(id)[^1].At;
        Assert.Equal(ended, gap.To);
        Assert.InRange((At(last) - ended).TotalSeconds, 0, 5);
        Assert.Equal(0, rig.Count("gaps WHERE to_at IS NULL"));
    }

    [Fact]
    public void Another_flight_under_the_question_takes_only_its_own_stretches()
    {
        var rig = Airborne();
        var old = rig.Id;
        rig.Close();
        rig.T += 100;
        rig.Connect().Run(6, _ => Ground(lat: 20, lon: 20)).Run(10, t => Ground(10, true, 20, 20 + t * 1e-5));
        var from = rig.T - 1;
        rig.T += 40;
        rig.Run(5, t => Ground(10, true, 20, 20 + t * 1e-5));
        Assert.Equal(CommandResult.Ok, rig.Session.EndAsIncomplete(old, At(rig.T)));
        Assert.NotEqual(old, rig.Id);
        Assert.Empty(Kept(old));
        var gap = Assert.Single(Kept(rig.Id));
        Assert.Equal((At(from), (DateTimeOffset?)At(from + 41), 0), (gap.From, gap.To, gap.Segment));
    }

    [Fact]
    public void A_flight_split_off_that_was_cut_too_keeps_the_loss_that_cut_it_open()
    {
        var rows = new[] { NoContact(10, 50, S.Climb) with { Segment = 1 }, NoContact(60, 80, null) with { Segment = 1 }, NoContact(90, 120, null) with { Segment = 2 } };
        Assert.Equal([NoContact(60, 80, null), NoContact(90, null, null) with { Segment = 1 }], Gaps.Split(rows, 1, At(50), interrupted: true));
        Assert.Equal([NoContact(60, 80, null)], Gaps.Split(rows, 1, At(50), interrupted: false));
    }

    [Fact]
    public void A_cancelled_flight_takes_its_stretches_with_it_and_a_damaged_one_costs_nothing()
    {
        using var store = FlightStore.Open(_folder.Db);
        var flight = Flight(NoContact(10, 50, S.Climb), NoContact(60, 90, null));
        store.Save(new(flight, [], [], []) { Gaps = flight.Gaps });
        Assert.Equal(flight.Gaps, store.Load("a")!.Gaps);
        // Not among what is saved: what is there stays.
        store.Save(new(flight, [], [], []));
        using (var rig = new Rig(_folder)) rig.Query("UPDATE gaps SET kind = '<b>' WHERE seq = 0");
        Assert.Equal([flight.Gaps[1]], store.Load("a")!.Gaps);
        store.Discard("a");
        using (var rig = new Rig(_folder)) Assert.Equal(0, rig.Count("gaps"));
    }

    [Fact]
    public void A_list_of_flights_gives_each_its_own_stretches_in_their_order()
    {
        using var store = FlightStore.Open(_folder.Db);
        void Save(string id, params GapRow[] gaps) => store.Save(new(Flight() with { Id = id }, [], [], []) { Gaps = gaps });
        GapRow[] one = [NoContact(60, 90, null), NoContact(10, 50, S.Climb)], other = [NoContact(20, 30, S.Cruise)];
        Save("a", one);
        Save("none");
        Save("b", other);
        var read = store.LoadNewest("real", 10).ToDictionary(f => f.Id, f => f.Gaps);
        Assert.Equal(one, read["a"]);
        Assert.Empty(read["none"]);
        Assert.Equal(other, read["b"]);
    }

    // Risk 3: the versions.

    public static TheoryData<int> Older => [.. Enumerable.Range(1, FlightStore.NewestVersion - 1)];

    private List<string> Rows()
    {
        using var db = StoreCopy.OpenReadOnly(_folder.Db);
        List<string> All(string sql)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            using var row = command.ExecuteReader();
            List<string> read = [];
            while (row.Read()) read.Add(Convert.ToString(row[0], System.Globalization.CultureInfo.InvariantCulture)!);
            return read;
        }
        // The one row a step adds is not of the old book.
        return [.. All("SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name")
            .Select(t => $"{t}: {All($"SELECT count(*) FROM {t}{(t == "coaching" ? " WHERE kind <> 'since'" : "")}")[0]}")];
    }

    private void Fill()
    {
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        var flight = Flight();
        store.Save(new(flight, Track().Take(20).ToList(), flight.Stages, Events((1, EventKind.PauseOn), (2, EventKind.PauseOff)))
        {
            Plan = new("1", null, At(0), At(0), "{}"),
            Network = new([new("vatsimFiling", At(1), "vatsim", At(2), false, "{}")], [new("filedPlan", "wait", "Not filed", null, null, At(1))], [new("submit", "submitFiling", At(1), null, null, null)]),
        });
        store.Save(new(flight with { Id = "b", Status = FlightStatus.Open, EndedAt = null }, [], [], []));
        store.Discard("b");
        store.SaveMetrics("a", [new("landing.rate", 150, "ft/min", Confidence.Measured, null, "metrics 1", "track")]);
        store.SaveCoaching("goal", [new("goal", "stable", At(1), null, null, null)]);
        store.SaveImported("real", "VATSIM", [new("k", "XAMPLE1", At(0), At(9), null, null)], At(10));
        store.SaveCall("fr24", "light", 2, At(0));
        store.SaveBriefing("a", new());
        store.SaveApproach("a", new("approach 1", null, 138, null, null, []));
    }

    /// <summary>By SQLite's own clock, which writes the moment: the program's can be some milliseconds beside it.</summary>
    private static DateTimeOffset SqliteNow()
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT CAST(round((julianday('now') - 2440587.5) * 86400000) AS INTEGER)";
        return DateTimeOffset.FromUnixTimeMilliseconds((long)command.ExecuteScalar()!);
    }

    /// <summary>A book that had the moment keeps the one of its filling; any other gets it at the step up.</summary>
    [Theory]
    [MemberData(nameof(Older))]
    public void Risk3_a_book_of_each_older_version_keeps_every_row_and_opens_again_with_the_same_moment(int version)
    {
        var from = SqliteNow();
        Fill();
        var to = SqliteNow();
        using (var rig = new Rig(_folder)) rig.Query(OldBooks.Back(version));
        var before = Rows();
        // So that a moment written now is another one.
        Thread.Sleep(20);
        var stepped = version < 11;
        if (stepped) from = SqliteNow();

        DateTimeOffset since;
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            since = store.LoadSince(FlightStore.Since1016)!.Value;
            Assert.InRange(since, from, stepped ? SqliteNow() : to);
            Assert.All(store.LoadCoaching(), r => Assert.Equal("goal", r.Kind));
            Assert.Empty(store.Load("a")!.Gaps);
        }
        Assert.Subset(Rows().ToHashSet(), before.ToHashSet());
        Assert.True(File.Exists(FlightStore.CopyOf(_folder.Db, version)));

        Thread.Sleep(20);
        using var again = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        Assert.Equal(since, again.LoadSince(FlightStore.Since1016));
        var flight = again.Load("a")! with { Gaps = [NoContact(10, 50, S.Climb)] };
        again.Save(new(flight, [], [], []) { Gaps = flight.Gaps });
        Assert.Equal(flight.Gaps, again.Load("a")!.Gaps);
    }

    [Theory]
    [MemberData(nameof(Older))]
    public void Risk3_an_older_book_has_the_tables_of_a_new_one(int version)
    {
        List<object?[]> Tables(Rig rig) => rig.Query("SELECT m.name, c.cid, c.name, c.type, c.\"notnull\", c.pk FROM sqlite_master m, pragma_table_info(m.name) c WHERE m.type = 'table' ORDER BY m.name, c.cid");
        List<object?[]> fresh;
        using (var rig = new Rig(_folder))
        {
            fresh = Tables(rig);
            rig.Query(OldBooks.Back(version));
        }
        using var old = new Rig(_folder);
        Assert.Equal(fresh, Tables(old));
    }

    [Fact]
    public void Risk3_the_moment_is_the_same_after_a_copy_was_put_back_and_no_goal_moves_it()
    {
        Fill();
        DateTimeOffset since;
        using (var store = FlightStore.Open(_folder.Db)) since = store.LoadSince(FlightStore.Since1016)!.Value;
        var backup = new StoreBackup(_folder.Db, new ManualClock(), _ => 10_000_000_000, null, null, rules: RealSources.Rules);
        Assert.Equal(BackupResult.Made, backup.Make(() => false));
        File.WriteAllText(_folder.Db, "damaged beyond reading");
        Assert.Equal(RestoreResult.Restored, backup.Restore(backup.List().Single().Name, out _));

        using var again = FlightStore.Open(_folder.Db);
        again.SaveCoaching("goal", []);
        Assert.Throws<ArgumentException>(() => again.SaveCoaching("since", []));
        Assert.Equal(since, again.LoadSince(FlightStore.Since1016));
        Assert.Null(again.LoadSince("other"));
    }

    [Fact]
    public void Risk3_without_a_copy_a_version_10_file_stays_as_it_is_keeps_its_approaches_and_works()
    {
        Fill();
        using (var rig = new Rig(_folder)) rig.Query(OldBooks.Back(10));
        // A folder in the copy's place: it can't be written.
        Directory.CreateDirectory(FlightStore.CopyOf(_folder.Db, 10) + ".part");
        using (var store = FlightStore.Open(_folder.Db))
        {
            Assert.NotNull(store.LoadApproach("a"));
            Assert.Null(store.LoadSince(FlightStore.Since1016));
            var flight = store.Load("a")!;
            store.Save(new(flight, [], [], []) { Gaps = [NoContact(10, 50, S.Climb)] });
            Assert.Empty(store.Load("a")!.Gaps);
            store.Discard("a");
            Assert.Null(store.Load("a"));
        }
        using (var db = StoreCopy.OpenReadOnly(_folder.Db))
        {
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            Assert.Equal(10L, command.ExecuteScalar());
        }
        // The next start tries again.
        Directory.Delete(FlightStore.CopyOf(_folder.Db, 10) + ".part");
        using var again = FlightStore.Open(_folder.Db);
        Assert.NotNull(again.LoadSince(FlightStore.Since1016));
    }

    [Fact]
    public void Risk3_a_file_left_at_version_10_takes_a_restart_a_close_a_Resume_and_an_End()
    {
        using (FlightStore.Open(_folder.Db)) { }
        using (var made = new Rig(_folder)) made.Query(OldBooks.Back(10));
        Directory.CreateDirectory(FlightStore.CopyOf(_folder.Db, 10) + ".part");
        void Works()
        {
            Assert.False(_rig!.Recorder.Failed);
            Assert.Equal([10L], _rig.Query("PRAGMA user_version")[0]);
            Assert.Empty(_rig.Query("SELECT name FROM sqlite_master WHERE name = 'gaps'"));
        }

        // Held anew before it moved: its rows are written afresh.
        var rig = Start();
        Assert.Equal(CommandResult.Ok, rig.Session.Start(new StartRequest("justFly", "XEXA", "XEXB"), At(0)));
        rig.Connect().Parked().Load().Parked();
        Works();
        rig.Taxi().Climb(60);
        var id = rig.Id;
        rig.T += 30;
        rig.Climb(20, 3000);
        rig.Session.Shutdown(At(rig.T));
        // A restart and Resume.
        rig = Start(rig.T + 100);
        rig.Connect().Climb(5, 3800);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(id, At(rig.T)));
        rig.Climb(5, 4000);
        Works();
        // The sim closes, and Resume.
        rig.Close();
        rig.T += 40;
        rig.Connect().Climb(5, 4200);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(id, At(rig.T)));
        rig.Climb(5, 4400);
        Works();
        // It closes for good while another flight is flown, and End.
        rig.Close();
        rig.T += 40;
        rig.Connect().Run(6, _ => Ground(lat: 20, lon: 20)).Run(10, t => Ground(10, true, 20, 20 + t * 1e-5));
        Assert.Equal(CommandResult.Ok, rig.Session.EndAsIncomplete(id, At(rig.T)));
        rig.Session.Shutdown(At(rig.T));
        Works();
        Assert.NotEqual(id, rig.Id);
        var flight = rig.Store.Load(id)!;
        Assert.Equal((FlightStatus.Incomplete, 0), (flight.Status, flight.Gaps.Count));
        // What the events hold is told all the same: the silence, the restart and the close.
        var told = Gaps.Of(flight, rig.Store.LoadTrack(id), rig.Store.LoadEvents(id), rig.Store.LoadSince(FlightStore.Since1016));
        Assert.Equal(3, told.All.Count(g => g.Kind == GapKind.NoContact));
    }
}
