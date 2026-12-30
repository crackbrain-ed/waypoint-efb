using WayPoint.Tests.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plugins;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The side service over a real store, a driven session and scripted sources: purge, full summary, compare, key.</summary>
public sealed class RealWorldServiceTests : IDisposable
{
    private const string Id = "flight-1";
    private readonly TempFolder _folder = new();
    private readonly FlightStore _store;
    private readonly ManualClock _clock = new();
    private readonly ScriptedFr24 _fr24 = new();
    private readonly ScriptedAdsb _adsb = new();
    private readonly MemoryKeys _keys = new(SecretKey.Parse("tok-abcdefghijklmnop-WXYZ"));
    private readonly FlightSession _session;
    private readonly FlakyStore _flaky;
    private readonly SetupService _setup;

    private sealed class Direct(FlightSession session, TimeProvider clock) : ISessionCommands
    {
        public int Commands;
        public Task<T> Command<T>(Func<FlightSession, DateTimeOffset, T> run)
        {
            var result = run(session, clock.GetUtcNow());
            Interlocked.Increment(ref Commands);
            return Task.FromResult(result);
        }
    }

    private sealed class Memory : ISettingsStore
    {
        public SetupSettings Load() => Plans.Setup;
        public bool Save(SetupSettings settings) => true;
    }

    private sealed class NoSource : IPlanReads
    {
        public Task<PlanAnswer> ReadByIdAsync(PlannerId id, string staticId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PlanAnswer> ReadLatestAsync(PlannerId id, CancellationToken ct) => throw new NotSupportedException();
    }

    public RealWorldServiceTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _clock.SetWall(new DateTimeOffset(2026, 1, 11, 12, 0, 0, TimeSpan.Zero));
        _session = new FlightSession(new FlightRecorder(_store), new StageRules(), new SessionRules(), setup: () => Plans.Setup, plugins: SimBriefPlugged.Quiet);
        _flaky = new FlakyStore(new DirectRealStore(_store));
        _setup = new SetupService(new Memory(), new PlanReader(new NoSource()), new FixedProgramDetector(Support.Programs));
    }

    public void Dispose() { _store.Dispose(); _folder.Dispose(); }

    private readonly List<string> _log = [];
    private Direct? _direct;
    private Func<string, long?> _free = _ => null;

    private RealWorldService Service()
    {
        var direct = _direct = new Direct(_session, _clock);
        var calls = new RealWorldCalls(_fr24, _adsb, _keys, _flaky, () => _setup.Settings.CreditCeiling, _clock, _ => { });
        return new RealWorldService(calls, new TwinFinder(calls, _flaky, _clock), _flaky, direct, _setup, _keys, new(_folder.Db, _clock, p => _free(p), _log.Add, rules: RealSources.Rules), _clock, _log.Add);
    }

    private static readonly DateOnly Day = new(2026, 1, 10);

    private static RealFlightSummary Light() => new("fx1", "XA101", "XAMPLE1", "A320", "XX-INV", "XEXA", "XEXB",
        new DateTimeOffset(2026, 1, 10, 10, 12, 0, TimeSpan.Zero), null, null, null, null, null);

    private static TwinRecord Found(bool full = false, int tries = 0) => new(T0, "fr24", "found", null, "XA101", "A320", Day, "XEXA-XEXB",
        false, false, full, tries, null, Day);

    private void Twin(TwinRecord? record = null, string id = Id)
    {
        _store.SaveTwin(id, record ?? Found());
        _store.SaveReal(id, "fr24", "light", RealRows.Text("fr24", Light()), null, _clock.GetUtcNow());
    }

    private static RealTrackPoint P(int minute, double lat, int alt) =>
        new(new DateTimeOffset(2026, 1, 10, 10, 12, 0, TimeSpan.Zero).AddMinutes(minute), lat, -25, alt, 280);

    [Fact]
    public async Task Purge_runs_at_start_and_again_every_hour()
    {
        _store.SaveReal("old", "fr24", "light", "{}", null, _clock.GetUtcNow().AddDays(-31));
        var service = Service();
        await service.TickAsync();
        Assert.Null(_store.LoadReal("old", "light"));
        _store.SaveReal("old2", "fr24", "light", "{}", null, _clock.GetUtcNow().AddDays(-31));
        _clock.Advance(TimeSpan.FromHours(1));
        await service.TickAsync();
        Assert.Null(_store.LoadReal("old2", "light"));
    }

