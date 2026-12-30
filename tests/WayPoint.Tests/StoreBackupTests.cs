using Microsoft.Data.Sqlite;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The copies of the flight file (B1 to B8) and the way back from one (X12, X13). All on temp folders.</summary>
public sealed class StoreBackupTests : IDisposable
{
    private static readonly string First = $"waypoint-20260110T100000Z-v{FlightStore.NewestVersion}.sqlite";
    private static readonly int Newer = FlightStore.NewestVersion + 1;
    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _log = [];
    private long? _free = 10_000_000_000;

    public void Dispose() => _folder.Dispose();

    private string Backups => Path.Combine(_folder.Path, "backups");
    private StoreBackup Backup(Func<string, IFlightStore>? open = null) => new(_folder.Db, _clock, _ => _free, _log.Add, open, rules: RealSources.Rules);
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
        Assert.Equal((At(0), FlightStore.NewestVersion), (Backup().List().Single().At, Backup().List().Single().Version));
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
        // It differs in one row: from when what was pressed may be missing in it.
        Assert.Equal([$"coaching|since|{FlightStore.FromBackup}|{At(0).ToUnixTimeMilliseconds()}|||"], Content(_folder.Db).Except(Content(backup)));
        Assert.Empty(Content(backup).Except(Content(_folder.Db)));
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
            Assert.Equal((RestoreResult.PutBack, (string?)null), (backup.Restore(First, out var kept), kept));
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

