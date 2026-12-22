using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Flightradar24's answers leave the flight file 30 days after they were received. On temp folders.</summary>
public sealed class RealAnswersTests : IDisposable
{
    private const string Number = "TRACE-NUMBER", Type = "TRACE-TYPE", Words = "In the air: yours 92 min, the real flight 88 min.";
    private static readonly DateTimeOffset Now = At(0).AddDays(400);
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static TwinRecord Twin(DateTimeOffset received, string number = Number) => new(received, "fr24", "found", null, number, Type, new(2026, 1, 9),
        "XEXA-XEXB", true, false, true, 1, new RealComparisonRecord([new("airTime", Words)], At(9)), new(2026, 1, 10));

    private static void Add(IFlightStore store, string id, DateTimeOffset received, string number = Number)
    {
        store.Save(new(new StoredFlight { Id = id, Source = "real", StartedAt = At(0), EndedAt = At(3), Status = FlightStatus.Completed },
            Enumerable.Range(0, 3).Select(s => new TrackRow(s, At(s), false, 0, Ground())).ToList(),
            [new StageRow(0, FlightStage.OnStand, At(0), StageBasis.Observed, At(0), 0)], []));
        store.SaveTwin(id, Twin(received, number));
        store.SaveReal(id, "fr24", "light", $$"""{"Flight":"{{number}}"}""", null, received);
    }

    private SqliteConnection Db()
    {
        var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        db.Open();
        return db;
    }