    [Theory]
    [InlineData(EndKind.Arrived, true)]
    [InlineData(EndKind.Returned, false)]
    [InlineData(EndKind.Diverted, false)]
    public void A_flight_that_ended_elsewhere_is_not_held_against_the_real_one_of_its_planned_route(EndKind kind, bool compared)
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin(Found(full: true));
        var flight = _store.Load(Id)!;
        flight.State.End = new(kind, true, null, SaidBy.WayPoint, SaidBy.Pilot, null, null);
        _store.Save(new(flight, [], [], []));
        Assert.Equal(compared, _session.Debrief(Id, At(3000)).Debrief!.Real is not null);
        Assert.Equal(compared, _session.CompareFacts(Id).Facts is not null);
    }

    [Fact]
    public async Task While_wayPoint_stays_open_the_twin_is_cleared_when_its_30_days_are_over_and_the_debrief_still_opens()
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin(Found(full: true) with { LookedAt = _clock.GetUtcNow() });
        var service = Service();
        _clock.Advance(TimeSpan.FromDays(29));
        await service.TickAsync();
        Assert.Equal("XA101", _store.LoadTwin(Id)!.Number);
        _clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        await service.TickAsync();
        var real = _session.Debrief(Id, At(3000)).Debrief!.Real!;
        // Its track can't be asked for any more, so nothing is offered that would be refused.
        Assert.Equal(("found", null, null, null, "noTrack"), (real.Outcome, real.Number, real.Type, real.Day, real.Compare.State));
        Assert.DoesNotContain(_log, l => l.Contains("XA101") || l.Contains(Id) || l.Contains("XEXA"));
    }

    [Fact]
    public async Task Risk3_a_PC_clock_moved_months_ahead_or_an_hour_back_only_makes_the_real_flights_number_type_day_and_raw_rows_go_early()
    {
        var comparison = new RealComparisonRecord([new("airTime", "In the air: yours 92 min, the real flight 88 min.")], T0);
        void Received(string id)
        {
            DebriefSessionTests.Store(_store, id, 1);
            Twin(Found(full: true) with { LookedAt = _clock.GetUtcNow(), Comparison = comparison }, id);
        }
        bool Held(string id) => _store.LoadReal(id, "light") is not null && _store.LoadTwin(id) is { Number: "XA101", Type: "A320", Day: not null };
        bool Gone(string id) => _store.LoadReal(id, "light") is null && _store.LoadTwin(id) is { Number: null, Type: null, Day: null };

        var service = Service();
        var right = _clock.GetUtcNow();
        Received("before");
        await service.TickAsync();
        Assert.True(Held("before"));

        // Months ahead: what was received today looks old. What is received meanwhile bears the wrong date.
        _clock.SetWall(right.AddMonths(5));
        await service.TickAsync();
        Assert.True(Gone("before"));
        Received("ahead");
        await service.TickAsync();
        Assert.True(Held("ahead"));

        // Set right again: a date still to come can't be trusted.
        _clock.SetWall(right);
        await service.TickAsync();
        Assert.True(Gone("ahead"));

        // An hour back: only what was received within that hour.
        Received("earlier");
        _clock.SetWall(right.AddHours(2));
        Received("late");
        await service.TickAsync();
        Assert.True(Held("earlier") && Held("late"));
        _clock.SetWall(right.AddHours(1));
        await service.TickAsync();
        Assert.True(Held("earlier"));
        Assert.True(Gone("late"));

        foreach (var id in new[] { "before", "ahead", "earlier", "late" })
        {
            Assert.NotEmpty(_store.LoadTrack(id));
            var real = _session.Debrief(id, At(3000)).Debrief!.Real!;
            Assert.Equal(("found", "done", comparison.Lines.Single().Words), (real.Outcome, real.Compare.State, real.Lines.Single().Words));
        }
        Assert.DoesNotContain(_log, l => l.Contains("fail") || l.Contains("could not"));
    }

    [Fact]
    public async Task A_purge_that_fails_is_logged_without_the_flight_and_done_at_the_next_hour()
    {
        Twin(Found() with { LookedAt = _clock.GetUtcNow().AddDays(-31) });
        var service = Service();
        _flaky.Closed = true;
        await service.TickAsync();
        Assert.Equal("Real-world answers that are due could not be cleared; tried again in an hour.", Assert.Single(_log));
        Assert.Equal("XA101", _store.LoadTwin(Id)!.Number);
        _flaky.Closed = false;
        await service.TickAsync();
        Assert.Null(_store.LoadTwin(Id)!.Number);
    }

    [Fact]
    public async Task An_older_file_is_built_anew_at_the_start_but_not_during_a_flight()
    {
        void Mark(string sql)
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        const string dropped = "TRACE-DROPPED";
        bool There() => System.Text.Encoding.Latin1.GetString(RealAnswersTests.Raw(_folder.Db)).Contains(dropped);
        Mark($"PRAGMA application_id = 0; CREATE TABLE gone (body TEXT); INSERT INTO gone VALUES (replace(hex(zeroblob(4000)), '00', '{dropped}')); DROP TABLE gone;");
        Assert.True(There());
        Assert.Equal(CommandResult.Ok, _session.Start(new("justFly", "XEXA", "XEXB"), At(0)));
        Assert.False(_session.NothingRecorded);
        var service = Service();
        await service.TickAsync();
        Assert.True(There());
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.Snapshot(At(1)).Flight!.Id, At(1)));
        await service.TickAsync();
        Assert.False(There());
    }

    /// <summary>A copy from before a format upgrade and a backup, as a wayPoint from before the rule left them: with the answers, unmarked.</summary>
    private string[] OldCopies(string trace)
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin(Found() with { Number = trace, LookedAt = _clock.GetUtcNow().AddDays(-40) });
        var backups = Path.Combine(_folder.Path, StoreBackup.FolderName);
        Directory.CreateDirectory(backups);
        string[] copies = [FlightStore.CopyOf(_folder.Db, FlightStore.NewestVersion), Path.Combine(backups, $"waypoint-20251201T100000Z-v{FlightStore.NewestVersion}.sqlite")];
        foreach (var copy in copies)
        {
            File.WriteAllBytes(copy, RealAnswersTests.Raw(_folder.Db));
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={copy};Pooling=False");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA application_id = 0";
            command.ExecuteNonQuery();
        }
        return copies;
    }

    [Fact]
    public async Task F1_R2_and_R3_one_tick_clears_the_old_copies_but_not_during_a_flight_and_the_next_writes_nothing()
    {
        const string trace = "TRACE-NUMBER";
        var copies = OldCopies(trace);
        var before = copies.Select(File.ReadAllBytes).ToList();
        Assert.Equal(CommandResult.Ok, _session.Start(new("justFly", "XEXA", "XEXB"), At(0)));
        var service = Service();
        await service.TickAsync();
        Assert.Equal(before, copies.Select(File.ReadAllBytes));
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.Snapshot(At(1)).Flight!.Id, At(1)));
        await service.TickAsync();
        Assert.All(copies, c => Assert.DoesNotContain(trace, System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(c))));
        Assert.Contains("Old copies cleared of real-world details: 2.", _log);
        Assert.DoesNotContain(_log, l => l.Contains(_folder.Path) || l.Contains(".sqlite") || l.Contains(trace));
        foreach (var c in copies) File.SetLastWriteTimeUtc(c, new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        _clock.Advance(TimeSpan.FromHours(1));
        await service.TickAsync();
        Assert.All(copies, c => Assert.Equal(new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(c)));
        Assert.Single(_log, l => l.StartsWith("Old copies"));
    }

    [Fact]
    public async Task F1_a_flight_that_begins_while_the_old_copies_are_cleared_ends_it()
    {
        var copies = OldCopies("TRACE-NUMBER");
        var before = copies.Select(File.ReadAllBytes).ToList();
        var began = 0;
        _free = _ =>
        {
            if (Interlocked.Exchange(ref began, 1) == 1) return null;
            _session.Start(new("justFly", "XEXA", "XEXB"), At(0));
            // Until the service has looked at the flight again, twice: the first look may have been under way.
            var seen = _direct!.Commands;
            Assert.True(SpinWait.SpinUntil(() => _direct.Commands >= seen + 2, TimeSpan.FromSeconds(20)));
            return null;
        };
        await Service().TickAsync();
        Assert.Equal(1, began);
        Assert.Equal(before, copies.Select(File.ReadAllBytes));
        Assert.DoesNotContain(_log, l => l.StartsWith("Old copies"));
    }

    [Fact]
    public async Task F1_R1_an_old_copy_that_could_not_be_cleared_is_tried_again_after_a_day_and_not_before()
    {
        var copies = OldCopies("TRACE-NUMBER");
        var before = copies.Select(File.ReadAllBytes).ToList();
        _free = _ => 1;
        var service = Service();
        await service.TickAsync();
        Assert.Equal(before, copies.Select(File.ReadAllBytes));
        Assert.Contains("Some old copies were not cleared and are as they were. wayPoint tries again tomorrow.", _log);
        _free = _ => null;
        _clock.Advance(TimeSpan.FromHours(23));
        await service.TickAsync();
        Assert.Equal(before, copies.Select(File.ReadAllBytes));
        _clock.Advance(TimeSpan.FromHours(1));
        await service.TickAsync();
        Assert.All(copies, c => Assert.DoesNotContain("TRACE-NUMBER", System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(c))));
    }

    [Fact]
    public async Task F1_after_a_round_a_flight_ended_the_rest_is_due_the_next_hour_although_one_copy_failed()
    {
        var copies = OldCopies("TRACE-NUMBER");
        File.WriteAllText(copies[0], "not a database");
        var began = 0;
        _free = _ =>
        {
            if (Interlocked.Exchange(ref began, 1) == 1) return null;
            _session.Start(new("justFly", "XEXA", "XEXB"), At(0));
            var seen = _direct!.Commands;
            Assert.True(SpinWait.SpinUntil(() => _direct.Commands >= seen + 2, TimeSpan.FromSeconds(20)));
            return null;
        };
        var service = Service();
        await service.TickAsync();
        Assert.Equal(1, began);
        Assert.Contains("TRACE-NUMBER", System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(copies[1])));
        _session.Cancel(_session.Snapshot(At(1)).Flight!.Id, At(1));
        _clock.Advance(TimeSpan.FromHours(1));
        await service.TickAsync();
        Assert.DoesNotContain("TRACE-NUMBER", System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(copies[1])));
        Assert.Equal("not a database", File.ReadAllText(copies[0]));
    }

    [Fact]
    public async Task Purge_waits_for_a_closed_store_and_runs_on_the_next_tick()
    {
        _store.SaveReal("old", "fr24", "light", "{}", null, _clock.GetUtcNow().AddDays(-31));
        var service = Service();
        _flaky.Closed = true;
        Assert.Null(await service.PurgeOnceAsync());
        await service.TickAsync();
        Assert.NotNull(_store.LoadReal("old", "light"));
        _flaky.Closed = false;
        await service.TickAsync();
        Assert.Null(_store.LoadReal("old", "light"));
    }

    [Fact]
    public async Task The_full_summary_is_fetched_once_even_when_the_nudge_and_the_sweep_race()
    {
        Twin();
        _fr24.FullAnswer = Light() with { RunwayTakeOff = "16", RunwayLanded = "34", FlightTimeSeconds = 2280 };
        var service = Service();
        await Task.WhenAll(service.FullOnceAsync(Id), service.FullOnceAsync(Id), service.SweepFullAsync());
        await service.FullOnceAsync(Id);
        Assert.Equal(1, _fr24.Fulls);
        Assert.True(_store.LoadTwin(Id)!.FullFetched);
        Assert.Equal("16", RealRows.Read<RealFlightSummary>(_store.LoadReal(Id, "full"))!.RunwayTakeOff);
    }

    [Fact]
    public async Task A_failed_full_is_counted_and_asked_at_most_twice()
    {
        Twin();
        _fr24.Fail = RealReason.BadAnswer;
        var service = Service();
        for (var i = 0; i < 4; i++) await service.FullOnceAsync(Id);
        Assert.Equal((2, 2, false), (_fr24.Fulls, _store.LoadTwin(Id)!.FullTries, _store.LoadTwin(Id)!.FullFetched));
    }

    [Fact]
    public async Task A_refusal_of_the_ceiling_is_not_a_try()
    {
        Twin();
        await _setup.CreditCeilingAsync(0, _setup.View().Version);
        var service = Service();
        await service.FullOnceAsync(Id);
        Assert.Equal((0, 0), (_fr24.Fulls, _store.LoadTwin(Id)!.FullTries));
    }

    [Fact]
    public async Task Nothing_fetches_a_track_without_a_press()
    {
        Twin();
        var service = Service();
        await service.TickAsync();
        await service.FullOnceAsync(Id);
        Assert.Equal(0, _fr24.Tracks);
    }

    [Fact]
    public async Task Compare_refuses_with_no_flight_no_twin_and_an_unfinished_flight()
    {
        var service = Service();
        Assert.Equal(RealResult.NoFlight, (await service.CompareAsync("none")).Result);
        DebriefSessionTests.Store(_store, Id, 1);
        Assert.Equal(RealResult.NoTwin, (await service.CompareAsync(Id)).Result);
        DebriefSessionTests.Store(_store, "open", 1, status: FlightStatus.Interrupted);
        Assert.Equal(RealResult.NotCompleted, (await service.CompareAsync("open")).Result);
    }

    [Fact]
    public async Task Compare_fetches_the_track_once_and_never_pays_twice()
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin();
        _fr24.TrackAnswer = [P(0, -35, 0), P(10, -34.5, 20000), P(20, -34, 25000), P(30, -33.5, 12000), P(38, -33.2, 0)];
        var service = Service();
        Assert.Equal(RealResult.Ok, (await service.CompareAsync(Id)).Result);
        Assert.Equal(RealResult.Ok, (await service.CompareAsync(Id)).Result);
        Assert.Equal(1, _fr24.Tracks);
        Assert.Equal(40, _store.CreditsBetween("fr24", T0.AddYears(-1), T0.AddYears(2)));
        var record = _store.LoadTwin(Id)!;
        Assert.Equal(["airTime", "distance", "runway", "climb", "descent"], record.Comparison!.Lines.Select(l => l.Topic));
    }

    /// <summary>The flight's stored values, with this runway landed on.</summary>
    private void LandedOn(double? code)
    {
        Assert.NotNull(_session.Debrief(Id, At(3000)).Debrief);
        _store.SaveMetrics(Id, [.. _store.LoadMetrics(Id).Select(m => m.Key != "landing.runway" ? m : m with
        {
            Value = code, Confidence = code is null ? Confidence.CantTell : Confidence.Computed, Reason = code is null ? "noRunwayMatch" : null,
        })]);
    }

    private string? KeptWords() => QuickStore.Ask(_store, "SELECT body FROM real_twins") as string;

    [Fact]
    public async Task A_new_comparison_keeps_the_runway_landed_on()
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin();
        LandedOn(241);
        _fr24.TrackAnswer = [P(0, -35, 0), P(20, -34, 25000), P(38, -33.2, 0)];
        Assert.Equal(RealResult.Ok, (await Service().CompareAsync(Id)).Result);
        Assert.StartsWith("You landed on runway 24L; the plan names none.", _store.LoadTwin(Id)!.Comparison!.Lines.Single(l => l.Topic == "runway").Words);
    }

    [Fact]
    public void Risk_2_a_kept_comparison_of_1_0_14_shows_the_true_runway_sentence_and_the_rest_letter_for_letter()
    {
        ComparisonLine[] kept =
        [
            new("airTime", "In the air: yours 92 min, the real flight 88 min."), new("distance", "Distance flown: yours 500 nm, the real flight's not known."),
            new("runway", "wayPoint doesn't record which runway you used; plan 16, 34 (plan). The real flight's runways show in its summary while it is kept."),
            new("climb", "Time to top of climb: yours not recorded, the real flight 12 min."), new("descent", "Time from top of descent: yours 9 min, the real flight 12 min."),
        ];
        DebriefSessionTests.Store(_store, Id, 1);
        _store.SavePlan(Id, new(Id, null, At(-800), At(-750), Plans.Text("matching.json")));
        Twin(Found(full: true) with { Comparison = new(kept, T0) });
        LandedOn(340);
        var before = KeptWords();
        Assert.Contains("In the air: yours 92 min", before);
        var shown = _session.Debrief(Id, At(3000)).Debrief!.Real!.Lines;
        Assert.Equal("You landed on runway 34; the plan names 16 and 34 (plan). The real flight's runways show in its summary while it is kept.", shown[2].Words);
        Assert.Equal([kept[0], kept[1], kept[3], kept[4]], [shown[0], shown[1], shown[3], shown[4]]);
        LandedOn(null);
        Assert.StartsWith("wayPoint doesn't know which runway you landed on; the plan names 16 and 34 (plan).", _session.Debrief(Id, At(3000)).Debrief!.Real!.Lines[2].Words);
        Assert.Equal(before, KeptWords());
        Assert.Equal(kept, _store.LoadTwin(Id)!.Comparison!.Lines);
    }

    [Fact]
    public async Task Risk_3_after_the_raw_rows_are_gone_the_table_holds_durations_and_distances_only()
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin(Found(full: true) with { LookedAt = _clock.GetUtcNow() });
        _fr24.TrackAnswer = [P(0, -35, 0), P(10, -34.5, 20000), P(20, -34, 25000), P(30, -33.5, 12000), P(38, -33.2, 0)];
        var service = Service();
        Assert.Equal(RealResult.Ok, (await service.CompareAsync(Id)).Result);
        var held = RealTableView.Of(_store.LoadTwin(Id));
        Assert.Equal(("XA101", "A320", 4), (held.Number, held.Type, held.Rows.Count));
        _clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        await service.TickAsync();
        Assert.Null(_store.LoadReal(Id, "track"));
        var left = RealTableView.Of(_store.LoadTwin(Id));
        Assert.Equal((null, null, true), (left.Number, left.Type, left.Compared));
        Assert.Equal(held.Rows, left.Rows);
        Assert.Empty(left.Sentences);
        Assert.Matches("""^\{"number":null,"type":null,"compared":true,"rows":\[(\{"topic":"(airTime|distance|climb|descent)","yours":(null|[0-9]+),"real":(null|[0-9]+),"unit":"(min|NM)"\},?){4}\],"sentences":\[\]\}$""",
            System.Text.Json.JsonSerializer.Serialize(left, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
    }

    [Fact]
    public async Task A_compare_refused_by_the_ceiling_or_a_wait_sends_nothing_and_says_so()
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin();
        var service = Service();
        await _setup.CreditCeilingAsync(10, _setup.View().Version);
        Assert.Equal(RealResult.Ceiling, (await service.CompareAsync(Id)).Result);
        await _setup.CreditCeilingAsync(2000, _setup.View().Version);
        _fr24.Fail = RealReason.RateLimited;
        _fr24.Wait = TimeSpan.FromSeconds(90);
        var held = await service.CompareAsync(Id);
        Assert.Equal((RealResult.RateLimited, 90), (held.Result, held.WaitSeconds));
        Assert.Null(_store.LoadReal(Id, "track"));
    }

    [Fact]
    public async Task A_second_compare_while_one_runs_is_busy()
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin();
        var gate = new TaskCompletionSource();
        _fr24.HoldTrack = () => gate.Task;
        var service = Service();
        var first = Task.Run(() => service.CompareAsync(Id));
        while (_fr24.Tracks == 0 && !first.IsCompleted) await Task.Delay(5);
        Assert.Equal(RealResult.Busy, (await service.CompareAsync(Id)).Result);
        gate.SetResult();
        Assert.Equal(RealResult.Ok, (await first).Result);
    }

    [Fact]
    public async Task After_a_purge_the_debrief_keeps_the_words_and_drops_the_track_and_the_lines()
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin();
        _fr24.TrackAnswer = [P(0, -35, 0), P(10, -34.5, 20000), P(20, -34, 25000), P(38, -33.2, 0)];
        var service = Service();
        await service.CompareAsync(Id);
        var before = _session.Debrief(Id, At(3000)).Debrief!.Real!;
        // No plan was stored for this flight, so the plan line is empty; the flown and real lines are drawn.
        Assert.Equal(("done", true, 0, true), (before.Compare.State, before.Profile!.Flown.Count > 0, before.Profile.Plan.Count, before.Profile.Real.Count > 0));
        _clock.Advance(TimeSpan.FromDays(40));
        await service.PurgeOnceAsync();
        var after = _session.Debrief(Id, At(3000)).Debrief!.Real!;
        Assert.Equal((5, null, null), (after.Lines.Count, after.Profile, after.Summary));
    }

    [Fact]
    public async Task The_debrief_offers_the_comparison_at_its_cost_before_it_is_made()
    {
        DebriefSessionTests.Store(_store, Id, 1);
        Twin();
        var real = _session.Debrief(Id, At(3000)).Debrief!.Real!;
        Assert.Equal(("available", 40), (real.Compare.State, real.Compare.Credits));
        Assert.Empty(real.Lines);
        Assert.Null(real.Profile);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task The_ceiling_defaults_to_2000_and_one_outside_zero_to_100000_is_refused_not_clamped()
    {
        Assert.Equal(2000, _setup.Settings.CreditCeiling);
        foreach (var bad in new[] { -1, 100_001 })
            Assert.Equal(SetupResult.BadCeiling, await _setup.CreditCeilingAsync(bad, _setup.View().Version));
        Assert.Equal(2000, _setup.Settings.CreditCeiling);
        Assert.Equal(SetupResult.SetupChanged, await _setup.CreditCeilingAsync(5, "stale"));
        Assert.Equal(SetupResult.Ok, await _setup.CreditCeilingAsync(100_000, _setup.View().Version));
        Assert.Equal(SetupResult.Ok, await _setup.CreditCeilingAsync(0, _setup.View().Version));
        Assert.Equal(0, _setup.Settings.CreditCeiling);
    }

    [Fact]
    public async Task A_good_key_is_stored_and_shows_only_the_last_four()
    {
        _keys.Key = null;
        var service = Service();
        var typed = "tok-abcdefghijklmnop-QRST";
        var (outcome, view) = await service.SaveKeyAsync(typed, _setup.View().Version);
        Assert.Equal(RealResult.Ok, outcome.Result);
        Assert.Equal(("QRST", true, "fr24"), (view.Last4, view.HasKey, view.Source));
        Assert.DoesNotContain(typed, JsonSerializer.Serialize(view));
        Assert.Equal(SecretKey.Parse(typed), _keys.Key);
    }

    [Fact]
    public async Task A_bad_key_an_unreachable_check_and_a_bad_form_save_nothing()
    {
        _keys.Key = null;
        var service = Service();
        var version = _setup.View().Version;
        _fr24.Fail = RealReason.BadKey;
        Assert.Equal(RealResult.BadKey, (await service.SaveKeyAsync("tok-abcdefghijklmnop-QRST", version)).Outcome.Result);
        _fr24.Fail = RealReason.Unreachable;
        Assert.Equal(RealResult.Unreachable, (await service.SaveKeyAsync("tok-abcdefghijklmnop-QRST", version)).Outcome.Result);
        Assert.Equal(RealResult.BadFormat, (await service.SaveKeyAsync("short", version)).Outcome.Result);
        Assert.Equal(RealResult.SetupChanged, (await service.SaveKeyAsync("tok-abcdefghijklmnop-QRST", "stale")).Outcome.Result);
        Assert.Null(_keys.Key);
    }

    [Fact]
    public async Task A_key_that_can_not_be_checked_yet_says_whose_limit_it_is_and_from_when()
    {
        _keys.Key = null;
        var service = Service();
        async Task<RealOutcome> Save() => (await service.SaveKeyAsync("tok-abcdefghijklmnop-QRST", _setup.View().Version)).Outcome;
        // wayPoint's own count is not kept as the source's word.
        _fr24.Held = new(WayPoint.Core.Outside.OutsideWhy.Count, _clock.GetUtcNow().AddHours(1), TimeSpan.FromHours(1), "Invented limit.");
        (_fr24.Fail, _fr24.Wait) = (RealReason.RateLimited, TimeSpan.FromHours(1));
        for (var i = 0; i < 2; i++)
            Assert.Equal(new RealOutcome(RealResult.RateLimited, 3600, "Invented limit. Nothing was saved."), await Save());
        _fr24.Held = null;
        (_fr24.Fail, _fr24.Wait) = (RealReason.RateLimited, TimeSpan.FromMinutes(5));
        for (var i = 0; i < 2; i++)
            Assert.Equal(new RealOutcome(RealResult.RateLimited, 300, "Flightradar24 asked wayPoint to wait. It can ask again at 12:05Z. Nothing was saved."), await Save());
        Assert.Null(_keys.Key);
    }

    [Fact]
    public async Task Removing_the_key_returns_the_account_to_no_key()
    {
        var service = Service();
        var (outcome, view) = await service.RemoveKeyAsync(_setup.View().Version);
        Assert.Equal((RealResult.Ok, false, "adsblol"), (outcome.Result, view.HasKey, view.Source));
        Assert.Null(_keys.Key);
    }

    [Fact]
    public async Task The_ceiling_is_the_pilots_and_credits_left_are_what_the_ledger_leaves()
    {
        _store.SaveCall("fr24", "light", 60, _clock.GetUtcNow().AddMinutes(-1));
        var view = await Service().AccountAsync(true);
        Assert.Equal((2000, 60, 1940, 60), (view.Ceiling, view.MonthUsed, view.Left, view.SourceLast30Days));
    }
}
