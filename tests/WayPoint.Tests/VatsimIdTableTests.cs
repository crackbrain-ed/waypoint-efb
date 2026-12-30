using WayPoint.Tests.Plugins;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public enum SettingsFile { Readable, Locked, Missing, Damaged }

/// <summary>
/// A real settings file, <see cref="SetupService"/>, a session and a started <see cref="SessionWorker"/> over one flight file.
/// Everything that touches the session or the store goes through <see cref="Do{T}"/>: the worker ticks every real second.
/// </summary>
internal sealed class TableRig : IAsyncDisposable
{
    public static readonly MemberId X = MemberId.Parse(NetFacts.Cid)!;
    public static readonly MemberId Y = MemberId.Parse("9000002")!;
    public static readonly StartRequest OnVatsim = Plans.Start(Tools.SimBriefVatsim);

    private readonly TempFolder _folder;
    private FileStream? _lock;
    private int _n;

    /// <summary>The tools of the flow.</summary>
    public static SetupSettings Content(MemberId? id) => Plans.Setup with
    {
        Stored = true,
        Tools = new Dictionary<string, bool> { ["msfs2024"] = true, ["vpilot"] = true, ["gsx"] = false, ["any2gsx"] = false },
        Member = id,
    };

    public TableRig(TempFolder folder, ManualClock clock, SettingsFile mode, SetupSettings? content)
    {
        (_folder, Clock) = (folder, clock);
        var settings = new JsonSettingsStore(folder.Path, _ => { });
        if (mode is SettingsFile.Readable or SettingsFile.Locked) settings.Save(content!);
        var path = Path.Combine(folder.Path, "settings.json");
        if (mode == SettingsFile.Damaged) File.WriteAllText(path, "{not json");
        if (mode == SettingsFile.Missing && File.Exists(path)) File.Delete(path);
        if (mode == SettingsFile.Locked) _lock = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Store = FlightStore.Open(folder.Db);
        Setup = new SetupService(settings, new PlanReader(new NoSimBrief()), new FixedProgramDetector(Support.Programs), clock);
        var session = new FlightSession(new FlightRecorder(Store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => Setup.Settings, plugins: BuiltIns());
        Worker = new SessionWorker(session, new TableSource(clock), new SnapshotHub(), null, new WorkerPlans(
            new PlanReader(new NoSimBrief()), new WayPoint.Core.Plugins.FixtureLoopback(folder.Path, () => TimeSpan.Zero), new FixedProgramWatch(), new RecordingUrlOpener(_ => { }), Setup));
        Worker.Start();
    }

    private sealed class TableSource(ManualClock clock) : ISimSource
    {
        public SimSourceKind Kind => SimSourceKind.Real;
        public TimeProvider Clock => clock;
        public async Task RunAsync(System.Threading.Channels.ChannelWriter<SimSignal> sink, CancellationToken ct) => await Task.Delay(Timeout.Infinite, ct);
    }

    public ManualClock Clock { get; }
    public FlightStore Store { get; }
    public SetupService Setup { get; }
    public SessionWorker Worker { get; }
    public SimSample Last { get; private set; } = Ground();

    /// <summary>Where the aircraft was when the rig before this one stopped.</summary>
    public void Carry(TableRig before) => (Last, _n) = (before.Last, before._n);

    public Task<T> Do<T>(Func<FlightSession, DateTimeOffset, T> work) => Worker.Command(work);
    public Task Barrier() => Do((_, _) => true);

    /// <summary>Lets the file go, as when whatever held it lets go.</summary>
    public void Unlock()
    {
        _lock?.Dispose();
        _lock = null;
    }

    public async Task Sample(SimSample sample, int seconds = 1)
    {
        for (var i = 0; i < seconds; i++)
        {
            Clock.Advance(TimeSpan.FromSeconds(1));
            Last = sample;
            await Do((s, now) =>
            {
                s.Handle(new SimSampled(now, sample));
                s.Tick(now);
                return true;
            });
        }
    }

    public async Task Wait(int seconds)
    {
        Clock.Advance(TimeSpan.FromSeconds(seconds));
        await Do((s, now) =>
        {
            s.Tick(now);
            return true;
        });
    }

    public Task Parked(int seconds = 1) => Sample(Ground(), seconds);

    public async Task Taxi(int seconds = 10)
    {
        for (var i = 0; i < seconds; i++) await Sample(Ground(10, true, lon: -25 + ++_n * 1e-5));
    }

    public async Task Climb(int seconds = 60)
    {
        var from = _n;
        for (var i = 0; i < seconds; i++) await Sample(Air(500 + i * 35, ++_n - from + from));
    }

    /// <summary>Touches down where the climb ended and rolls out: Taxi in.</summary>
    public async Task Touchdown()
    {
        var lon = -25 + _n * 0.001;
        await Sample(Ground(30, true, lon: lon), 10);
    }

    /// <summary>Parks and shuts down: On stand.</summary>
    public async Task ShutDown() => await Sample(Last with { GroundSpeedKt = 0, EnginesRunning = [false, false, null, null] }, 10);

    /// <param name="originAway">The plan's origin is not where the aircraft stands: the load ask stays open, so no connect ask is raised.</param>
    public async Task<string> Start(bool originAway = false)
    {
        var id = await Do((s, now) =>
        {
            s.Handle(new SimConnected(now, "MSFS 2024"));
            s.Handle(new SimRunning(now, true));
            Assert.Equal(CommandResult.Ok, s.Start(OnVatsim, now));
            var ticket = s.PressedTicket();
            // The destination is where Touchdown comes down.
            var read = With(Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId)), "destination", "pos_long", "-24.930000");
            s.PlanArrived(ticket, originAway ? With(read, "origin", "pos_lat", "-36.000000") : read, now);
            return ticket.FlightId;
        });
        await Parked(5);
        return id;
    }

    private static PlanAnswer.Got With(PlanAnswer.Got read, string airport, string field, string value)
    {
        var json = JsonNode.Parse(read.Raw)!;
        json[airport]![field] = value;
        var raw = json.ToJsonString();
        return new(SimBriefPlugged.Plan(raw), raw);
    }

    public Task<bool> Feed(NetworkPilot? pilot) => Do((s, now) =>
    {
        if (s.NetworkRequest() is not { } ticket) return false;
        s.ApplyNetwork(ticket, new(new NetworkRead<NetworkFeed>.Got(new(now, pilot is null ? [] : [pilot], [], []), now)), now);
        return true;
    });

    public Task<bool> Filings() => Do((s, now) =>
    {
        if (s.NetworkRequest() is not { } ticket) return false;
        s.ApplyNetwork(ticket, new(Filings: new NetworkRead<FilingList>.Got(new([NetFacts.Filed]), now)), now);
        return true;
    });

    /// <summary>Saves an ID, or removes it with null, and waits until the worker has run what that set going.</summary>
    public async Task Save(MemberId? id)
    {
        var shown = Setup.View().Version;
        var result = await (id is null ? Setup.SkipVatsimAsync(shown) : Setup.VatsimAsync(id.Value, shown));
        Assert.Equal(SetupResult.Ok, result);
        await Barrier();
    }

    /// <summary>The file is read again, as the worker does every few seconds.</summary>
    public async Task Poll()
    {
        await Worker.PollLocalAsync();
        await Barrier();
    }

    public Task Close() => Do((s, now) =>
    {
        s.Handle(new SimClosed(now));
        return true;
    });

    /// <summary>Another flight is loaded, so where this one ended is not judged.</summary>
    public Task Load() => Do((s, now) =>
    {
        s.Handle(new SimFlightLoaded(now, false, false));
        return true;
    });

    /// <summary>The sim is back, with the aircraft where it was last seen.</summary>
    public async Task Reconnect()
    {
        await Do((s, now) =>
        {
            s.Handle(new SimConnected(now, "MSFS 2024"));
            s.Handle(new SimFlightLoaded(now, false, true));
            s.Handle(new SimRunning(now, true));
            return true;
        });
        await Sample(Last);
    }

    public Task<CommandResult> Resume(string id) => Do((s, now) => s.Resume(id, now));
    public Task<CommandResult> Done(string id) => Do((s, now) => s.Done(id, now));

    public async Task<FlightView?> Flight() => await Do((s, now) => s.Snapshot(now).Flight);
    public async Task<string?> Req() => await Do((s, _) => s.NetworkRequest()?.Id.Value);
    public async Task<string?> Badge() => (await Flight())?.Network?.State;
    public async Task<string?> Ask(string id) => (await Flight())?.Asks.SingleOrDefault(a => a.Id == id)?.State;
    public async Task<string?> Check(string id) => (await Flight())?.Checks.SingleOrDefault(c => c.Id == id)?.State;

    public Task<List<(string Kind, DateTimeOffset At, string Detail)>> Rows(string id) =>
        Do((_, _) => Store.LoadNetwork(id).External.Select(r => (r.Kind, r.At, r.Detail)).ToList());

    public async Task<bool> Networked(string id) => (await Rows(id)).Any(r => r.Kind is "vatsimFiling" or "vatsimConnected");

    /// <summary>Id, how it closed, when and the fact: what an ask is after a restart. Its kind is written again.</summary>
    public Task<List<(string Id, string? How, DateTimeOffset? At, string? Fact)>> Asks(string id) =>
        Do((_, _) => Store.LoadNetwork(id).Asks.Select(a => (a.Id, a.ClosedHow, a.ClosedAt, a.Fact)).OrderBy(a => a.Id).ToList());

    public Task<List<(string Id, string State, string Note)>> StoredChecks(string id) =>
        Do((_, _) => Store.LoadNetwork(id).Checks.Select(c => (c.Id, c.State, c.Note)).ToList());

    public async ValueTask DisposeAsync()
    {
        await Worker.DisposeAsync();
        Store.Dispose();
        Unlock();
    }
}

