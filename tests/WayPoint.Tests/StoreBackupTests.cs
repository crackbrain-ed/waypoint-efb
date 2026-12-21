using Microsoft.Data.Sqlite;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The copies of the flight file (B1 to B8) and the way back from one (X12, X13). All on temp folders.</summary>
public sealed class StoreBackupTests : IDisposable
{
    private const string First = "waypoint-20260110T100000Z-v10.sqlite";
    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _log = [];
    private long? _free = 10_000_000_000;

    public void Dispose() => _folder.Dispose();

    private string Backups => Path.Combine(_folder.Path, "backups");
    private StoreBackup Backup(Func<string, IFlightStore>? open = null) => new(_folder.Db, _clock, _ => _free, _log.Add, open);
    private static bool Go() => false;
    private string[] Kept() => Directory.Exists(Backups) ? Directory.GetFiles(Backups).Select(f => Path.GetFileName(f)!).Order().ToArray() : [];

    private static void Add(IFlightStore store, string id, int samples = 3, FlightStatus status = FlightStatus.Completed) => store.Save(new(
        new StoredFlight { Id = id, Source = "real", StartedAt = At(0), EndedAt = At(samples), Status = status },
        Enumerable.Range(0, samples).Select(s => new TrackRow(s, At(s), false, 0, Ground())).ToList(),
        [new StageRow(0, FlightStage.OnStand, At(0), StageBasis.Observed, At(0), 0)], []));

    private void Fill(params string[] ids)
    {
        using var store = FlightStore.Open(_folder.Db);
        foreach (var id in ids) Add(store, id);
    }

