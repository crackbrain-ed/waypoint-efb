using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Recording;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The backups in the running program: when one is made, what the page is told, and who may press.</summary>
public sealed class BackupHostTests : IDisposable
{
    private static readonly string[] Presses = ["/api/backup/switch", "/api/backup/again", "/api/backup/leave", "/api/backup/use", "/api/backup/folder"];
    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();
    private Func<long?> _free = () => null;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _said = new();

    public void Dispose() => _folder.Dispose();

    private string Backups => Path.Combine(_folder.Path, "backups");
    private string[] Kept() => Directory.Exists(Backups) ? Directory.GetFiles(Backups).Select(f => Path.GetFileName(f)!).Order().ToArray() : [];
    private StoreBackup Backup(TempFolder folder) => new(folder.Db, _clock, _ => _free(), _said.Enqueue);

    /// <summary>The store as the program opens it: one that can't be read stays closed.</summary>
    private static ReopeningStore Reopening(TempFolder folder)
    {
        var store = new ReopeningStore(() => FlightStore.Open(folder.Db));
        store.TryOpen(At(0));
        return store;
    }

    private Task<Host> Start(PumpedSource? source = null, string? pin = null) =>
        Host.Start(source is null ? new QuietSource() : source, folder: _folder, pin: pin, store: Reopening, backup: Backup);

    private static Task<JsonElement> Fly(Host host, PumpedSource source) => host.Fly(source, Example(), s => s.GetProperty("flight").ValueKind != JsonValueKind.Null
        && s.GetProperty("flight").GetProperty("status").GetString() == "completed" && s.GetProperty("recorder").GetProperty("state").GetString() == "idle");

    private static JsonElement? Notice(JsonElement state) => state.TryGetProperty("backup", out var b) ? b : null;
    private static async Task<JsonElement> View(Host host) => await host.Http.GetFromJsonAsync<JsonElement>("/api/backup");

    /// <summary>A flight file with two flights that can't be read any more, and a good backup of them.</summary>
    private byte[] Damage()
    {
        using (var store = FlightStore.Open(_folder.Db))
            foreach (var id in new[] { "a", "b" })
                store.Save(new(new StoredFlight { Id = id, Source = "replay", StartedAt = At(0), EndedAt = At(9), Status = FlightStatus.Completed }, [], [], []));
        Assert.Equal(BackupResult.Made, Backup(_folder).Make(() => false));
        var bytes = File.ReadAllBytes(_folder.Db);
        new Random(1).NextBytes(bytes.AsSpan(0, 200));
        File.WriteAllBytes(_folder.Db, bytes);
        return bytes;
    }

    [Fact]
    public async Task B1_and_B5_a_completed_flight_is_copied_once_and_the_session_goes_on_meanwhile()
    {
        var source = new PumpedSource();
        using var hold = new ManualResetEventSlim();
        using var asked = new ManualResetEventSlim();
        var looks = 0;
        // Longer than Round waits, so a copy on the worker's thread is seen.
        _free = () => { Interlocked.Increment(ref looks); asked.Set(); hold.Wait(2 * Hung); return null; };
        await using var host = await Start(source);
        await Fly(host, source);
        Assert.True(asked.Wait(Hung));
        // The copy is held up, and the worker answers: it is not on its thread.
        await host.State();
        Assert.Equal("making", (await View(host)).GetProperty("state").GetString());
        hold.Set();
        await host.Backups!.Settled;
        Assert.Equal([$"waypoint-20260110T100000Z-v{FlightStore.NewestVersion}.sqlite"], Kept());
        Assert.Equal(1, Backup(_folder).NewestGood()!.Flights);
        await host.State();
        await host.Backups.Settled;
        // Not once during the flight, and once after it.
        Assert.Equal(1, looks);
        var view = await View(host);
        Assert.Equal((true, "idle", 1), (view.GetProperty("on").GetBoolean(), view.GetProperty("state").GetString(), view.GetProperty("kept").GetInt32()));
        Assert.Null(Notice(await host.State()));
    }

    [Fact]
    public async Task B6_too_little_space_is_said_once_and_try_again_makes_the_copy()
    {
        var source = new PumpedSource();
        _free = () => 1;
        await using var host = await Start(source);
        await Fly(host, source);
        var said = Notice(await host.Until(s => Notice(s) is not null))!.Value;
        Assert.Equal(("failed", "noRoom"), (said.GetProperty("state").GetString(), said.GetProperty("why").GetString()));
        await host.Ok("/api/backup/leave");
        Assert.Null(Notice(await host.State()));
        // Still full: Settings says it, the pages don't once more.
        await host.Ok("/api/backup/again");
        await host.State();
        await host.Backups!.Settled;
        Assert.Null(Notice(await host.State()));
        Assert.Equal("noRoom", (await View(host)).GetProperty("notice").GetProperty("why").GetString());
        Assert.Empty(Kept());
        _free = () => null;
        await host.Ok("/api/backup/again");
        await host.State();
        await host.Backups.Settled;
        Assert.Single(Kept());
        Assert.False((await View(host)).TryGetProperty("notice", out var left) && left.ValueKind != JsonValueKind.Null);
        var (status, refused) = await host.Post("/api/backup/again");
        Assert.Equal((HttpStatusCode.Conflict, "backup-changed"), (status, refused.Code()));
    }