    /// <summary>journal: the PC stopped with only the journal moved aside. both: in the middle of Windows' own two renames.</summary>
    [Theory]
    [InlineData("journal")]
    [InlineData("both")]
    public void X13_a_swap_cut_off_by_a_crash_is_undone_at_the_next_start(string at)
    {
        var damaged = Damage();
        const string end = "20260110T100000Z";
        File.Copy(Path.Combine(Backups, First), _folder.Db + ".from-backup-" + end);
        File.Move(_folder.Db + "-journal", _folder.Db + ".damaged-" + end + "-journal");
        if (at == "both") File.Move(_folder.Db, _folder.Db + ".damaged-" + end);
        StoreBackup.UndoCutOff(_folder.Db);
        Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));
        Assert.Equal("a journal of the damaged file", File.ReadAllText(_folder.Db + "-journal"));
        Assert.Empty(Directory.GetFiles(_folder.Path, "*.damaged-*"));
        // The start itself does it too, and the backup is offered as before.
        File.Copy(Path.Combine(Backups, First), _folder.Db + ".from-backup-" + end);
        File.Move(_folder.Db, _folder.Db + ".damaged-" + end);
        Assert.Equal("store-unreadable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
        Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));
        Assert.Equal(RestoreResult.Restored, Backup().Restore(First, out _));
    }

    [Fact]
    public async Task X13_an_open_from_another_thread_in_the_middle_of_the_swap_waits_and_undoes_nothing()
    {
        var damaged = Damage();
        Task<FlightStore>? other = null;
        var backup = new StoreBackup(_folder.Db, _clock, _ => _free, _log.Add)
        {
            MidSwap = () =>
            {
                Assert.False(File.Exists(_folder.Db + "-journal"));
                using var begun = new ManualResetEventSlim();
                other = Task.Factory.StartNew(() => { begun.Set(); return FlightStore.Open(_folder.Db); }, TaskCreationOptions.LongRunning);
                Assert.True(begun.Wait(Hung));
                // Long enough for an open that does not wait to have done its harm.
                Assert.False(other.Wait(TimeSpan.FromMilliseconds(500)));
                Assert.False(File.Exists(_folder.Db + "-journal"));
                Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));
            },
        };
        Assert.Equal(RestoreResult.Restored, backup.Restore(First, out _));
        using var store = await other!.WaitAsync(Hung);
        Assert.Equal(2, store.LoadCompleted("real").Count);
        var aside = _folder.Db + ".damaged-20260110T100000Z";
        Assert.Equal(damaged, File.ReadAllBytes(aside));
        Assert.Equal("a journal of the damaged file", File.ReadAllText(aside + "-journal"));
    }

    [Fact]
    public void X13_a_finished_swap_is_not_undone_and_with_all_three_there_nothing_moves()
    {
        var damaged = Damage();
        Assert.Equal(RestoreResult.Restored, Backup().Restore(First, out _));
        var before = Files();
        StoreBackup.UndoCutOff(_folder.Db);
        Assert.Equal(before, Files());
        File.WriteAllBytes(_folder.Db + ".from-backup-20260110T100000Z", damaged);
        before = Files();
        StoreBackup.UndoCutOff(_folder.Db);
        Assert.Equal(before, Files());
    }

    [Fact]
    public void X13_an_undo_that_is_interrupted_is_finished_by_the_next_and_a_second_one_changes_nothing()
    {
        var damaged = Damage();
        const string end = "20260110T100000Z";
        var aside = _folder.Db + ".damaged-" + end;
        File.Copy(Path.Combine(Backups, First), _folder.Db + ".from-backup-" + end);
        File.Move(_folder.Db + "-journal", aside + "-journal");
        File.Move(_folder.Db, aside);
        // The file goes back, and its journal is held by another program: it is not opened without it.
        using (new FileStream(aside + "-journal", FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal("store-unavailable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
        Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));
        Assert.True(File.Exists(aside + "-journal"));
        Assert.True(File.Exists(_folder.Db + ".from-backup-" + end));
        StoreBackup.UndoCutOff(_folder.Db);
        Assert.Equal("a journal of the damaged file", File.ReadAllText(_folder.Db + "-journal"));
        Assert.Empty(Directory.GetFiles(_folder.Path, "*.from-backup-*"));
        var before = Files();
        StoreBackup.UndoCutOff(_folder.Db);
        Assert.Equal(before, Files());
    }

    [Fact]
    public void A_copy_that_was_not_used_goes_once_the_file_is_back_but_not_while_it_is_the_only_good_one()
    {
        Damage();
        var left = _folder.Db + ".from-backup-20260110T100000Z";
        var good = File.ReadAllBytes(Path.Combine(Backups, First));
        File.WriteAllBytes(left, good);
        File.WriteAllText(Path.Combine(Backups, First), "not a database");
        StoreBackup.UndoCutOff(_folder.Db);
        Assert.Equal(good, File.ReadAllBytes(left));
        File.WriteAllBytes(Path.Combine(Backups, First), good);
        StoreBackup.UndoCutOff(_folder.Db);
        Assert.False(File.Exists(left));
        // The same after a way back that failed.
        Assert.Equal(RestoreResult.PutBack, Backup(_ => throw new StoreException("store-unreadable", "example")).Restore(First, out _));
        Assert.Empty(Directory.GetFiles(_folder.Path, "*.from-backup-*"));
    }

    [Fact]
    public void The_backups_are_not_checked_again_until_one_changes_and_one_that_is_held_is_not_called_bad()
    {
        Fill("a");
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        var path = Path.Combine(Backups, First);
        File.WriteAllText(path, "not a database");
        int Said() => _log.Count(l => l.Contains("can't be used"));
        Assert.Null(Backup().NewestGood(out var unsure));
        Assert.Null(Backup().NewestGood());
        Assert.Equal((null, 1), (unsure, Said()));
        // Another file under the name is looked at; held by another program, it is neither good nor bad.
        File.Copy(_folder.Db, path, overwrite: true);
        File.Delete(_folder.Db);
        File.WriteAllText(_folder.Db + ".damaged-20260110T100000Z", "damaged");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(Backup().NewestGood(out unsure));
            Assert.NotNull(unsure);
            // No new, empty file is started on that.
            Assert.Equal("backups-unavailable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
            Assert.False(File.Exists(_folder.Db));
            // And they are left alone for a minute. The open above went by the PC's own clock, so this one's minute begins here.
            Assert.Null(Backup().NewestGood());
            var said = Said();
            _clock.Advance(StoreBackup.LookAgain - TimeSpan.FromSeconds(1));
            Assert.Null(Backup().NewestGood(out unsure));
            Assert.NotNull(unsure);
            Assert.Equal(said, Said());
        }
        _clock.Advance(StoreBackup.LookAgain);
        Assert.Equal(1, Backup().NewestGood()!.Flights);
    }

    [Fact]
    public void A_folder_that_cannot_be_listed_is_not_an_empty_one_and_the_reason_is_logged_once()
    {
        Fill("a");
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        File.Move(_folder.Db, _folder.Db + ".damaged-20260110T100000Z");
        var folder = new DirectoryInfo(Backups);
        var rule = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.ListDirectory, System.Security.AccessControl.AccessControlType.Deny);
        var access = folder.GetAccessControl();
        access.AddAccessRule(rule);
        folder.SetAccessControl(access);
        using var store = new ReopeningStore(() => FlightStore.Open(_folder.Db), _log.Add);
        try
        {
            for (var at = 0; at < 60; at += 10) Assert.False(store.TryOpen(At(at)));
            Assert.Equal("backups-unavailable", store.Problem);
            Assert.False(File.Exists(_folder.Db));
            Assert.Contains("UnauthorizedAccessException", Assert.Single(_log, l => l.Contains("backups-unavailable")));
        }
        finally
        {
            access.RemoveAccessRule(rule);
            folder.SetAccessControl(access);
        }
        // It can be listed again: the backup is offered.
        Assert.False(store.TryOpen(At(60)));
        Assert.Equal("store-unreadable", store.Problem);
    }

    [Fact]
    public async Task X13_an_open_after_the_copy_is_made_does_not_remove_it()
    {
        Damage();
        Task? other = null;
        var backup = new StoreBackup(_folder.Db, _clock, _ => _free, _log.Add)
        {
            MidCopy = () =>
            {
                using var begun = new ManualResetEventSlim();
                other = Task.Factory.StartNew(() => { begun.Set(); StoreBackup.UndoCutOff(_folder.Db); }, TaskCreationOptions.LongRunning);
                Assert.True(begun.Wait(Hung));
                Assert.False(other.Wait(TimeSpan.FromMilliseconds(500)));
                Assert.Single(Directory.GetFiles(_folder.Path, "*.from-backup-*"));
            },
        };
        Assert.Equal(RestoreResult.Restored, backup.Restore(First, out _));
        await other!.WaitAsync(Hung);
        using var store = FlightStore.Open(_folder.Db);
        Assert.Equal(2, store.LoadCompleted("real").Count);
    }

    /// <summary>SQLite takes back what the journal says was cut off: only if the start gives the file its journal again.</summary>
    [Fact]
    public void X13_a_real_journal_moved_aside_is_used_again_at_the_next_start()
    {
        using (var store = FlightStore.Open(_folder.Db)) foreach (var id in new[] { "a", "b" }) Add(store, id, 5000);
        var whole = File.ReadAllBytes(_folder.Db);
        // A save cut off by a crash: half of it is in the file, and the journal knows what stood there.
        string copy = _folder.Db + ".crashed", end = "20260110T100000Z";
        using (var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA cache_size = 1; PRAGMA cache_spill = 1; BEGIN IMMEDIATE; DELETE FROM stage_changes; DELETE FROM track_samples; DELETE FROM flights;";
            command.ExecuteNonQuery();
            foreach (var side in new[] { "", "-journal" })
            {
                using var from = new FileStream(_folder.Db + side, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var to = File.Create(copy + side);
                from.CopyTo(to);
            }
        }
        Assert.NotEqual(whole, File.ReadAllBytes(copy));
        File.Move(copy, _folder.Db, overwrite: true);
        File.WriteAllText(_folder.Db + ".from-backup-" + end, "the copy that was to take its place");
        File.Move(copy + "-journal", _folder.Db + ".damaged-" + end + "-journal");
        using var again = FlightStore.Open(_folder.Db);
        Assert.Equal(2, again.LoadCompleted("real").Count);
        Assert.Equal(5000, again.LoadTrack("a").Count);
        Assert.False(File.Exists(_folder.Db + ".damaged-" + end + "-journal"));
    }

    [Fact]
    public void X13_when_the_file_cannot_be_put_back_its_name_is_told_and_the_next_start_puts_it_back()
    {
        var damaged = Damage();
        FileStream? held = null;
        var backup = Backup(_ =>
        {
            // Another program takes hold of the damaged file, so it can't be renamed back.
            held = new FileStream(_folder.Db + ".damaged-20260110T100000Z", FileMode.Open, FileAccess.Read, FileShare.Read);
            throw new StoreException("store-unreadable", "example");
        });
        Assert.Equal(RestoreResult.Stuck, backup.Restore(First, out var kept));
        held!.Dispose();
        Assert.Equal("waypoint.sqlite.damaged-20260110T100000Z", kept);
        Assert.Equal(damaged, File.ReadAllBytes(Path.Combine(_folder.Path, kept!)));
        Assert.Equal("store-unreadable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
        Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));
    }

    [Fact]
    public void A_damaged_file_of_long_ago_does_not_stop_a_new_one_when_no_backup_can_be_offered()
    {
        Damage();
        Assert.Equal(RestoreResult.Restored, Backup().Restore(First, out _));
        using (var store = FlightStore.Open(_folder.Db)) Assert.Null(store.StartedBeside);
        // Later the flight file goes missing. While there is a backup it is offered.
        File.Delete(_folder.Db);
        Assert.Equal("store-unreadable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
        Assert.False(File.Exists(_folder.Db));
        Directory.Delete(Backups, true);
        using (var store = FlightStore.Open(_folder.Db)) Assert.Equal("waypoint.sqlite.damaged-20260110T100000Z", store.StartedBeside);
        using (var store = FlightStore.Open(_folder.Db)) Assert.Null(store.StartedBeside);
    }

    [Fact]
    public void A_backup_holds_no_real_world_rows_nor_their_traces_and_the_way_back_works_without_them()
    {
        const string old = "TRACE-OF-AN-OLD-ANSWER", raw = "TRACE-OF-AN-ANSWER", number = "TRACE-NUMBER";
        var comparison = new WayPoint.Core.RealWorld.RealComparisonRecord([new("airTime", "4 min shorter")], At(9));
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            foreach (var id in new[] { "a", "b" }) Add(store, id);
            // One the flight file has dropped already, and one it still holds.
            store.SaveReal("a", "fr24", "track", string.Concat(Enumerable.Repeat(old, 2000)), null, At(0).AddDays(-40));
            store.SaveReal("a", "fr24", "light", raw, null, At(0));
            Assert.Equal(1, store.PurgeReal(At(0)));
            store.SaveCall("fr24", "light", 1, At(0));
            store.SaveTwin("a", new(At(0), "fr24", "found", null, number, "XTWN", new(2026, 1, 9), "XEXA-XEXB", false, false, true, 1, comparison));
            store.SaveTwin("b", new(At(0), "adsblol", "route", null, "WPT101", "XTWN", null, "XEXA-XEXB", false, true, false, 0, null));
        }
        var main = File.ReadAllBytes(_folder.Db);
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        Assert.Equal(main, File.ReadAllBytes(_folder.Db));
        var bytes = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(Backups, First)));
        Assert.All(new[] { old, raw, number }, trace => Assert.DoesNotContain(trace, bytes));
        Assert.Single(Kept());

        File.WriteAllText(_folder.Db, "damaged beyond reading");
        Assert.Equal(RestoreResult.Restored, Backup().Restore(First, out _));
        using var again = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        Assert.Null(again.LoadReal("a", "light"));
        var twin = again.LoadTwin("a")!;
        Assert.Equal((null, null, null, "XEXA-XEXB", "4 min shorter"), (twin.Number, twin.Type, twin.Day, twin.Route, twin.Comparison!.Lines.Single().Words));
        Assert.Equal("WPT101", again.LoadTwin("b")!.Number);
        Assert.Equal(2, again.LoadCompleted("real").Count);
    }

    [Fact]
    public void Rows_the_flight_file_dropped_before_leave_no_trace_in_a_backup()
    {
        const string old = "TRACE-OF-AN-OLD-ANSWER";
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            Add(store, "a");
            store.SaveReal("a", "fr24", "track", string.Concat(Enumerable.Repeat(old, 2000)), null, At(0).AddDays(-40));
            Assert.Equal(1, store.PurgeReal(At(0)));
        }
        // Every table is empty: only the free pages may tell of it. Plant it there, whatever this SQLite clears by itself.
        Sql(_folder.Db, $"PRAGMA secure_delete = OFF; CREATE TABLE gone (body TEXT); INSERT INTO gone VALUES (replace(hex(zeroblob(4000)), '00', '{old}')); DROP TABLE gone;");
        static string Text(string path) => System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path));
        Assert.Contains(old, Text(_folder.Db));
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        Assert.DoesNotContain(old, Text(Path.Combine(Backups, First)));
    }

    [Fact]
    public void B5_a_flight_that_begins_while_the_copy_is_rebuilt_gives_it_up()
    {
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            Add(store, "a", 100_000);
            store.SaveCall("fr24", "light", 1, At(0));
        }
        // Only what is asked while the copy is rebuilt counts.
        var during = 0;
        Assert.Equal(BackupResult.Stopped, Backup().Make(() => new System.Diagnostics.StackTrace().ToString().Contains("DropRaw") && ++during > 3));
        // SQLite may ask once more on its way out, but does not go on.
        Assert.InRange(during, 4, 8);
        Assert.Empty(Kept());
    }

    private const string Trace = "TRACE-NUMBER";
    private static readonly string OldBackup = $"waypoint-20251201T100000Z-v{FlightStore.NewestVersion}.sqlite";

    private static string Text(string path) => System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path));

    /// <summary>A copy as a wayPoint from before the rule left it, with two flights: a backup, or one from before a format upgrade.</summary>
    private string OldCopy(bool backup, bool answers = true, string more = "")
    {
        if (!File.Exists(_folder.Db))
            using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
            {
                Add(store, "a", 2000);
                Add(store, "b");
                if (answers)
                {
                    store.SaveTwin("a", new(At(0), "fr24", "found", null, Trace, "A320", new(2026, 1, 9), "XEXA-XEXB", false, false, true, 1, null, new(2026, 1, 10)));
                    store.SaveReal("a", "fr24", "light", $$"""{"Flight":"{{Trace}}"}""", null, At(0));
                }
            }
        Directory.CreateDirectory(Backups);
        var path = backup ? Path.Combine(Backups, OldBackup) : FlightStore.CopyOf(_folder.Db, 9);
        File.Copy(_folder.Db, path);
        Sql(path, "PRAGMA application_id = 0;" + (backup ? "" : OldBooks.Back(9)) + more);
        return path;
    }

    private static readonly DateTime Long = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void F1_R2_and_R3_an_old_copy_loses_the_answers_and_nothing_else_and_is_written_once(bool backup)
    {
        var path = OldCopy(backup);
        // What a run cut off left beside it is no hindrance.
        File.WriteAllText(path + ".part", "cut off");
        var before = Content(path).Where(l => !l.StartsWith("real_")).ToList();
        Assert.Contains(Trace, Text(path));
        Assert.Equal(new ClearedCopies(1, 0, false), Backup().ClearOld(Go));
        Assert.DoesNotContain(Trace, Text(path));
        Assert.Equal(before, Content(path).Where(l => !l.StartsWith("real_")));
        Assert.False(File.Exists(path + ".part"));
        Assert.Equal(backup, _log.Contains("Backup: 1 not yet checked for real-world details."));
        // It is still the way back.
        using (var back = FlightStore.Open(path, copyFirst: false, rules: RealSources.Rules))
            Assert.Equal((2, 2000, "found", null), (back.LoadCompleted("real").Count, back.LoadTrack("a").Count, back.LoadTwin("a")!.Outcome, back.LoadTwin("a")!.Number));
        File.SetLastWriteTimeUtc(path, Long);
        Assert.Equal(new ClearedCopies(0, 0, false), Backup().ClearOld(Go));
        Assert.Equal(Long, File.GetLastWriteTimeUtc(path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void F1_R3_an_old_copy_with_nothing_to_drop_is_marked_and_then_only_read(bool backup)
    {
        var path = OldCopy(backup, answers: false);
        // No free page either, where a dropped row may still stand.
        Sql(path, "VACUUM;");
        var before = Content(path);
        Assert.Equal(new ClearedCopies(0, 0, false), Backup().ClearOld(Go));
        Assert.Equal(before, Content(path));
        File.SetLastWriteTimeUtc(path, Long);
        var files = Files();
        Assert.Equal(new ClearedCopies(0, 0, false), Backup().ClearOld(Go));
        Assert.Equal(files, Files());
        Assert.Equal(Long, File.GetLastWriteTimeUtc(path));
    }

    /// <summary>The triggers make the new copy lose what the old one has, once its raw rows are dropped.</summary>
    [Theory]
    [InlineData(false, "DELETE FROM flights WHERE id = 'b'")]
    [InlineData(true, "DELETE FROM flights WHERE id = 'b'")]
    [InlineData(false, "UPDATE flights SET id = 'c' WHERE id = 'b'")]
    [InlineData(true, "UPDATE flights SET id = 'c' WHERE id = 'b'")]
    [InlineData(false, "DELETE FROM track_samples WHERE seq = 1")]
    [InlineData(true, "DELETE FROM track_samples WHERE seq = 1")]
    [InlineData(false, "DELETE FROM real_twins WHERE flight_id = 'a'")]
    [InlineData(true, "DELETE FROM real_twins WHERE flight_id = 'a'")]
    public void F1_R1_a_new_copy_that_lacks_something_leaves_the_old_one_byte_for_byte(bool backup, string loses)
    {
        var path = OldCopy(backup, more: $"CREATE TRIGGER loses AFTER DELETE ON real_world BEGIN {loses}; END;");
        var files = Files();
        Assert.Equal(new ClearedCopies(0, 1, false), Backup().ClearOld(Go));
        Assert.Equal(files, Files());
        Assert.DoesNotContain(_log, l => l.Contains(_folder.Path) || l.Contains(".sqlite"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void F1_R1_a_copy_with_a_damaged_page_or_of_another_version_than_its_name_or_without_room_stays_byte_for_byte(bool backup)
    {
        var path = OldCopy(backup);
        var good = File.ReadAllBytes(path);
        void Stays()
        {
            var files = Files();
            Assert.Equal(new ClearedCopies(0, 1, false), Backup().ClearOld(Go));
            Assert.Equal(files, Files());
        }
        _free = good.Length - 1;
        Stays();
        _free = null;
        Sql(path, "PRAGMA user_version = 8;");
        Stays();
        var broken = good.ToArray();
        broken.AsSpan(good.Length / 2 / 4096 * 4096, 4096).Fill(0xAA);
        File.WriteAllBytes(path, broken);
        Stays();
        File.WriteAllText(path, "not a database");
        Stays();
        // One that fails does not keep the others.
        var other = OldCopy(!backup);
        Assert.Equal(new ClearedCopies(1, 1, false), Backup().ClearOld(Go));
        Assert.DoesNotContain(Trace, Text(other));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void F1_R1_at_every_moment_until_the_new_copy_takes_its_place_the_old_one_is_whole(bool backup)
    {
        var path = OldCopy(backup);
        var old = File.ReadAllBytes(path);
        var looks = 0;
        Assert.Equal(new ClearedCopies(1, 0, false), Backup().ClearOld(() =>
        {
            looks++;
            Assert.Equal(old, RealAnswersTests.Raw(path));
            return false;
        }));
        Assert.True(looks > 3);
        // Given up at each of those moments, it leaves the old one, and nothing beside it.
        File.WriteAllBytes(path, old);
        var files = Files();
        for (var at = 1; at <= looks; at++)
        {
            var n = 0;
            Assert.Equal(new ClearedCopies(0, 0, true), Backup().ClearOld(() => ++n >= at));
            Assert.Equal(files, Files());
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("DELETE FROM real_world;")]
    [InlineData("DELETE FROM real_world; UPDATE real_twins SET body = 'TRACE-NUMBER cut off';")]
    public void F1_a_marked_copy_that_holds_an_answer_all_the_same_is_cleared_once(string but)
    {
        var path = OldCopy(backup: true, more: "PRAGMA application_id = 1464878406;" + but);
        Assert.Equal(new ClearedCopies(1, 0, false), Backup().ClearOld(Go));
        Assert.DoesNotContain(Trace, Text(path));
        var files = Files();
        Assert.Equal(new ClearedCopies(0, 0, false), Backup().ClearOld(Go));
        Assert.Equal(files, Files());
    }

    [Fact]
    public void F1_a_new_backup_and_the_copy_from_before_an_upgrade_bear_the_mark_and_are_not_written_again()
    {
        OldCopy(backup: false);
        File.Delete(FlightStore.CopyOf(_folder.Db, 9));
        Sql(_folder.Db, OldBooks.Back(9) + "PRAGMA application_id = 0;");
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        FlightStore.Open(_folder.Db, rules: RealSources.Rules).Dispose();
        Assert.True(Backup().UpgradeKept);
        var files = Files();
        Assert.Equal(new ClearedCopies(0, 0, false), Backup().ClearOld(Go));
        Assert.Equal(files, Files());
        Assert.DoesNotContain(_log, l => l.Contains("not yet checked"));
    }

    [Fact]
    public void F1_damaged_files_copies_of_a_newer_wayPoint_and_the_pilot_s_own_are_left_alone()
    {
        var path = OldCopy(backup: true);
        foreach (var name in new[] { "waypoint.sqlite.damaged-20250101T100000Z", $"waypoint.version-{Newer}.sqlite", "waypoint.version-mine.sqlite", "backups/mine.sqlite", $"backups/waypoint-20251201T100000Z-v{Newer}.sqlite" })
            File.Copy(path, Path.Combine(_folder.Path, name));
        File.Delete(path);
        var files = Files();
        Assert.Equal(new ClearedCopies(0, 0, false), Backup().ClearOld(Go));
        Assert.Equal(files, Files());
    }

    [Fact]
    public void F1_a_backup_waits_while_an_old_copy_is_written_once_more()
    {
        var path = OldCopy(backup: true);
        var backup = Backup();
        Task<BackupResult>? made = null;
        var looks = 0;
        Assert.Equal(new ClearedCopies(1, 0, false), backup.ClearOld(() =>
        {
            // The second look is within the copy.
            if (++looks == 2) made = Task.Factory.StartNew(() => backup.Make(Go), TaskCreationOptions.LongRunning);
            if (looks == 3) Assert.False(made!.Wait(300));
            return false;
        }));
        Assert.Equal(BackupResult.Made, made!.Result);
        Assert.Equal([OldBackup, First], Kept());
        Assert.DoesNotContain(Trace, Text(path));
    }

    [Fact]
    public void B6_a_copy_that_is_rebuilt_needs_its_size_once_more_where_SQLite_builds_it()
    {
        using (var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules))
        {
            Add(store, "a");
            store.SaveCall("fr24", "light", 1, At(0));
        }
        var size = new FileInfo(_folder.Db).Length;
        _free = 2 * size + StoreBackup.Spare - 1;
        Assert.Equal(BackupResult.NoRoom, Backup().Make(Go));
        _free++;
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        // On another disk each needs its own.
        var elsewhere = Path.GetPathRoot(_folder.Db) == @"Q:\" ? @"R:\Temp" : @"Q:\Temp";
        long there = size + StoreBackup.Spare - 1;
        StoreBackup Two() => new(_folder.Db, _clock, p => p.StartsWith(elsewhere) ? there : size + StoreBackup.Spare, temp: elsewhere);
        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(BackupResult.NoRoom, Two().Make(Go));
        there++;
        Assert.Equal(BackupResult.Made, Two().Make(Go));
    }

    [Fact]
    public void X13_without_a_flight_file_a_backup_that_fails_leaves_the_place_empty()
    {
        Damage();
        File.Move(_folder.Db, _folder.Db + ".damaged-20260109T100000Z");
        File.Delete(_folder.Db + "-journal");
        // One that fails now leaves the place empty again, and one that opens fills it.
        Assert.Equal(RestoreResult.PutBack, Backup(_ => throw new StoreException("store-unreadable", "example")).Restore(First, out _));
        Assert.False(File.Exists(_folder.Db));
        Assert.Equal(RestoreResult.Restored, Backup().Restore(First, out _));
        using var store = FlightStore.Open(_folder.Db);
        Assert.Equal(2, store.LoadCompleted("real").Count);
    }

    [Theory]
    [MemberData(nameof(GapsTests.Older), MemberType = typeof(GapsTests))]
    public void B7_a_backup_of_an_older_format_is_brought_up_to_date_and_leaves_the_upgrade_copy_alone(int version)
    {
        Fill("a");
        Sql(_folder.Db, OldBooks.Back(version));
        Assert.Equal(BackupResult.Made, Backup().Make(Go));
        var name = Backup().List().Single().Name;
        Assert.EndsWith($"-v{version}.sqlite", name);
        var upgrade = FlightStore.CopyOf(_folder.Db, version);
        File.WriteAllText(upgrade, "the copy from the real upgrade");
        File.WriteAllText(_folder.Db, "damaged beyond reading");
        Assert.Equal(RestoreResult.Restored, Backup().Restore(name, out _));
        Assert.Equal(OldBooks.Newest, Content(_folder.Db)[0]);
        using (var store = FlightStore.Open(_folder.Db)) Assert.Equal(At(0), store.LoadSince(FlightStore.FromBackup));
        Assert.Equal("the copy from the real upgrade", File.ReadAllText(upgrade));
        Assert.Equal($"{version}", Content(Path.Combine(Backups, name))[0]);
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
            Put($"waypoint-20270101T000000Z-v{FlightStore.NewestVersion}.sqlite.old"), Put($"other-20270101T000000Z-v{FlightStore.NewestVersion}.sqlite"), Put($"waypoint-20271301T000000Z-v{FlightStore.NewestVersion}.sqlite"),
            Put($"waypoint-20270101T000000Z-v{Newer}.sqlite"), Put($"waypoint-20270102T000000Z-v{FlightStore.NewestVersion}.sqlite"),
        };
        Sql(Path.Combine(Backups, wrong[4]), $"PRAGMA user_version = {Newer};");
        wrong.Add($"waypoint-20270103T000000Z-v{FlightStore.NewestVersion}.sqlite");
        File.WriteAllText(Path.Combine(Backups, wrong[5]), "not a database");
        wrong.Add($"waypoint-20270104T000000Z-v{FlightStore.NewestVersion}.sqlite");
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
        File.WriteAllText(Path.Combine(Backups, $"waypoint-20260109T100000Z-v{FlightStore.NewestVersion}.sqlite.part"), "half");
        File.WriteAllText(Path.Combine(Backups, $"waypoint-20260109T100000Z-v{FlightStore.NewestVersion}.sqlite.part-journal"), "half");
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