    private void Sql(string sql)
    {
        using var db = Db();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>The file as it stands on the disk, also while the store holds it.</summary>
    internal static byte[] Raw(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private string Bytes() => Encoding.Latin1.GetString(Raw(_folder.Db));

    /// <summary>Every row of every table but the named ones, as text.</summary>
    private List<string> Content(params string[] but)
    {
        using var db = Db();
        List<string> All(string sql)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            using var row = command.ExecuteReader();
            List<string> rows = [];
            while (row.Read()) rows.Add(string.Join('|', Enumerable.Range(0, row.FieldCount).Select(i => Convert.ToString(row[i], System.Globalization.CultureInfo.InvariantCulture))));
            return rows;
        }
        return All("SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name").Except(but).SelectMany(t => All($"SELECT '{t}', * FROM {t}")).ToList();
    }

    [Fact]
    public void Risk1_an_answer_of_30_days_and_a_minute_is_gone_from_the_file_and_one_of_29_days_stays()
    {
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            Add(store, "old", Now.AddDays(-30).AddMinutes(-1));
            Add(store, "young", Now.AddDays(-29), "XF972");
            Assert.Contains(Number, Bytes());
            Assert.Equal(2, store.PurgeReal(Now));
            var old = store.LoadTwin("old")!;
            Assert.Equal((null, null, null), (old.Number, old.Type, old.Day));
            Assert.Null(store.LoadReal("old", "light"));
            Assert.Equal(("XF972", Type, new DateOnly(2026, 1, 9)), (store.LoadTwin("young")!.Number, store.LoadTwin("young")!.Type, store.LoadTwin("young")!.Day));
            Assert.NotNull(store.LoadReal("young", "light"));
            // Nothing is left to do, and nothing is written for it.
            Assert.Equal(0, store.PurgeReal(Now));
        }
        Assert.DoesNotContain(Number, Bytes());
        Assert.Contains("XF972", Bytes());
        Assert.Equal([_folder.Db], Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public void Risk1_many_rows_that_moved_between_pages_leave_no_trace()
    {
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            for (var i = 0; i < 60; i++) Add(store, $"f{i}", Now.AddDays(-31), $"{Number}-{i:D2}-{new string('x', i * 40)}");
            // A row that grows is written elsewhere, and its neighbours move.
            for (var i = 0; i < 60; i += 2) store.SaveTwin($"f{i}", Twin(Now.AddDays(-31), $"{Number}-{i:D2}-{new string('y', 3000)}"));
            Assert.Equal(120, store.PurgeReal(Now));
        }
        Assert.DoesNotContain(Number, Bytes());
        Assert.DoesNotContain(Type, Bytes());
    }

    [Theory]
    [InlineData("DELETE")]
    [InlineData("WAL")]
    public void Risk1_a_file_of_an_older_version_is_cleared_and_built_anew_once_with_nothing_left_in_its_free_space(string journal)
    {
        const string dropped = "TRACE-DROPPED";
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules)) Add(store, "a", Now.AddDays(-200));
        // As an older wayPoint left it: no mark, and what it dropped still stands in the free pages.
        Sql($"""
            PRAGMA journal_mode = {journal}; PRAGMA secure_delete = OFF; PRAGMA application_id = 0;
            CREATE TABLE gone (body TEXT); INSERT INTO gone VALUES (replace(hex(zeroblob(4000)), '00', '{dropped}')); DROP TABLE gone;
            """);
        Assert.Contains(dropped, Bytes());
        var before = Content("real_twins", "real_world");
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            Assert.Equal(2, store.PurgeReal(Now));
            Assert.True(store.RebuildOnce());
        }
        Assert.All(new[] { dropped, Number, Type }, trace => Assert.DoesNotContain(trace, Bytes()));
        Assert.Equal(before, Content("real_twins", "real_world"));
        Assert.Equal([_folder.Db], Directory.GetFiles(_folder.Path));
        // Once: the second time the file is not touched.
        var bytes = File.ReadAllBytes(_folder.Db);
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules)) Assert.True(store.RebuildOnce());
        Assert.Equal(bytes, File.ReadAllBytes(_folder.Db));
    }

    [Fact]
    public void Risk2_the_outcome_the_comparison_and_every_other_field_and_row_are_the_same_afterwards()
    {
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        Add(store, "a", Now.AddDays(-31));
        Add(store, "young", Now.AddDays(-2));
        Add(store, "adsb", Now.AddDays(-300));
        store.SaveTwin("adsb", Twin(Now.AddDays(-300)) with { Source = "adsblol", Outcome = "route" });
        store.SaveReal("adsb", "adsblol", "adsblol-route", "{}", "Data: adsb.lol (ODbL)", Now.AddDays(-1));
        store.SaveCall("fr24", "light", 2, Now);
        store.Hold("fr24", Now);
        var before = Content("real_twins", "real_world");
        string Json(string id) => JsonSerializer.Serialize(store.LoadTwin(id));
        var (young, adsb) = (Json("young"), Json("adsb"));
        store.PurgeReal(Now);
        Assert.Equal(before, Content("real_twins", "real_world"));
        Assert.Equal(JsonSerializer.Serialize(Twin(Now.AddDays(-31)) with { Number = null, Type = null, Day = null }), Json("a"));
        Assert.Equal((young, adsb), (Json("young"), Json("adsb")));
        Assert.Equal(("Data: adsb.lol (ODbL)", Now.AddDays(-1)), (store.LoadReal("adsb", "adsblol-route")!.Attribution, store.LoadReal("adsb", "adsblol-route")!.ReceivedAt));
    }

    /// <summary>No wayPoint wrote one. It is no source's answer, so it stays as it is, in the file and in a backup.</summary>
    [Fact]
    public void A_look_up_that_does_not_say_its_source_stays_as_it_is()
    {
        var clock = new ManualClock();
        var backup = new StoreBackup(_folder.Db, clock, _ => null, rules: RealSources.Rules);
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules)) Add(store, "a", Now.AddDays(-200));
        Sql("UPDATE real_twins SET body = json_remove(body, '$.Source')");
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            // Its raw row says whose it is, and goes.
            Assert.Equal(1, store.PurgeReal(Now));
            var kept = store.LoadTwin("a")!;
            Assert.Equal((Number, Type), (kept.Number, kept.Type));
            store.SaveTwin("a", kept);
        }
        Assert.Equal(BackupResult.Made, backup.Make(() => false));
        using var copy = FlightStore.Open(Path.Combine(backup.Folder, backup.List().Single().Name), copyFirst: false, rules: RealSources.Rules);
        Assert.Equal((Number, Type), (copy.LoadTwin("a")!.Number, copy.LoadTwin("a")!.Type));
    }

    [Fact]
    public void Risk1_the_flight_s_later_answers_hold_the_number_too_and_go_with_the_first()
    {
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            Add(store, "a", Now.AddDays(-31));
            store.SaveReal("a", "fr24", "full", $$"""{"Flight":"{{Number}}"}""", null, Now.AddDays(-20));
            store.PurgeReal(Now);
            Assert.Null(store.LoadReal("a", "full"));
        }
        Assert.DoesNotContain(Number, Bytes());
    }

    [Theory]
    [InlineData("\"2031-01-10T10:00:00+00:00\"")]
    [InlineData("\"9999-12-31T23:59:59.9999999+00:00\"")]
    [InlineData("\"0001-01-01T00:00:00+00:00\"")]
    [InlineData("\"not a time\"")]
    [InlineData("\"\"")]
    [InlineData("null")]
    public void Risk3_a_date_of_receipt_in_the_future_or_absurd_or_missing_is_cleared_at_once(string looked)
    {
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        Add(store, "a", Now.AddDays(-1));
        Add(store, "good", Now.AddDays(-1), "XF972");
        Sql($"UPDATE real_twins SET body = json_set(body, '$.LookedAt', json('{looked}')) WHERE flight_id = 'a'");
        store.PurgeReal(Now);
        Assert.DoesNotContain(Number, Bytes());
        Assert.Equal("XF972", store.LoadTwin("good")!.Number);
        Assert.NotNull(store.Load("a"));
    }

    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(long.MinValue)]
    public void Risk3_a_raw_row_with_an_absurd_date_goes_and_one_a_moment_ahead_stays(long received)
    {
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        Add(store, "a", Now.AddDays(-1));
        // The clock was set right by some seconds since.
        Add(store, "ahead", Now.AddSeconds(30), "XF972");
        Sql($"UPDATE real_world SET received_at = {received} WHERE flight_id = 'a'");
        store.PurgeReal(Now);
        Assert.Null(store.LoadReal("a", "light"));
        Assert.Null(store.LoadTwin("a")!.Number);
        Assert.Equal("XF972", store.LoadTwin("ahead")!.Number);
        Assert.NotNull(store.LoadReal("ahead", "light"));
    }

    [Fact]
    public void A_body_that_is_no_JSON_is_dropped_as_in_a_backup_and_stops_nothing()
    {
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        Add(store, "a", Now.AddDays(-31));
        Add(store, "broken", Now.AddDays(-1));
        Sql($"UPDATE real_twins SET body = '{Number} cut off' WHERE flight_id = 'broken'; DELETE FROM real_world WHERE flight_id = 'broken'");
        store.PurgeReal(Now);
        Assert.Null(store.LoadTwin("broken"));
        Assert.NotNull(store.Load("broken"));
        Assert.DoesNotContain(Number, Bytes());
    }

    [Fact]
    public void Risk4_a_failure_in_the_middle_leaves_the_file_as_it_was_and_the_next_try_clears_it()
    {
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        foreach (var id in new[] { "a", "b", "c" }) Add(store, id, Now.AddDays(-31));
        var before = Content();
        // The tables are emptied by then, and one row is written back.
        Sql("CREATE TRIGGER fails BEFORE INSERT ON real_twins WHEN NEW.flight_id = 'b' BEGIN SELECT RAISE(ABORT, 'example'); END");
        Assert.Throws<StoreException>(() => store.PurgeReal(Now));
        Assert.Equal(before, Content());
        Assert.All(new[] { "a", "b", "c" }, id => Assert.Equal((3, Number), (store.LoadTrack(id).Count, store.LoadTwin(id)!.Number)));
        Sql("DROP TRIGGER fails");
        Assert.Equal(6, store.PurgeReal(Now));
        Assert.DoesNotContain(Number, Bytes());
        Assert.Equal(3, store.LoadCompleted("real").Count);
    }

    [Fact]
    public void Risk4_a_file_another_program_holds_is_left_as_it_is_by_the_clearing_and_by_the_rebuild()
    {
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        Add(store, "a", Now.AddDays(-31));
        Sql("PRAGMA application_id = 0");
        var before = Raw(_folder.Db);
        using (var other = Db())
        {
            using var hold = other.BeginTransaction();
            Assert.Throws<StoreException>(() => store.PurgeReal(Now));
            Assert.Throws<StoreException>(() => store.RebuildOnce());
        }
        Assert.Equal(before, Raw(_folder.Db));
        Assert.Equal(2, store.PurgeReal(Now));
        Assert.True(store.RebuildOnce());
        Assert.Equal(3, store.LoadTrack("a").Count);
    }

    [Fact]
    public void Risk5_saving_an_old_twin_or_the_flight_again_does_not_bring_the_fields_back_and_a_new_answer_is_kept()
    {
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        Add(store, "a", Now.AddDays(-31));
        var held = store.LoadTwin("a")!;
        store.PurgeReal(Now);
        store.SaveTwin("a", held with { FullTries = 2 });
        store.Save(new(store.Load("a")!, [], [], []) { Replace = true });
        var twin = store.LoadTwin("a")!;
        Assert.Equal((null, null, null, 2, Words), (twin.Number, twin.Type, twin.Day, twin.FullTries, twin.Comparison!.Lines.Single().Words));
        Assert.DoesNotContain(Number, Bytes());
        store.SaveTwin("a", Twin(Now, "XF972"));
        Assert.Equal("XF972", store.LoadTwin("a")!.Number);
    }

    [Fact]
    public void Risk1_the_copy_from_before_a_format_upgrade_holds_no_answer_of_any_age_and_opens_as_the_older_version()
    {
        string version;
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules)) Add(store, "a", Now.AddDays(-1));
        Sql("DROP TABLE approaches; DROP TABLE briefings; PRAGMA user_version = 9; PRAGMA application_id = 0;");
        // The step itself takes nothing from the flight file: this answer is a day old.
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules)) Assert.Equal(Number, store.LoadTwin("a")!.Number);
        var copy = FlightStore.CopyOf(_folder.Db, 9);
        var bytes = Encoding.Latin1.GetString(Raw(copy));
        Assert.DoesNotContain(Number, bytes);
        Assert.DoesNotContain(Type, bytes);
        using (var db = StoreCopy.OpenReadOnly(copy))
        {
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            version = Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture)!;
        }
        Assert.Equal("9", version);
        // Everything a way back needs is there.
        using var back = FlightStore.Open(copy, copyFirst: false, rules: RealSources.Rules);
        var twin = back.LoadTwin("a")!;
        Assert.Equal(("found", "XEXA-XEXB", Words), (twin.Outcome, twin.Route, twin.Comparison!.Lines.Single().Words));
        Assert.Equal((FlightStatus.Completed, 3), (back.Load("a")!.Status, back.LoadTrack("a").Count));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Risk5_a_backup_put_in_place_does_not_bring_them_back(bool today)
    {
        var clock = new ManualClock();
        var backup = new StoreBackup(_folder.Db, clock, _ => null, rules: RealSources.Rules);
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules)) Add(store, "a", At(0));
        Assert.Equal(BackupResult.Made, backup.Make(() => false));
        var name = backup.List().Single().Name;
        // One with the fields still in it, as no backup should be.
        if (!today) File.Copy(_folder.Db, Path.Combine(backup.Folder, name), overwrite: true);
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules)) store.PurgeReal(Now);
        File.WriteAllText(_folder.Db, "damaged beyond reading");
        Assert.Equal(RestoreResult.Restored, backup.Restore(name, out _));
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            if (today) Assert.Null(store.LoadTwin("a")!.Number);
            // The next hour's step does it for the other.
            store.PurgeReal(Now);
            Assert.Null(store.LoadTwin("a")!.Number);
            Assert.Equal((3, Words), (store.LoadTrack("a").Count, store.LoadTwin("a")!.Comparison!.Lines.Single().Words));
        }
        Assert.DoesNotContain(Number, Bytes());
    }
}