    [Fact]
    public async Task Switched_off_no_copy_is_made()
    {
        var source = new PumpedSource();
        await using var host = await Start(source);
        Assert.False((await host.Ok("/api/backup/switch", new { on = false })).GetProperty("on").GetBoolean());
        await Fly(host, source);
        await host.State();
        await host.Backups!.Settled;
        Assert.Empty(Kept());
        Assert.False(host.Setup.Settings.BackUp);
    }

    /// <summary>A flight file with one completed flight, ended then.</summary>
    private void Flown(DateTimeOffset ended, FlightStatus status = FlightStatus.Completed, string id = "a")
    {
        using var store = FlightStore.Open(_folder.Db);
        store.Save(new(new StoredFlight { Id = id, Source = "replay", StartedAt = ended.AddHours(-1), EndedAt = ended, Status = status }, [], [], []));
    }

    /// <summary>A start of the program, until every copy it makes by itself is made.</summary>
    private async Task StartAndClose(PumpedSource? source = null)
    {
        await using var host = await Start(source);
        await Quiet(host);
        Assert.Null(Notice(await host.State()));
        Assert.Equal("idle", (await View(host)).GetProperty("state").GetString());
    }

    /// <summary>Two turns: one that may begin a copy, and one more after it.</summary>
    private static async Task Quiet(Host host)
    {
        for (var turn = 0; turn < 2; turn++)
        {
            await host.Command((_, _) => true);
            await host.State();
            await host.Backups!.Settled;
        }
    }

    [Fact]
    public async Task B3_a_copy_given_up_as_wayPoint_closes_is_made_at_the_next_start()
    {
        var source = new PumpedSource();
        using var hold = new ManualResetEventSlim();
        using var asked = new ManualResetEventSlim();
        _free = () => { asked.Set(); hold.Wait(2 * Hung); return null; };
        await using (var host = await Start(source))
        {
            await Fly(host, source);
            Assert.True(asked.Wait(Hung));
            var closing = host.Backups!.DisposeAsync().AsTask();
            hold.Set();
            await closing;
        }
        Assert.Empty(Kept());
        _free = () => null;
        // The next start is after the flight.
        _clock.Advance(source.Hand.GetUtcNow() - _clock.GetUtcNow());
        await StartAndClose();
        var kept = Assert.Single(Kept());
        Assert.Equal(1, Backup(_folder).NewestGood()!.Flights);
        _clock.Advance(TimeSpan.FromHours(1));
        await StartAndClose();
        Assert.Equal([kept], Kept());
    }