/// <summary>
/// What a changed, removed or unread VATSIM ID does to a flight, one fact per row of the table that can occur (N, O, M, I, R,
/// C, D by the state of the flight; the ID as typed before, unchanged, changed, removed or never saved). O1 and O5 have no
/// test: an online Start needs settings that were read, "read" is latched for the process and an unmoved flight is discarded at
/// a restart, so they cannot occur; an ID lost later is O4.
/// </summary>
public sealed class VatsimIdTableTests : IAsyncLifetime
{
    private static readonly MemberId X = TableRig.X, Y = TableRig.Y;
    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();
    private TableRig _rig = null!;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_rig is not null) await _rig.DisposeAsync();
        _folder.Dispose();
    }

    /// <summary>The rig over the same folder as the one before it, which is stopped first.</summary>
    private async Task<TableRig> Open(SettingsFile mode = SettingsFile.Readable, SetupSettings? content = null)
    {
        var before = _rig;
        if (before is not null) await before.DisposeAsync();
        _rig = new TableRig(_folder, _clock, mode, content ?? TableRig.Content(X));
        if (before is not null) _rig.Carry(before);
        return _rig;
    }

    /// <summary>An online flight, filed and connected, not yet moved.</summary>
    private async Task<string> Unmoved(MemberId? id = null)
    {
        await Open(content: TableRig.Content(id ?? X));
        var flight = await _rig.Start();
        Assert.True(await _rig.Filings());
        Assert.True(await _rig.Feed(NetFacts.Pilot(cid: (id ?? X).Value)));
        return flight;
    }

    /// <summary>The same, taxiing: off blocks have passed and the checks are frozen.</summary>
    private async Task<string> Moved(MemberId? id = null)
    {
        var flight = await Unmoved(id);
        await _rig.Taxi();
        Assert.Equal("matches", await _rig.Check("callsign"));
        Assert.True((await _rig.Flight())!.Active);
        return flight;
    }

    /// <summary>Taxiing, and the sim closed.</summary>
    private async Task<string> Interrupted(MemberId? id = null)
    {
        var flight = await Moved(id);
        await _rig.Close();
        Assert.Equal(FlightStatus.Interrupted, (await _rig.Flight())!.Status);
        return flight;
    }

    /// <summary>Landed and rolling out when the core stops: Resume completes it once it sees the aircraft parked.</summary>
    private async Task<string> ToTaxiIn()
    {
        var flight = await Moved();
        await _rig.Climb();
        await _rig.Touchdown();
        await _rig.Load();
        await _rig.Close();
        Assert.Equal(FlightStatus.Interrupted, (await _rig.Flight())!.Status);
        return flight;
    }

    /// <summary>The flight, completed in this run.</summary>
    private async Task<string> Completed()
    {
        var flight = await Moved();
        await _rig.Climb();
        await _rig.Touchdown();
        await _rig.ShutDown();
        Assert.Equal(FlightStatus.Completed, (await _rig.Flight())!.Status);
        return flight;
    }

    /// <summary>After a restart: the sim is there, the flight is picked up where it was last seen.</summary>
    private async Task ResumeFlying(string id, bool parked = false)
    {
        await _rig.Reconnect();
        if (parked) await _rig.Sample(_rig.Last with { GroundSpeedKt = 0, EnginesRunning = [false, false, null, null] });
        Assert.Equal(CommandResult.Ok, await _rig.Resume(id));
        // A stand is told after a few seconds.
        await _rig.Sample(_rig.Last, parked ? 10 : 1);
    }

    private async Task<string> RestoredCompleted(SettingsFile mode)
    {
        var id = await ToTaxiIn();
        await Open(mode);
        await ResumeFlying(id, parked: true);
        Assert.Equal(FlightStatus.Completed, (await _rig.Flight())!.Status);
        return id;
    }

    // ---- N: no flight ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task N1_no_flight_not_read_refuses_an_online_start()
    {
        await Open(SettingsFile.Locked);
        var result = await _rig.Do((s, now) => s.Start(TableRig.OnVatsim, now));
        Assert.Equal(CommandResult.SetupNeeded, result);
        Assert.Null(await _rig.Flight());
        Assert.Null(await _rig.Req());
    }

    [Fact]
    public async Task N2_no_flight_unchanged_the_next_start_binds_it()
    {
        await Open();
        await _rig.Save(X);
        await _rig.Start();
        Assert.Equal(X.Value, await _rig.Req());
    }

    [Fact]
    public async Task N3_no_flight_changed_leaves_earlier_flights_and_the_next_start_binds_the_new_one()
    {
        var earlier = await Completed();
        var before = await _rig.Rows(earlier);
        Assert.Equal(CommandResult.Ok, await _rig.Done(earlier));
        await _rig.Save(Y);
        Assert.Equal(before, await _rig.Rows(earlier));
        await _rig.Start();
        Assert.Equal(Y.Value, await _rig.Req());
        Assert.Equal(before, await _rig.Rows(earlier));
    }

    [Fact]
    public async Task N4_no_flight_removed_leaves_earlier_flights_and_refuses_an_online_start()
    {
        var earlier = await Completed();
        var before = await _rig.Rows(earlier);
        Assert.Equal(CommandResult.Ok, await _rig.Done(earlier));
        await _rig.Save(null);
        Assert.Equal(before, await _rig.Rows(earlier));
        Assert.Equal(CommandResult.SetupNeeded, await _rig.Do((s, now) => s.Start(TableRig.OnVatsim, now)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task N5_no_flight_never_saved_refuses_an_online_start(bool simBriefSaved)
    {
        // The refusal can come from the missing SimBrief name too: the second run has that name and no VATSIM ID.
        await Open(simBriefSaved ? SettingsFile.Readable : SettingsFile.Missing, TableRig.Content(null));
        Assert.Equal(CommandResult.SetupNeeded, await _rig.Do((s, now) => s.Start(TableRig.OnVatsim, now)));
        Assert.Null(await _rig.Flight());
    }

    // ---- helpers of the rows -----------------------------------------------------------------------------------------

    private static readonly System.Text.Json.JsonSerializerOptions Fields = new() { IncludeFields = true };

    /// <summary>Tuples that hold lists are equal when what they hold is.</summary>
    private static void Same(object expected, object actual) =>
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(expected, Fields), System.Text.Json.JsonSerializer.Serialize(actual, Fields));

    private async Task<Dictionary<string, string>> States() =>
        (await _rig.Flight())!.Asks.ToDictionary(a => a.Id, a => a.State);

    private async Task<Dictionary<string, string>> LiveChecks() =>
        (await _rig.Flight())!.Checks.ToDictionary(c => c.Id, c => c.State);

    /// <summary>Everything a row of the table can touch: the stored rows, asks and checks, and the asks and checks as shown.</summary>
    private async Task<object> Shot(string id) =>
        (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await States(), await LiveChecks());

    /// <summary>Answering an ask of a completed flight: what the session says.</summary>
    private Task<CommandResult> Skip(string id, AskId ask) => _rig.Do((s, now) => s.SkipAsk(id, ask, now));
    private Task<CommandResult> Done(string id, AskId ask) => _rig.Do((s, now) => s.DoneAsk(id, ask, now));

    private async Task<CommandResult> StartAgain() => await _rig.Do((s, now) => s.Start(TableRig.OnVatsim, now));

    // ---- O: open, not moved ------------------------------------------------------------------------------------------

    [Fact]
    public async Task O2_open_not_moved_unchanged_keeps_everything_and_goes_on_reading()
    {
        var id = await Unmoved();
        var shot = await Shot(id);
        Assert.NotEmpty(await _rig.Rows(id));
        await _rig.Save(X);
        Same(shot, await Shot(id));
        Assert.Equal((X.Value, "online"), (await _rig.Req(), await _rig.Badge()));
    }

    [Fact]
    public async Task O3_open_not_moved_changed_deletes_the_rows_at_the_save_and_asks_again()
    {
        var id = await Unmoved();
        Assert.Equal("seen", await _rig.Ask("submitFiling"));
        await _rig.Save(Y);
        Assert.False(await _rig.Networked(id));
        Assert.Equal(Y.Value, await _rig.Req());
        Assert.NotEqual("online", await _rig.Badge());
        Assert.Equal("current", await _rig.Ask("submitFiling"));
        Assert.Equal("waiting", await _rig.Check("callsign"));
        Assert.Null((await _rig.Asks(id)).SingleOrDefault(a => a.Id == "submitFiling").How);
        Assert.NotEqual("seen", await _rig.Ask("disconnect"));
    }

    [Fact]
    public async Task O3_a_changed_id_withdraws_the_connect_ask_open_or_seen_and_raises_it_again_when_due()
    {
        // Filed, not yet connected: the connect ask is open.
        await Open();
        var open = await _rig.Start();
        Assert.True(await _rig.Filings());
        var before = await _rig.Ask("connect");
        Assert.NotNull(before);
        await _rig.Save(Y);
        Assert.Null(await _rig.Ask("connect"));
        Assert.DoesNotContain(await _rig.Asks(open), a => a.Id == "connect");
        Assert.True(await _rig.Filings());
        Assert.NotNull(await _rig.Ask("connect"));
    }

    [Fact]
    public async Task O3_a_changed_id_withdraws_a_seen_connect_ask()
    {
        var id = await Unmoved();
        Assert.Equal("seen", await _rig.Ask("connect"));
        await _rig.Save(Y);
        Assert.Null(await _rig.Ask("connect"));
        Assert.DoesNotContain(await _rig.Asks(id), a => a.Id == "connect");
    }

    [Fact]
    public async Task O3_a_changed_id_leaves_skipped_asks_skipped()
    {
        await Open();
        var id = await _rig.Start();
        Assert.Equal(CommandResult.Ok, await _rig.Do((s, now) => s.SkipAsk(id, AskId.SubmitFiling, now)));
        Assert.True(await _rig.Filings());
        Assert.NotNull(await _rig.Ask("connect"));
        Assert.Equal(CommandResult.Ok, await _rig.Do((s, now) => s.SkipAsk(id, AskId.Connect, now)));
        Assert.Equal("skipped", await _rig.Ask("submitFiling"));
        Assert.Equal("skipped", await _rig.Ask("connect"));
        await _rig.Save(Y);
        Assert.Equal("skipped", await _rig.Ask("submitFiling"));
        Assert.Equal("skipped", await _rig.Ask("connect"));
    }

    [Fact]
    public async Task O4_open_not_moved_removed_keeps_the_rows_and_stops_reading_and_the_badge_ages()
    {
        var id = await Unmoved();
        var (rows, shot) = (await _rig.Rows(id), await Shot(id));
        Assert.Equal("online", await _rig.Badge());
        await _rig.Save(null);
        Same((shot, (string?)null), (await Shot(id), await _rig.Req()));
        await _rig.Wait(61);
        Assert.Equal("unknown", await _rig.Badge());
        Assert.Equal(rows, await _rig.Rows(id));
    }

    // ---- M: moved ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task M1_moved_not_read_keeps_the_rows_also_when_the_unchanged_id_is_read_and_binds_it()
    {
        var id = await Moved();
        var (rows, asks, checks) = (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id));
        await Open(SettingsFile.Locked);
        await ResumeFlying(id);
        Same((rows, asks, checks, (string?)null), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.NotEqual("online", await _rig.Badge());
        var shot = await Shot(id);
        _rig.Unlock();
        await _rig.Poll();
        Assert.Equal(rows, await _rig.Rows(id));
        Assert.Equal(X.Value, await _rig.Req());
        Same(shot, await Shot(id));
    }

    [Fact]
    public async Task M2_moved_unchanged_keeps_the_rows_and_goes_on_reading()
    {
        var id = await Moved();
        var shot = await Shot(id);
        await _rig.Save(X);
        Same((shot, X.Value), (await Shot(id), await _rig.Req()));
        // The check had already matched at off blocks, so the feed changes nothing. A frozen "waiting" check does take one
        // result: see PlanSessionTests.Connecting_after_engine_start_takes_one_result_for_the_frozen_callsign_check.
        Assert.True(await _rig.Feed(NetFacts.Pilot(cid: X.Value)));
        Same(shot, await Shot(id));
        Assert.Equal("online", await _rig.Badge());
    }

    [Fact]
    public async Task M3_moved_changed_deletes_the_rows_at_the_save_and_nothing_comes_back_after_a_restart()
    {
        var id = await Moved();
        var (filing, checks) = ((await _rig.Asks(id)).Single(a => a.Id == "submitFiling"), await _rig.StoredChecks(id));
        var connect = (await _rig.Asks(id)).Single(a => a.Id == "connect");
        Assert.Equal("seen", connect.How);
        await _rig.Save(Y);
        Assert.False(await _rig.Networked(id));
        Assert.Equal(Y.Value, await _rig.Req());
        Assert.Equal(filing, (await _rig.Asks(id)).Single(a => a.Id == "submitFiling"));
        // The closed connect ask stays as it was closed.
        Assert.Equal(connect, (await _rig.Asks(id)).Single(a => a.Id == "connect"));
        Assert.Equal(checks, await _rig.StoredChecks(id));
        Assert.NotEqual("online", await _rig.Badge());
        Assert.Null(await _rig.Ask("disconnect"));
        var asks = await _rig.Asks(id);

        await Open(content: TableRig.Content(Y));
        await ResumeFlying(id);
        Assert.False(await _rig.Networked(id));
        Assert.Equal(checks, await _rig.StoredChecks(id));
        Assert.Equal(asks, await _rig.Asks(id));
        Assert.NotEqual("online", await _rig.Badge());
    }

    [Fact]
    public async Task M3_moved_with_connect_still_open_keeps_it_and_the_waiting_callsign_until_a_feed_for_the_new_id()
    {
        // Moved with the connect ask not closed (in this rig it is not raised yet: the aircraft has no place at the origin) and the callsign waiting.
        await Open(content: TableRig.Content(X));
        await _rig.Start(originAway: true);
        Assert.True(await _rig.Filings());
        await _rig.Taxi();
        Assert.Null(await _rig.Ask("connect"));
        Assert.Equal("waiting", await _rig.Check("callsign"));
        await _rig.Save(Y);
        Assert.Null(await _rig.Ask("connect"));
        Assert.Equal("waiting", await _rig.Check("callsign"));
        Assert.Equal(Y.Value, await _rig.Req());
        Assert.True(await _rig.Feed(NetFacts.Pilot(cid: Y.Value)));
        Assert.Equal("matches", await _rig.Check("callsign"));
        Assert.Null(await _rig.Ask("connect"));
    }

    [Fact]
    public async Task M4_moved_removed_keeps_the_rows_also_when_another_id_is_typed_before_any_feed_for_it()
    {
        var id = await Moved();
        var (rows, shot) = (await _rig.Rows(id), await Shot(id));
        await _rig.Save(null);
        Same((shot, (string?)null), (await Shot(id), await _rig.Req()));
        await _rig.Wait(61);
        Assert.Equal("unknown", await _rig.Badge());
        await _rig.Save(Y);
        Assert.Equal(rows, await _rig.Rows(id));
        Assert.Equal(Y.Value, await _rig.Req());
        // The same ID typed again, with and without a restart.
        await _rig.Save(null);
        await _rig.Save(X);
        Same(rows, await _rig.Rows(id));
        await Open(content: TableRig.Content(X));
        await ResumeFlying(id);
        Same((rows, X.Value), (await _rig.Rows(id), await _rig.Req()));
    }

    [Fact]
    public async Task M5_moved_never_saved_keeps_the_rows_also_when_an_id_is_typed()
    {
        var id = await Moved();
        var (rows, asks, checks) = (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id));
        await _rig.Close();
        await Open(SettingsFile.Damaged);
        await ResumeFlying(id);
        Same((rows, asks, checks, (string?)null), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.NotEqual("online", await _rig.Badge());
        await _rig.Save(Y);
        Same((rows, asks, checks), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id)));
        Assert.Equal(Y.Value, await _rig.Req());
        Assert.NotEqual("online", await _rig.Badge());
    }

    // ---- I: interrupted ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task I1_interrupted_not_read_keeps_the_rows_also_when_the_unchanged_id_is_read()
    {
        var id = await Interrupted();
        var (rows, asks, checks) = (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id));
        await Open(SettingsFile.Locked);
        Assert.Equal(FlightStatus.Interrupted, (await _rig.Flight())!.Status);
        Same((rows, asks, checks, (string?)null), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.NotEqual("online", await _rig.Badge());
        _rig.Unlock();
        await _rig.Poll();
        Same((rows, asks, checks), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id)));
        Assert.Null(await _rig.Req());
    }

    [Fact]
    public async Task I2_interrupted_unchanged_keeps_the_rows_and_reads_nothing_until_resume()
    {
        var id = await Interrupted();
        var shot = await Shot(id);
        await _rig.Save(X);
        Same((shot, (string?)null), (await Shot(id), await _rig.Req()));
        await _rig.Wait(61);
        Assert.Equal("unknown", await _rig.Badge());
    }

    [Fact]
    public async Task I3_interrupted_changed_deletes_the_rows_at_the_save_also_when_the_flight_is_ended_as_incomplete()
    {
        var id = await Interrupted();
        var checks = await _rig.StoredChecks(id);
        await _rig.Save(Y);
        Assert.False(await _rig.Networked(id));
        Assert.Equal(checks, await _rig.StoredChecks(id));
        Assert.Null((await _rig.Asks(id)).SingleOrDefault(a => a.Id == "disconnect").How);
        Assert.NotEqual("online", await _rig.Badge());
        var asks = await _rig.Asks(id);
        await Open(content: TableRig.Content(Y));
        Assert.False(await _rig.Networked(id));
        Assert.Equal(CommandResult.Ok, await _rig.Do((s, now) => s.EndAsIncomplete(id, now)));
        Assert.False(await _rig.Networked(id));
        Assert.Equal(checks, await _rig.StoredChecks(id));
        Assert.Equal(asks, await _rig.Asks(id));
    }

    [Fact]
    public async Task I4_interrupted_removed_keeps_the_rows_also_when_an_id_is_typed()
    {
        var id = await Interrupted();
        var (rows, shot) = (await _rig.Rows(id), await Shot(id));
        await _rig.Save(null);
        Same(shot, await Shot(id));
        await _rig.Wait(61);
        Assert.Equal("unknown", await _rig.Badge());
        await _rig.Save(Y);
        Same((shot, (string?)null), (await Shot(id), await _rig.Req()));
        // The same ID typed again, with and without a restart: nothing is read before the resume.
        await _rig.Save(null);
        await _rig.Save(X);
        Same((shot, (string?)null), (await Shot(id), await _rig.Req()));
        await Open(content: TableRig.Content(X));
        Same((shot, (string?)null), (await Shot(id), await _rig.Req()));
        Assert.Equal("unknown", await _rig.Badge());
    }

    [Fact]
    public async Task I5_interrupted_never_saved_keeps_the_rows_also_when_an_id_is_typed()
    {
        var id = await Interrupted();
        var shot = await Shot(id);
        await Open(SettingsFile.Missing);
        Assert.Equal(FlightStatus.Interrupted, (await _rig.Flight())!.Status);
        Same(shot, await Shot(id));
        Assert.NotEqual("online", await _rig.Badge());
        await _rig.Save(Y);
        Same(shot, await Shot(id));
        Assert.Null(await _rig.Req());
        Assert.NotEqual("online", await _rig.Badge());
    }

    // ---- R: restored after a restart ---------------------------------------------------------------------------------

    [Fact]
    public async Task R1_restored_not_read_keeps_the_rows_when_the_same_id_is_read_and_drops_them_for_another_afterwards()
    {
        var id = await Moved();
        var (rows, asks, checks) = (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id));
        await Open(SettingsFile.Locked);
        await ResumeFlying(id);
        Same((rows, asks, checks, (string?)null), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.NotEqual("online", await _rig.Badge());
        _rig.Unlock();
        await _rig.Poll();
        Same((rows, asks, checks, X.Value), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await _rig.Req()));
        await _rig.Save(Y);
        Assert.False(await _rig.Networked(id));
        Assert.Equal(checks, await _rig.StoredChecks(id));
        Assert.Equal(Y.Value, await _rig.Req());
        Assert.NotEqual("online", await _rig.Badge());
    }

    [Fact]
    public async Task R2_restored_unchanged_binds_the_id_at_the_restore_and_keeps_everything_as_stored()
    {
        var id = await Moved();
        var (rows, asks, checks) = (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id));
        await Open();
        await ResumeFlying(id);
        Same((rows, asks, checks, X.Value), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.Equal("matches", await _rig.Check("callsign"));
    }

    [Fact]
    public async Task R3_restored_changed_deletes_the_rows_at_the_save_and_nothing_comes_back_after_another_restart()
    {
        var id = await Moved();
        await Open();
        await ResumeFlying(id);
        Assert.True(await _rig.Networked(id));
        await _rig.Save(Y);
        Assert.False(await _rig.Networked(id));
        var (checks, asks) = (await _rig.StoredChecks(id), await _rig.Asks(id));
        Assert.Equal(Y.Value, await _rig.Req());
        Assert.NotEqual("online", await _rig.Badge());
        await Open(content: TableRig.Content(Y));
        await ResumeFlying(id);
        Assert.False(await _rig.Networked(id));
        Assert.Equal(checks, await _rig.StoredChecks(id));
        Assert.Equal(asks, await _rig.Asks(id));
        Assert.Equal(Y.Value, await _rig.Req());
        Assert.NotEqual("online", await _rig.Badge());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task R4_restored_removed_before_or_after_the_restart_keeps_the_rows_also_when_the_id_is_typed_again(bool beforeRestart)
    {
        var id = await Moved();
        var (rows, asks, checks) = (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id));
        if (beforeRestart)
        {
            await _rig.Save(null);
            await Open(content: TableRig.Content(null));
            await ResumeFlying(id);
        }
        else
        {
            await Open();
            await ResumeFlying(id);
            await _rig.Save(null);
        }
        Same((rows, (string?)null), (await _rig.Rows(id), await _rig.Req()));
        Same((asks, checks), (await _rig.Asks(id), await _rig.StoredChecks(id)));
        Assert.NotEqual("online", await _rig.Badge());
        await _rig.Save(X);
        Same((rows, X.Value), (await _rig.Rows(id), await _rig.Req()));
        // Another ID typed after the removal keeps the rows of the restored flight.
        await _rig.Save(null);
        await _rig.Save(Y);
        Same((rows, Y.Value), (await _rig.Rows(id), await _rig.Req()));
        // The same ID typed again after a restart.
        await Open(content: TableRig.Content(X));
        await ResumeFlying(id);
        Same(rows, await _rig.Rows(id));
        Assert.Equal(X.Value, await _rig.Req());
    }

    [Fact]
    public async Task R4x_a_mistyped_id_removed_then_the_correct_one_typed_after_a_restart_keeps_the_other_members_rows()
    {
        // Accepted: the binding is unknown after a removal, so the rows of the mistyped ID stay.
        var id = await Moved(Y);
        var (rows, asks, checks) = (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id));
        await _rig.Save(null);
        await Open(content: TableRig.Content(null));
        await ResumeFlying(id);
        Same((rows, asks, checks), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id)));
        Assert.NotEqual("online", await _rig.Badge());
        await _rig.Save(X);
        Same((rows, asks, checks, X.Value), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await _rig.Req()));
    }

    [Fact]
    public async Task R5_restored_never_saved_keeps_the_rows_also_when_an_id_is_typed()
    {
        var id = await Moved();
        var (rows, asks, checks) = (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id));
        await Open(SettingsFile.Missing);
        await ResumeFlying(id);
        Same((rows, asks, checks, (string?)null), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.NotEqual("online", await _rig.Badge());
        await _rig.Save(Y);
        Same((rows, asks, checks, Y.Value), (await _rig.Rows(id), await _rig.Asks(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.NotEqual("online", await _rig.Badge());
    }

    // ---- C: completed ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task C1_completed_not_read_binds_nothing_keeps_the_rows_and_closes_the_asks_for_good()
    {
        var id = await ToTaxiIn();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        await Open(SettingsFile.Locked);
        await ResumeFlying(id, parked: true);
        Assert.Equal(FlightStatus.Completed, (await _rig.Flight())!.Status);
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.Null(await _rig.Ask("disconnect"));
        Assert.NotEqual("online", await _rig.Badge());
        var asks = await _rig.Asks(id);
        _rig.Unlock();
        await _rig.Poll();
        Same((rows, checks, asks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Asks(id), await _rig.Req()));
        Assert.Null(await _rig.Ask("disconnect"));
        Assert.DoesNotContain(await States(), a => a.Value is "open" or "waiting");
        Assert.Equal(CommandResult.AskClosed, await Skip(id, AskId.MakePlan));
        Assert.Equal(CommandResult.AskClosed, await Done(id, AskId.LoadAtOrigin));
        Assert.NotEqual(CommandResult.Ok, await Skip(id, AskId.Disconnect));
        Assert.NotEqual("online", await _rig.Badge());
    }

    [Fact]
    public async Task C2_completed_unchanged_reads_on_and_stores_its_own_disconnect()
    {
        var id = await Completed();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        await _rig.Save(X);
        Same((rows, checks, X.Value), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.True(await _rig.Feed(NetFacts.Pilot()));
        Assert.Equal("online", await _rig.Badge());
        await _rig.Wait(700);
        Assert.True(await _rig.Feed(NetFacts.Pilot()));
        Assert.NotNull(await _rig.Ask("disconnect"));
        // A feed with the same stamp as the last one is ignored.
        await _rig.Wait(5);
        Assert.True(await _rig.Feed(null));
        Assert.Contains(await _rig.Rows(id), r => r.Kind == "vatsimDisconnected");
        // The ask closes as seen.
        Assert.Equal("seen", (await _rig.Asks(id)).Single(a => a.Id == "disconnect").How);
        Assert.Equal("seen", await _rig.Ask("disconnect"));
        Assert.Equal(checks, await _rig.StoredChecks(id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task C3_completed_changed_keeps_the_rows_reads_nothing_for_the_new_id_and_ages(bool throughResume)
    {
        var id = throughResume ? await RestoredCompleted(SettingsFile.Readable) : await Completed();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        await _rig.Save(Y);
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        await _rig.Wait(61);
        Assert.Equal("unknown", await _rig.Badge());
        await _rig.Wait(700);
        Assert.Null(await _rig.Ask("disconnect"));
        await _rig.Save(X);
        Assert.Equal(X.Value, await _rig.Req());
        Assert.True(await _rig.Feed(null));
        Assert.Contains(await _rig.Rows(id), r => r.Kind == "vatsimDisconnected");
        Assert.Equal(checks, await _rig.StoredChecks(id));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task C3_completed_with_the_disconnect_ask_open_keeps_it_when_the_id_changes_or_goes(bool remove, bool byDone)
    {
        var id = await Completed();
        await _rig.Save(X);
        Assert.True(await _rig.Feed(NetFacts.Pilot()));
        await _rig.Wait(700);
        Assert.True(await _rig.Feed(NetFacts.Pilot()));
        Assert.Equal("current", await _rig.Ask("disconnect"));
        await _rig.Save(remove ? null : Y);
        await _rig.Wait(700);
        Assert.Equal("current", await _rig.Ask("disconnect"));
        Assert.Null(await _rig.Req());
        if (!byDone)
        {
            Assert.Equal(CommandResult.Ok, await Skip(id, AskId.Disconnect));
            Assert.Equal("skipped", await _rig.Ask("disconnect"));
            return;
        }
        // The flight's Done does not change the ask's state; a skip is then refused.
        Assert.Equal(CommandResult.Ok, await _rig.Done(id));
        Assert.True((await _rig.Flight())!.Closed);
        Assert.Equal(CommandResult.AskClosed, await Skip(id, AskId.Disconnect));
    }

    [Fact]
    public async Task C4_completed_removed_keeps_the_rows_and_typing_the_same_id_again_resumes_reading()
    {
        var id = await Completed();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        await _rig.Wait(700);
        Assert.Null(await _rig.Ask("disconnect"));
        await _rig.Save(null);
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        await _rig.Wait(61);
        Assert.Equal("unknown", await _rig.Badge());
        await _rig.Save(X);
        Same((rows, checks, X.Value), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.True(await _rig.Feed(NetFacts.Pilot()));
        Assert.Equal("online", await _rig.Badge());
    }

    [Fact]
    public async Task C5_completed_never_saved_binds_nothing_and_an_id_typed_later_reads_nothing()
    {
        var id = await ToTaxiIn();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        await Open(SettingsFile.Damaged);
        await ResumeFlying(id, parked: true);
        Assert.Equal(FlightStatus.Completed, (await _rig.Flight())!.Status);
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.Null(await _rig.Ask("disconnect"));
        Assert.Equal(CommandResult.AskClosed, await Skip(id, AskId.MakePlan));
        Assert.NotEqual("online", await _rig.Badge());
        await _rig.Save(Y);
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.Null(await _rig.Ask("disconnect"));
        Assert.NotEqual("online", await _rig.Badge());
    }

    // ---- D: done -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task D1_done_not_read_reads_nothing_after_it()
    {
        var id = await ToTaxiIn();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        await Open(SettingsFile.Locked);
        await ResumeFlying(id, parked: true);
        Assert.Equal(CommandResult.Ok, await _rig.Done(id));
        _rig.Unlock();
        await _rig.Poll();
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.NotEqual("online", await _rig.Badge());
    }

    [Fact]
    public async Task D2_done_unchanged_reads_nothing_and_the_next_flight_binds_it()
    {
        var id = await Completed();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        Assert.Equal(CommandResult.Ok, await _rig.Done(id));
        await _rig.Save(X);
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.NotEqual("online", await _rig.Badge());
        Assert.Equal(CommandResult.Ok, await StartAgain());
        Assert.Equal(X.Value, await _rig.Req());
    }

    [Fact]
    public async Task D3_done_changed_leaves_the_finished_flights_rows_and_the_next_flight_binds_the_new_id()
    {
        var id = await Completed();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        Assert.Equal(CommandResult.Ok, await _rig.Done(id));
        await _rig.Save(Y);
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.Equal(CommandResult.Ok, await StartAgain());
        Assert.Equal(Y.Value, await _rig.Req());
        Same((rows, checks), (await _rig.Rows(id), await _rig.StoredChecks(id)));
    }

    [Fact]
    public async Task D4_done_removed_leaves_the_rows_and_refuses_the_next_online_start()
    {
        var id = await Completed();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        Assert.Equal(CommandResult.Ok, await _rig.Done(id));
        await _rig.Save(null);
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.Equal(CommandResult.SetupNeeded, await StartAgain());
    }

    [Fact]
    public async Task D5_done_never_saved_reads_nothing()
    {
        var id = await ToTaxiIn();
        var (rows, checks) = (await _rig.Rows(id), await _rig.StoredChecks(id));
        await Open(SettingsFile.Damaged);
        await ResumeFlying(id, parked: true);
        Assert.Equal(CommandResult.Ok, await _rig.Done(id));
        await _rig.Save(Y);
        Same((rows, checks, (string?)null), (await _rig.Rows(id), await _rig.StoredChecks(id), await _rig.Req()));
        Assert.NotEqual("online", await _rig.Badge());
    }

    // ---- ask 6 after a restart ---------------------------------------------------------------------------------------

    /// <summary>
    /// The aircraft never stands at the origin, so the connect ask is never raised: the filing closes as seen,
    /// the pilot never connects and taxis out.
    /// </summary>
    private async Task<string> TaxiedWithoutConnecting()
    {
        await Open(content: TableRig.Content(X));
        var id = await _rig.Start(originAway: true);
        Assert.True(await _rig.Filings());
        await _rig.Taxi();
        Assert.Null(await _rig.Ask("connect"));
        return id;
    }

    [Theory]
    [InlineData(SettingsFile.Locked)]
    [InlineData(SettingsFile.Readable)]
    public async Task A_restart_does_not_raise_the_connect_ask_that_was_never_raised(SettingsFile mode)
    {
        var id = await TaxiedWithoutConnecting();
        var asks = await _rig.Asks(id);
        await Open(mode, TableRig.Content(X));
        await ResumeFlying(id);
        Assert.Null(await _rig.Ask("connect"));
        Assert.Equal(asks.Where(a => a.Id != "connect").ToList(), (await _rig.Asks(id)).Where(a => a.Id != "connect").ToList());
        Assert.DoesNotContain(await _rig.Asks(id), a => a.Id == "connect");
    }

    [Fact]
    public async Task A_restart_does_not_raise_the_connect_ask_onto_a_completed_flight()
    {
        var id = await TaxiedWithoutConnecting();
        await _rig.Climb();
        await _rig.Touchdown();
        await _rig.Load();
        await _rig.Close();
        Assert.Equal(FlightStatus.Interrupted, (await _rig.Flight())!.Status);
        await Open(SettingsFile.Locked);
        await ResumeFlying(id, parked: true);
        Assert.Equal(FlightStatus.Completed, (await _rig.Flight())!.Status);
        Assert.DoesNotContain(await _rig.Asks(id), a => a.Id == "connect");
        Assert.Null(await _rig.Ask("connect"));
    }

    [Fact]
    public async Task With_the_filing_still_open_at_the_restart_a_filing_in_the_feed_raises_the_connect_ask_as_before()
    {
        await Open(content: TableRig.Content(X));
        var id = await _rig.Start();
        await _rig.Taxi();
        await Open();
        await ResumeFlying(id);
        Assert.Null(await _rig.Ask("connect"));
        Assert.True(await _rig.Filings());
        Assert.NotNull(await _rig.Ask("connect"));
    }
}