    private static void Sql(string path, string sql)
    {
        using var db = new SqliteConnection($"Data Source={path};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>Every row of every table, as text.</summary>
    private static List<string> Content(string path)
    {
        using var db = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        db.Open();
        List<string> All(string sql)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            using var row = command.ExecuteReader();
            List<string> rows = [];
            while (row.Read()) rows.Add(string.Join('|', Enumerable.Range(0, row.FieldCount).Select(i => Convert.ToString(row[i], System.Globalization.CultureInfo.InvariantCulture))));
            return rows;
        }
        return [.. All("PRAGMA user_version"), .. All("SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name").SelectMany(t => All($"SELECT '{t}', * FROM {t}"))];
    }

    /// <summary>Every file under the data folder with its bytes.</summary>
    private Dictionary<string, string> Files() => Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories)
        .ToDictionary(f => Path.GetRelativePath(_folder.Path, f), f => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))));

    /// <summary>A flight file that is no database any more, with a journal beside it, and one good backup of two flights.</summary>
    private byte[] Damage()
    {
        Fill("a", "b");
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        var bytes = File.ReadAllBytes(_folder.Db);
        new Random(1).NextBytes(bytes.AsSpan(0, 200));
        File.WriteAllBytes(_folder.Db, bytes);
        Assert.Equal("store-unreadable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
        // After that look: SQLite clears away a journal it can't use when it opens the file.
        File.WriteAllText(_folder.Db + "-journal", "a journal of the damaged file");
        return bytes;
    }

    [Fact]
    public void B1_a_copy_of_the_open_file_is_named_with_the_UTC_time_and_the_format()
    {
        using var store = FlightStore.Open(_folder.Db);
        Add(store, "a", 500);
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        Assert.Equal([First], Kept());
        Assert.Equal(Content(_folder.Db), Content(Path.Combine(Backups, First)));
        // The file is still the store's: it goes on being written.
        Add(store, "b");
        Assert.NotNull(store.Load("b"));
        Assert.Equal((At(0), 10), (Backup().List().Single().At, Backup().List().Single().Version));
    }

    [Fact]
    public void B2_a_copy_that_fails_its_check_is_deleted_and_the_earlier_ones_stay()
    {
        using (var store = FlightStore.Open(_folder.Db)) Add(store, "a", 20_000);
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        // A page in the middle of the track is lost; the file still opens and counts its flights.
        using (var file = File.OpenWrite(_folder.Db))
        {
            file.Position = file.Length / 2 / 4096 * 4096;
            file.Write(Enumerable.Repeat((byte)0xAA, 4096).ToArray());
        }
        using (FlightStore.Open(_folder.Db)) { }
        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(BackupResult.NotWhole, Backup().Make(Go));
        Assert.Equal([First], Kept());
        Assert.NotEmpty(_log);
    }

    [Fact]
    public void B3_the_newest_ten_are_kept_and_the_copy_from_before_an_upgrade_survives_twenty()
    {
        Fill("a");
        var upgrade = FlightStore.CopyOf(_folder.Db, 9);
        File.WriteAllText(upgrade, "the copy from before the upgrade");
        Directory.CreateDirectory(Backups);
        File.WriteAllText(Path.Combine(Backups, "mine.sqlite"), "the pilot's own");
        var backup = Backup();
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(BackupResult.Made, backup.Make(Go));
            _clock.Advance(TimeSpan.FromHours(1));
        }
        Assert.Equal(Enumerable.Range(10, 10).Select(h => At(h * 3600)), backup.List().Select(b => b.At).Order());
        Assert.Equal("the copy from before the upgrade", File.ReadAllText(upgrade));
        Assert.True(backup.UpgradeKept);
        Assert.Contains("mine.sqlite", Kept());

        // The one just made stays, also when the PC's clock went back; and one that fails takes none away.
        var early = new ManualClock();
        early.Advance(TimeSpan.FromDays(-30));
        Assert.Equal(BackupResult.Made, new StoreBackup(_folder.Db, early, _ => _free).Make(Go));
        Assert.Equal(10, backup.List().Count);
        Assert.Contains(backup.List(), b => b.At == At(0).AddDays(-30));
        var before = Kept();
        _free = 1;
        Assert.Equal(BackupResult.NoRoom, backup.Make(Go));
        Assert.Equal(before, Kept());
    }

    [Fact]
    public void B4_one_function_copies_the_flight_file()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "WayPoint.Core"))) root = root.Parent;
        var recording = Path.Combine(root!.FullName, "src", "WayPoint.Core", "Recording");
        string[] With(string words) => Directory.GetFiles(recording, "*.cs").Where(f => File.ReadAllText(f).Contains(words)).Select(f => Path.GetFileName(f)!).Order().ToArray();
        Assert.Equal(["StoreCopy.cs"], With("sqlite3_backup_init"));
        Assert.Empty(With("BackupDatabase"));
        Assert.Empty(With("File.Copy"));
        // The step to a newer format and the backup both call it.
        Assert.Equal(["FlightStore.cs", "StoreBackup.cs"], With("StoreCopy.Make("));
    }

    [Fact]
    public void B5_a_flight_that_begins_gives_the_copy_up_and_leaves_nothing_of_it()
    {
        Fill("a");
        Assert.Equal(BackupResult.Stopped, Backup().Make(() => true));
        Assert.Empty(Kept());
        // It begins once the copy is under way.
        var looks = 0;
        Assert.Equal(BackupResult.Stopped, Backup().Make(() => ++looks > 1));
        Assert.Empty(Kept());
    }

    [Fact]
    public void B5_a_save_while_a_copy_is_made_does_not_fail_and_the_copy_is_whole()
    {
        using var store = FlightStore.Open(_folder.Db);
        Add(store, "a", 150_000);
        var saves = 0;
        var result = Backup().Make(() =>
        {
            // Between two pieces of the copy, on the store's own connection.
            if (saves < 3) Add(store, $"late-{saves++}");
            return false;
        });
        Assert.Equal((BackupResult.Made, 3), (result, saves));
        Assert.Equal(4, StoreCopy.Check(Path.Combine(Backups, First)).Flights);
    }

    [Fact]
    public void B6_with_too_little_free_space_none_is_made()
    {
        Fill("a");
        _free = new FileInfo(_folder.Db).Length + StoreBackup.Spare - 1;
        Assert.Equal(BackupResult.NoRoom, Backup().Make(Go));
        Assert.Empty(Kept());
        _free++;
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        // A disk that does not say is tried.
        _free = null;
        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        Assert.Equal(2, Kept().Length);
    }

    [Fact]
    public void B7_and_X13_a_backup_takes_the_place_of_the_damaged_file_whose_journal_goes_with_it()
    {
        var damaged = Damage();
        var backup = Path.Combine(Backups, First);
        var was = File.ReadAllBytes(backup);
        Assert.Equal(RestoreResult.Restored, Backup().Restore(First, out _));
        Assert.Equal(Content(backup), Content(_folder.Db));
        // Copied, not moved; and the damaged file and its journal stand beside, as they were.
        Assert.Equal(was, File.ReadAllBytes(backup));
        var aside = _folder.Db + ".damaged-20260110T100000Z";
        Assert.Equal(damaged, File.ReadAllBytes(aside));
        Assert.Equal("a journal of the damaged file", File.ReadAllText(aside + "-journal"));
        Assert.False(File.Exists(_folder.Db + "-journal"));
        using var store = FlightStore.Open(_folder.Db);
        Assert.Equal(2, store.LoadCompleted("real").Count);
    }

    /// <summary>open: it throws at once. half: it wrote a journal first. empty: it opens without its flights.</summary>
    [Theory]
    [InlineData("open")]
    [InlineData("half")]
    [InlineData("empty")]
    public void X13_when_the_copy_does_not_open_the_main_file_is_back_byte_for_byte(string how)
    {
        var damaged = Damage();
        var before = Files();
        var opened = 0;
        var backup = Backup(path =>
        {
            opened++;
            // The copy is in the file's place by now.
            Assert.NotEqual(damaged, File.ReadAllBytes(path));
            if (how == "empty")
            {
                Sql(path, "DELETE FROM track_samples; DELETE FROM stage_changes; DELETE FROM flights;");
                return FlightStore.Open(path);
            }
            if (how == "half") File.WriteAllText(path + "-journal", "a journal of the copy");
            throw new StoreException("store-unreadable", "example");
        });
        for (var press = 1; press <= 2; press++)
        {
            Assert.Equal(RestoreResult.PutBack, backup.Restore(First, out _));
            Assert.Equal(press, opened);
            Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));
            Assert.Equal("a journal of the damaged file", File.ReadAllText(_folder.Db + "-journal"));
            // Nothing that was there is gone or changed.
            var after = Files();
            Assert.All(before, f => Assert.Equal(f.Value, after[f.Key]));
            Assert.DoesNotContain(after.Keys, k => k.Contains(".damaged-"));
        }
        // And the next one that opens is taken.
        Assert.Equal(RestoreResult.Restored, Backup().Restore(First, out _));
    }

    [Fact]
    public void X13_a_file_another_program_holds_is_left_as_it_is()
    {
        var damaged = Damage();
        using (new FileStream(_folder.Db, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.NotEqual(RestoreResult.Restored, Backup().Restore(First, out _));
        Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));
        Assert.Equal("a journal of the damaged file", File.ReadAllText(_folder.Db + "-journal"));
    }

    [Fact]
    public void X13_without_room_or_with_a_bad_backup_nothing_is_touched()
    {
        Damage();
        var before = Files();
        _free = 1;
        Assert.Equal(RestoreResult.NoRoom, Backup().Restore(First, out _));
        Assert.Equal(before, Files());
        _free = null;
        File.WriteAllText(Path.Combine(Backups, First), "not a database");
        before = Files();
        Assert.Equal(RestoreResult.NotWhole, Backup().Restore(First, out _));
        Assert.Equal(before, Files());
    }

    [Fact]
    public void X13_a_way_back_cut_off_in_the_middle_never_ends_in_a_new_empty_file()
    {
        Damage();
        // As Windows would leave it if the PC stopped between the two renames.
        File.Move(_folder.Db, _folder.Db + ".damaged-20260110T100000Z");
        Assert.Equal("store-unreadable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
        Assert.False(File.Exists(_folder.Db));
        // One that fails now leaves the place empty again, and one that opens fills it.
        Assert.Equal(RestoreResult.PutBack, Backup(_ => throw new StoreException("store-unreadable", "example")).Restore(First, out _));
        Assert.False(File.Exists(_folder.Db));
        Assert.Equal(RestoreResult.Restored, Backup().Restore(First, out _));
        using var store = FlightStore.Open(_folder.Db);
        Assert.Equal(2, store.LoadCompleted("real").Count);
    }

    [Fact]
    public void B7_a_backup_of_an_older_format_is_brought_up_to_date_and_leaves_the_upgrade_copy_alone()
    {
        Fill("a");
        Sql(_folder.Db, "DROP TABLE approaches; DROP TABLE briefings; PRAGMA user_version = 9;");
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        var name = Backup().List().Single().Name;
        Assert.EndsWith("-v9.sqlite", name);
        var upgrade = FlightStore.CopyOf(_folder.Db, 9);
        File.WriteAllText(upgrade, "the copy from the real upgrade");
        File.WriteAllText(_folder.Db, "damaged beyond reading");
        Assert.Equal(RestoreResult.Restored, Backup().Restore(name, out _));
        Assert.Equal("10", Content(_folder.Db)[0]);
        Assert.Equal("the copy from the real upgrade", File.ReadAllText(upgrade));
        Assert.Equal("9", Content(Path.Combine(Backups, name))[0]);
    }

    [Fact]
    public void B8_and_X12_only_a_checked_file_that_wayPoint_named_and_can_read_is_offered()
    {
        Fill("a", "b");
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        var good = Path.Combine(Backups, First);
        string Put(string name)
        {
            File.Copy(good, Path.Combine(Backups, name));
            return name;
        }
        // Not wayPoint's names, a newer format by its name, one by its content, one that is no database, and one cut short.
        var wrong = new List<string>
        {
            Put("waypoint-20270101T000000Z-v10.sqlite.old"), Put("other-20270101T000000Z-v10.sqlite"), Put("waypoint-20271301T000000Z-v10.sqlite"),
            Put("waypoint-20270101T000000Z-v11.sqlite"), Put("waypoint-20270102T000000Z-v10.sqlite"),
        };
        Sql(Path.Combine(Backups, wrong[4]), "PRAGMA user_version = 11;");
        wrong.Add("waypoint-20270103T000000Z-v10.sqlite");
        File.WriteAllText(Path.Combine(Backups, wrong[5]), "not a database");
        wrong.Add("waypoint-20270104T000000Z-v10.sqlite");
        File.WriteAllBytes(Path.Combine(Backups, wrong[6]), File.ReadAllBytes(good)[..20_000]);

        var offered = Backup().NewestGood()!;
        Assert.Equal((First, 2), (offered.File.Name, offered.Flights));
        var before = Files();
        foreach (var name in wrong.Concat([@"..\waypoint.sqlite", @"..\backups\" + First, "", First + "\n"]))
            Assert.NotEqual(RestoreResult.Restored, Backup().Restore(name, out _));
        Assert.Equal(before, Files());
        File.Delete(good);
        Assert.Null(Backup().NewestGood());
    }

    [Fact]
    public void X11_the_folder_holds_only_whole_copies_and_no_secret()
    {
        Fill("a");
        foreach (var secret in new[] { "pin.dat", "devices.dat", "fr24.dat", "settings.json" }) File.WriteAllText(Path.Combine(_folder.Path, secret), "example");
        Directory.CreateDirectory(Backups);
        // What a crash left of an earlier one.
        File.WriteAllText(Path.Combine(Backups, "waypoint-20260109T100000Z-v10.sqlite.part"), "half");
        File.WriteAllText(Path.Combine(Backups, "waypoint-20260109T100000Z-v10.sqlite.part-journal"), "half");
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        Assert.Equal([First], Kept());
    }

    [Fact]
    public void A_flight_that_ended_incomplete_asks_for_no_copy_and_none_is_made_during_one()
    {
        using var rig = new Rig();
        Assert.True(rig.Session.NothingRecorded);
        rig.Connect().Parked().Taxi();
        Assert.False(rig.Session.NothingRecorded);
        Assert.Null(rig.Session.TakeCompleted());
        rig.Climb().Level(5);
        Assert.Equal(CommandResult.Ok, rig.Session.End(rig.Id, At(rig.T)));
        // It is in the main file, and gets into the next copy.
        Assert.Null(rig.Session.TakeCompleted());
        Assert.True(rig.Session.NothingRecorded);
    }
}