    [Fact]
    public async Task F1_closing_gives_a_backup_up_also_while_an_old_copy_waits_for_it_and_it_is_still_owed()
    {
        var old = $"waypoint-20251201T100000Z-v{FlightStore.NewestVersion}.sqlite";
        using (var other = new TempFolder())
        {
            FlightStore.Open(other.Db).Dispose();
            using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={other.Db};Pooling=False"))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "PRAGMA application_id = 0";
                command.ExecuteNonQuery();
            }
            Directory.CreateDirectory(Backups);
            File.Copy(other.Db, Path.Combine(Backups, old));
        }
        var source = new PumpedSource();
        using var hold = new ManualResetEventSlim();
        using var asked = new ManualResetEventSlim();
        _free = () => { asked.Set(); hold.Wait(2 * Hung); return null; };
        await using (var host = await Start(source))
        {
            await Fly(host, source);
            Assert.True(asked.Wait(Hung));
            // The old copy waits for the backup now.
            host.RealWorld.Start();
            Assert.True(SpinWait.SpinUntil(() => _said.Contains("Backup: 1 not yet checked for real-world details."), Hung));
            var closing = RealWorldService.EndAsync(host.Backups!, host.RealWorld);
            hold.Set();
            await closing;
        }
        Assert.Equal([old], Kept());
        _free = () => null;
        _clock.Advance(source.Hand.GetUtcNow() - _clock.GetUtcNow());
        await StartAndClose();
        Assert.Equal(2, Kept().Length);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(0.9, false)]
    [InlineData(-60, false)]
    public async Task B3_a_copy_is_owed_only_for_a_flight_that_ended_after_the_newest_backup(double after, bool owed)
    {
        Flown(At(after));
        Assert.Equal(BackupResult.Made, Backup(_folder).Make(() => false));
        _clock.Advance(TimeSpan.FromHours(1));
        await StartAndClose();
        Assert.Equal(owed ? 2 : 1, Kept().Length);
    }

    [Theory]
    [InlineData(FlightStatus.Completed, 1)]
    [InlineData(FlightStatus.Incomplete, 0)]
    public async Task B3_without_any_backup_one_is_owed_for_a_completed_flight(FlightStatus status, int copies)
    {
        Flown(At(-60), status);
        await StartAndClose();
        Assert.Equal(copies, Kept().Length);
    }

    [Fact]
    public async Task B3_switched_off_nothing_is_owed()
    {
        await using (var host = await Start()) await host.Ok("/api/backup/switch", new { on = false });
        Flown(At(-60));
        await StartAndClose();
        Assert.Empty(Kept());
    }

    [Fact]
    public async Task B3_no_owed_copy_is_made_while_a_flight_waits_for_its_answer()
    {
        Flown(At(-7200));
        using (var store = FlightStore.Open(_folder.Db))
            store.Save(new(new StoredFlight { Id = "b", Source = "replay", StartedAt = At(-60), Status = FlightStatus.Interrupted, InterruptedAt = At(-30) }, [], [], []));
        await using var host = await Start();
        await Quiet(host);
        Assert.Equal("b", host.Latest.Flight?.Id);
        Assert.Empty(Kept());
    }

    [Fact]
    public async Task B3_R1_a_clock_set_back_makes_no_copy_at_every_start()
    {
        // The newest backup is dated in the future.
        Flown(At(-60));
        _clock.SetWall(At(0).AddDays(2));
        Assert.Equal(BackupResult.Made, Backup(_folder).Make(() => false));
        _clock.SetWall(At(0));
        await StartAndClose();
        var future = Assert.Single(Kept());

        // The newest flight is, and the one copy made since is older than it.
        File.Delete(Path.Combine(Backups, future));
        Flown(At(7200), id: "b");
        Assert.Equal(BackupResult.Made, Backup(_folder).Make(() => false));
        for (var start = 0; start < 3; start++)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            await StartAndClose(new PumpedSource());
        }
        Assert.Single(Kept());
    }

    [Fact]
    public async Task B3_R1_after_one_made_copy_a_second_start_makes_none()
    {
        Flown(At(-60));
        for (var start = 0; start < 3; start++)
        {
            await StartAndClose();
            _clock.Advance(TimeSpan.FromMinutes(1));
        }
        Assert.Equal([$"waypoint-20260110T100000Z-v{FlightStore.NewestVersion}.sqlite"], Kept());
    }

    [Fact]
    public async Task B7_a_damaged_file_is_offered_the_backup_and_Use_it_brings_the_flights_back()
    {
        var damaged = Damage();
        await using var host = await Start();
        var said = Notice(await host.Until(s => Notice(s) is not null))!.Value;
        Assert.Equal(("damaged", 2, At(0)), (said.GetProperty("state").GetString(), said.GetProperty("flights").GetInt32(), said.GetProperty("at").GetDateTimeOffset()));
        // Leave it: nothing is changed, and Settings still has it.
        await host.Ok("/api/backup/leave");
        Assert.Null(Notice(await host.State()));
        Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));
        // Another than the one shown is not taken.
        var (status, refused) = await host.Post("/api/backup/use", new { at = At(1) });
        Assert.Equal((HttpStatusCode.Conflict, "backup-changed"), (status, refused.Code()));
        Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));

        await host.Ok("/api/backup/use", new { at = At(0) });
        var state = await host.State();
        Assert.Null(Notice(state));
        Assert.NotEqual("failed", state.GetProperty("recorder").GetProperty("state").GetString());
        Assert.Equal(damaged, File.ReadAllBytes(Assert.Single(Directory.GetFiles(_folder.Path, "waypoint.sqlite.damaged-*"))));
        await host.DisposeAsync();
        using var store = FlightStore.Open(_folder.Db);
        Assert.NotNull(store.Load("a"));
        Assert.NotNull(store.Load("b"));
    }

    [Fact]
    public async Task A_backup_that_is_in_place_is_never_told_as_nothing_changed()
    {
        var damaged = Damage();
        await using var host = await Start();
        await host.Until(s => Notice(s) is not null);
        await host.StopWorker();
        var (status, refused) = await host.Post("/api/backup/use", new { at = At(0) });
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "The backup is in place, and the damaged file is kept. Restart wayPoint to use the backup."),
            (status, refused.GetProperty("error").GetProperty("message").GetString()));
        Assert.Equal(damaged, File.ReadAllBytes(Assert.Single(Directory.GetFiles(_folder.Path, "waypoint.sqlite.damaged-*"))));
        using var store = FlightStore.Open(_folder.Db);
        Assert.NotNull(store.Load("a"));
    }

    [Fact]
    public async Task A_folder_that_does_not_open_is_named()
    {
        File.WriteAllText(Backups, "a file stands in its place");
        await using var host = await Start();
        var (status, refused) = await host.Post("/api/backup/folder");
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "Windows didn't open the folder. It is in wayPoint's data folder as backups."),
            (status, refused.GetProperty("error").GetProperty("message").GetString()));
    }

    [Fact]
    public async Task A_damaged_file_without_a_backup_keeps_todays_words()
    {
        File.WriteAllText(_folder.Db, "not a database, and long enough to be looked at as one by anybody who opens it");
        await using var host = await Start();
        await host.State();
        await host.Backups!.Settled;
        var state = await host.State();
        Assert.Null(Notice(state));
        Assert.Equal("failed", state.GetProperty("recorder").GetProperty("state").GetString());
    }

    [Fact]
    public async Task A_new_file_beside_a_damaged_one_is_told_once_with_the_old_ones_name()
    {
        const string name = "waypoint.sqlite.damaged-20260109T100000Z";
        File.WriteAllText(Path.Combine(_folder.Path, name), "damaged");
        await using var host = await Start();
        var said = Notice(await host.Until(s => Notice(s) is not null))!.Value;
        Assert.Equal(("beside", name), (said.GetProperty("state").GetString(), said.GetProperty("file").GetString()));
        await host.Ok("/api/backup/leave");
        Assert.Null(Notice(await host.State()));
        Assert.True(File.Exists(Path.Combine(_folder.Path, name)));
    }

    [Fact]
    public async Task X11_no_route_gives_out_a_backup_and_a_report_names_none()
    {
        Damage();
        await using var host = await Start();
        await host.Until(s => Notice(s) is not null);
        var name = Kept().Single();
        var bytes = File.ReadAllBytes(Path.Combine(Backups, name));
        foreach (var path in new[] { $"/backups/{name}", $"/{name}", $"/api/backup/{name}", "/api/backup/file", $"/api/backup/folder/{name}", "/waypoint.sqlite" })
        {
            using var answer = await host.Http.GetAsync(path);
            Assert.False(answer.IsSuccessStatusCode, path);
            Assert.NotEqual(bytes, await answer.Content.ReadAsByteArrayAsync());
        }
        string[] told = [(await View(host)).ToString(), (await host.State()).ToString(), await host.Http.GetStringAsync("/api/report/facts?kind=problem")];
        Assert.All(told, t => Assert.False(t.Contains(name) || t.Contains("backups\\", StringComparison.OrdinalIgnoreCase) || t.Contains(_folder.Path.Replace("\\", "\\\\")), t));
        // The folder is opened on the PC, and only that one.
        await host.Ok("/api/backup/folder", new { path = @"C:\Example" });
        Assert.Equal([Backups], host.FoldersOpened);
    }

    [Fact]
    public async Task X14_no_other_page_and_no_other_device_presses()
    {
        var damaged = Damage();
        var pin = Pins.NewPin();
        await using var host = await Start(pin: pin);
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, pin));
        await host.Until(s => Notice(s) is not null);
        await host.Ok("/api/settings/phone", new { on = true });
        using var phone = host.PhoneClient();
        Assert.Equal(Presses.Order(), host.PcOnlyRoutes().Where(r => r.StartsWith("/api/backup")).Order());

        async Task Refused(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
        {
            foreach (var path in Presses)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { on = false, at = At(0) }) };
                change?.Invoke(request);
                using var answer = await client.SendAsync(request);
                Assert.Equal((status, code), (answer.StatusCode, (await answer.Content.ReadFromJsonAsync<JsonElement>()).Code()));
            }
            Assert.Equal(damaged, File.ReadAllBytes(_folder.Db));
            Assert.True(host.Setup.Settings.BackUp);
            Assert.NotNull(host.Latest.Backup);
            Assert.Empty(host.FoldersOpened);
        }
        await Refused(host.Http, HttpStatusCode.Forbidden, "origin-refused", r => r.Headers.Add("Origin", "https://example.invalid"));
        await Refused(host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = "example.invalid");
        await Refused(phone, HttpStatusCode.Unauthorized, "locked");
        using var unlocked = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin });
        phone.DefaultRequestHeaders.Add("X-WayPoint-Token", (await unlocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        await Refused(phone, HttpStatusCode.Forbidden, "pc-only");
        // It may read how the backups stand.
        Assert.Equal(1, (await phone.GetFromJsonAsync<JsonElement>("/api/backup")).GetProperty("kept").GetInt32());
    }
}
