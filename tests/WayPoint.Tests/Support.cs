using WayPoint.Core.Plugins.Contracts;
using System.Diagnostics;
using System.Threading.Channels;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Tests;

/// <summary>The ids of the programs, as the pilots' settings hold them.</summary>
internal static class ProgramId
{
    public const string Msfs2024 = "msfs2024", Gsx = "gsx", Any2Gsx = "any2gsx", ActiveSky = "activeSky", SimBrief = "simbrief", VPilot = "vpilot", Pegasus = "pegasus";

    public static IReadOnlyList<string> All { get; } = [Msfs2024, Gsx, Any2Gsx, ActiveSky, SimBrief, VPilot, Pegasus];
}

/// <summary>The plugins of a test, with the ways to fly wayPoint ships unless it has its own.</summary>
internal static class Registries
{
    /// <summary>The ways to fly wayPoint ships.</summary>
    public static ScenarioTable Ways { get; } = WayPoint.App.Services.Ways;

    // For plugins with nothing to wait for: a busy PC uses up none of the time they are given.
    public static TimeProvider Standing { get; } = new ManualClock();

    public static WayPoint.Core.Plugins.PluginRegistry Start(IEnumerable<Func<WayPoint.Core.Plugins.Contracts.IPlugin>> builtIn, Action<string> log,
        Func<WayPoint.Core.Plugins.Contracts.PluginManifest, Type, WayPoint.Core.Plugins.Contracts.IHostService?>? services = null,
        WayPoint.Core.Plugins.PluginLimits? limits = null, TimeProvider? clock = null, ScenarioTable? scenarios = null) =>
        WayPoint.Core.Plugins.PluginRegistry.Start(builtIn, log, services, limits, clock, scenarios ?? Registries.Ways, WayPoint.App.Services.KnownApps);

    /// <summary>The ways to fly wayPoint ships, each with these in the place of the shipped ones it has.</summary>
    public static ScenarioTable With(string? airline = null, string? planner = null, string? network = null, string? client = null, string? tracker = null)
    {
        static string? In(string? shipped, string? instead) => shipped is null ? null : instead ?? shipped;
        return new([.. Registries.Ways.Ids.Select(id => (Id: id, On: Registries.Ways.Of(id))).Select(s => new Scenario(s.Id, s.On with
        {
            Airline = In(s.On.Airline, airline), Planner = In(s.On.Planner, planner), Network = In(s.On.Network, network), Client = In(s.On.Client, client), Tracker = In(s.On.Tracker, tracker),
        }))]) { RealFlights = Registries.Ways.RealFlights };
    }
}

/// <summary>Invented plugins beside the program's own, the ways to fly with them, and what their services answer.</summary>
internal sealed record Guests(IReadOnlyList<Func<WayPoint.Core.Plugins.Contracts.IPlugin>> Plugins, ScenarioTable Ways, Func<HttpRequestMessage, string?> Answers)
{
    public Func<WayPoint.Core.Plugins.Contracts.PluginManifest, WayPoint.Core.Plugins.SecretKey?>? Keys { get; init; }
}

internal static class Support
{
    public static readonly DateTimeOffset T0 = new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Only stops a run that hangs: no test asserts on it, and no limit of the program's is measured with it.</summary>
    public static readonly TimeSpan Hung = TimeSpan.FromSeconds(60);

    /// <summary>The variables of the plugins the program is built with, and with them all that is asked of the sim.</summary>
    public static IReadOnlyList<DeclaredVariable> Declared { get; } = WayPoint.Core.Plugins.PluginRegistry.DeclaredBy(WayPoint.Plugins.BuiltIn.All);
    public static SimReadList Reads { get; } = new(Declared);
    public static WayPoint.Core.Plugins.AircraftProfiles Aircraft { get; } = Registries.Start(WayPoint.Plugins.BuiltIn.All, _ => { }).Profiles;

    /// <summary>The sim and the programs of the built-in plugins.</summary>
    public static ProgramList Programs { get; } = Registries.Start(WayPoint.Plugins.BuiltIn.All, _ => { }).Programs;

    /// <summary>The same programs, each with this process: a stand-in's.</summary>
    public static ProgramList ProgramsRunningAs(string process) =>
        new(Programs.All.Where(id => id != ProgramList.Sim).Select(id => Programs.Find(id)! with { Process = process })) { Plugins = Programs.Plugins, Scenarios = Programs.Scenarios };

    /// <summary>The program's own plugins, started. A busy PC never makes one of them late here.</summary>
    public static WayPoint.Core.Plugins.PluginRegistry BuiltIns(WayPoint.Core.Plugins.ILoopback? loopback = null, WayPoint.Core.Plugins.PluginOutside? outside = null, Func<WayPoint.Core.Plugins.Contracts.PluginManifest, WayPoint.Core.Plugins.IProgramLog?>? logs = null, Guests? guests = null, Action<string>? log = null) =>
        Registries.Start([.. WayPoint.Plugins.BuiltIn.All, .. guests?.Plugins ?? []], log ?? (_ => { }), loopback is null ? null : WayPoint.App.Services.HostParts(loopback, WayPoint.Core.Plugins.PluginPc.Invented(Path.Combine(AppContext.BaseDirectory, "fixtures"), _ => null, logs: logs), outside ?? WayPoint.Core.Plugins.PluginOutside.Nothing, WayPoint.Core.Plugins.PluginPages.Nothing), limits: new() { SimLoop = TimeSpan.FromSeconds(30) }, clock: loopback is null ? Registries.Standing : null, scenarios: guests?.Ways);

    /// <summary>The sample with this value of a plugin's variable, or without one.</summary>
    public static SimSample Own(this SimSample sample, string key, int? value)
    {
        Assert.Contains(Declared, v => v.Key == key);
        var all = sample.Declared.Where(d => d.Key != key).ToDictionary();
        if (value is { } read) all[key] = read;
        return sample with { Declared = all };
    }

    /// <summary>What sentences call the client and the network of the flights here.</summary>
    public static WayPoint.Core.NetworkClient.ClientNames Client { get; } = new("vPilot", "VATSIM");

    /// <summary>The network of the flights here.</summary>
    public static WayPoint.Core.Network.FlownNetwork OnVatsim { get; } = new("vatsim", "VATSIM", TimeSpan.FromSeconds(15));

    public static string ExamplePath => Path.Combine(AppContext.BaseDirectory, "fixtures", "example-flight.jsonl");

    public static FixtureFlight Example()
    {
        using var reader = File.OpenText(ExamplePath);
        return FixtureFlight.Parse(reader, Declared);
    }

    public static FixtureFlight ExampleCantTell()
    {
        using var reader = File.OpenText(Path.Combine(AppContext.BaseDirectory, "fixtures", "example-flight-cant-tell.jsonl"));
        return FixtureFlight.Parse(reader, Declared);
    }

    public static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);

    public static SimSample Ground(double speed = 0, bool engines = false, double lat = -35, double lon = -25) => new()
    {
        AircraftTitle = "Example Twinjet", Latitude = lat, Longitude = lon, AltitudeFt = 500, PressureAltitudeFt = 500,
        HeightAboveGroundFt = 0, GroundSpeedKt = speed, VerticalSpeedFpm = 0, OnGround = true,
        EnginesRunning = [engines, engines, null, null],
    };

    /// <summary>Airborne, with the longitude following the time so the sample is never frozen.</summary>
    public static SimSample Air(double altitude, double t, double agl = 20000) => Ground(300, true) with
    {
        OnGround = false, AltitudeFt = altitude, PressureAltitudeFt = altitude, HeightAboveGroundFt = agl, Longitude = -25 + t * 0.001,
    };

    public const int MsfsLoadSeconds = 38;

    /// <summary>
    /// What MSFS sends from its link until the aircraft stands at <paramref name="stand"/>, as recorded on 19 December 2026:
    /// engines off and speed 0 throughout, and twice "not on ground" for seconds.
    /// Example heights above the sea.
    /// </summary>
    /// <param name="running">The sim's first word on whether it runs; null is none.</param>
    public static IEnumerable<SimSignal> MsfsLoads(DateTimeOffset from, SimSample stand, bool? running = true, bool menuFirst = false)
    {
        DateTimeOffset On(int second) => from.AddSeconds(second);
        SimSampled Seen(int second, SimSample where, bool onGround, double altitude, double height) => new(On(second), where with
        {
            OnGround = onGround, AltitudeFt = altitude, PressureAltitudeFt = altitude, HeightAboveGroundFt = height,
            GroundSpeedKt = 0, EnginesRunning = [false, false, null, null],
        });
        var nowhere = stand with { Latitude = -0.0000002, Longitude = 90.0003 };

        yield return new SimConnected(from, "MSFS 2024");
        yield return new SimFlightLoaded(from, menuFirst, Initial: true);
        if (running is { } runs) yield return new SimRunning(from, runs);
        yield return new SimPaused(from, 8);
        yield return Seen(0, nowhere, true, 303.83, 10.4);
        yield return new SimPaused(On(2), 0);
        for (var t = 2; t <= 6; t++) yield return Seen(t, nowhere, false, 504.13, 210.7);
        yield return new SimPaused(On(7), 8);
        yield return Seen(7, nowhere, false, 504.13, 210.7);
        yield return new SimFlightLoaded(On(19), false, Initial: false);
        yield return new SimPaused(On(20), 0);
        // A sim that said it doesn't run says so once it does.
        if (running == false) yield return new SimRunning(On(20), true);
        yield return Seen(21, stand, true, 500, 10.4);
        for (var t = 25; t <= 36; t++) yield return Seen(t, stand, false, 499.94, 10.4);
        yield return Seen(37, stand, true, 500, 10.4);
    }
}

/// <summary>Feeds a detector one sample a second from a script.</summary>
internal sealed class Flyer(StageDetector? detector = null)
{
    public StageDetector Detector { get; set; } = detector ?? new StageDetector(new StageRules());
    public List<StageChange> Changes { get; } = [];
    public int T { get; set; }

    public FlightStage? Stage => Detector.Stage;
    public IEnumerable<FlightStage?> Stages => Changes.Select(c => c.Stage);

    public Flyer Run(int seconds, Func<int, SimSample> sample, bool paused = false, bool flewHere = false)
    {
        for (var i = 0; i < seconds; i++, T++) Changes.AddRange(Detector.Process(Support.At(T), sample(T), paused, flewHere));
        return this;
    }

    public Flyer Parked(int seconds = 5) => Run(seconds, _ => Support.Ground());
    public Flyer Taxi(int seconds = 10, bool engines = true) => Run(seconds, t => Support.Ground(10, engines, lon: -25 + t * 1e-5));
    public Flyer Level(int seconds, double feet, double agl = 20000) => Run(seconds, t => Support.Air(feet, t, agl));

    /// <summary>Climbs or descends from one altitude to another at <paramref name="fpm"/>.</summary>
    public Flyer Change(double from, double to, double fpm = 2000, double agl = 20000)
    {
        var seconds = (int)(Math.Abs(to - from) / fpm * 60);
        var start = T;
        return Run(seconds, t => Support.Air(from + (to - from) * (t - start + 1) / seconds, t, agl));
    }

    /// <summary>Parked, taxi out, take off and climb to <paramref name="feet"/>.</summary>
    public Flyer TakeOff(double feet) => Parked().Taxi().Change(500, feet);
}

/// <summary>A session on a real store, driven by hand.</summary>
internal sealed class Rig : IDisposable
{
    private readonly TempFolder _folder;
    private readonly bool _ownsFolder;

    /// <param name="quick">For a whole flight whose file is not what the test is about: see <see cref="QuickStore"/>.</param>
    public Rig(TempFolder? folder = null, WayPoint.Core.Setup.SetupSettings? setup = null, WayPoint.Core.Airports.AirportDirectory? directory = null, bool quick = false, WayPoint.Core.Airports.RunwayDirectory? runways = null)
    {
        _ownsFolder = folder is null;
        _folder = folder ?? new TempFolder();
        Store = quick ? QuickStore.Open(_folder.Db) : FlightStore.Open(_folder.Db);
        Recorder = new FlightRecorder(Store);
        // The session tests still cover the SimBrief window, which the program itself no longer opens.
        var plugins = Support.BuiltIns();
        Session = new FlightSession(Recorder, new StageRules(), new SessionRules(), SimSourceKind.Real, setup is null ? null : () => setup, plugins: plugins) { Directory = directory, Runways = runways ?? WayPoint.Core.Airports.RunwayDirectory.Empty, AircraftProfiles = plugins.Profiles };
    }

    public FlightStore Store { get; }
    public FlightRecorder Recorder { get; }
    public FlightSession Session { get; }
    public int T { get; set; }

    public Snapshot Now => Session.Snapshot(Support.At(T));
    public string Id => Now.Flight!.Id;

    public Rig Send(Func<DateTimeOffset, SimSignal> signal)
    {
        Session.Handle(signal(Support.At(T)));
        return this;
    }

    /// <summary>A sim that already holds a flight. A test of Dispatch uses <see cref="Loads"/>.</summary>
    /// <param name="began">When the sim was started. Null: it doesn't say.</param>
    public Rig Connect(int? began = null) => Send(at => new SimConnected(at, "MSFS 2024") { StartedAt = began is { } t ? Support.At(t) : null })
        .Send(at => new SimFlightLoaded(at, false, true)).Send(at => new SimRunning(at, true));

    /// <summary>MSFS starts and loads its flight, with a tick each second.</summary>
    /// <param name="each">What else is done each second, after the tick.</param>
    public Rig Loads(SimSample? stand = null, bool? running = true, bool menuFirst = false, Action? each = null)
    {
        var signals = Support.MsfsLoads(Support.At(T), stand ?? Support.Ground(), running, menuFirst).ToLookup(s => s.At);
        for (var i = 0; i < Support.MsfsLoadSeconds; i++, T++)
        {
            foreach (var signal in signals[Support.At(T)]) Session.Handle(signal);
            Session.Tick(Support.At(T));
            each?.Invoke();
        }
        return this;
    }

    public Rig Close() => Send(at => new SimClosed(at));
    public Rig Load(bool mainMenu = false) => Send(at => new SimFlightLoaded(at, mainMenu, false));
    public Rig Pause(uint flags) => Send(at => new SimPaused(at, flags));

    public Rig Run(int seconds, Func<int, SimSample> sample)
    {
        for (var i = 0; i < seconds; i++, T++)
        {
            Session.Handle(new SimSampled(Support.At(T), sample(T)));
            Session.Tick(Support.At(T));
        }
        return this;
    }

    public Rig Parked(int seconds = 6) => Run(seconds, _ => Support.Ground());
    public Rig Taxi(int seconds = 10) => Run(seconds, t => Support.Ground(10, true, lon: -25 + t * 1e-5));
    public Rig Level(int seconds, double feet = 10000) => Run(seconds, t => Support.Air(feet, t));
    public Rig Climb(int seconds = 60, double from = 500) => Run(seconds, Climbing(from));

    private Func<int, SimSample> Climbing(double from)
    {
        var start = T;
        return t => Support.Air(from + (t - start) * 35, t);
    }

    /// <summary>Lands at the given longitude, taxis in and shuts down.</summary>
    public Rig Land(double lon) => Run(10, _ => Support.Ground(30, true, lon: lon)).Run(10, _ => Support.Ground(0, false, lon: lon));

    public List<object?[]> Query(string sql)
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<object?[]>();
        while (reader.Read())
        {
            var row = new object[reader.FieldCount];
            reader.GetValues(row);
            rows.Add(row);
        }
        return rows;
    }

    public string DbPath => _folder.Db;

    public long Count(string from) => (long)Query($"SELECT count(*) FROM {from}")[0][0]!;

    public void Dispose()
    {
        Store.Dispose();
        if (_ownsFolder) _folder.Dispose();
    }
}

/// <summary>A sim that is not there.</summary>
internal sealed class QuietSource : ISimSource
{
    public SimSourceKind Kind => SimSourceKind.Replay;
    public TimeProvider Clock => TimeProvider.System;
    public async Task RunAsync(ChannelWriter<SimSignal> sink, CancellationToken ct) => await Task.Delay(Timeout.Infinite, ct);
}

/// <summary>The example flight, held back until released. Until then the time is its first moment.</summary>
/// <param name="real">What the replay's seconds are counted on; the PC's clock without one.</param>
/// <param name="from">Where in the flight it begins, in seconds of its clock.</param>
/// <param name="stands">
/// Where the flight stands until <see cref="GoOn"/>, in seconds of its clock, one after the other. For what is only there for a
/// while: placed before its end, a test sees it however slow the PC is. The time stands with it, so no sample is missed, nothing is
/// silent and nothing jumps. The worker's own rounds go on: a stand is to come longer after the thing begins than the pace between
/// two reads, so that what was not read by then is due.
/// </param>
internal sealed class GatedSource(double speed, FixtureFlight? flight = null, TimeProvider? real = null, double from = 0, double[]? stands = null) : ISimSource
{
    private sealed class Held(Func<ReplaySimSource?> source, DateTimeOffset first) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => source()?.Clock.GetUtcNow() ?? first;
    }

    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StandingClock _time = new(real ?? TimeProvider.System, (stands ?? []).Select(s => new TimeSpan((long)Math.Ceiling((s - from) / speed * TimeSpan.TicksPerSecond))));
    private ReplaySimSource? _replay;
    private TimeProvider? _clock;

    public SimSourceKind Kind => SimSourceKind.Replay;
    public TimeProvider Clock => _clock ??= new Held(() => Volatile.Read(ref _replay), Support.At(from));
    public void Release() => _released.TrySetResult();
    /// <summary>Past the next stand, also when the flight has not come to it yet.</summary>
    public void GoOn() => _time.GoOn();

    public async Task RunAsync(ChannelWriter<SimSignal> sink, CancellationToken ct)
    {
        await _released.Task.WaitAsync(ct);
        // Built now, so its clock starts now.
        var replay = new ReplaySimSource(flight ?? Support.Example(), speed, TimeSpan.FromSeconds(from), _time);
        Volatile.Write(ref _replay, replay);
        await replay.RunAsync(sink, ct);
    }
}

/// <summary>
/// Another clock that begins as it is first read and stands at set moments until told to go on, from where it stood. A wait for a
/// moment past the stand does not end before that: a replay counts its waits ahead, and would play on while its time stands.
/// </summary>
/// <param name="stands">As time passed since the first reading.</param>
internal sealed class StandingClock(TimeProvider real, IEnumerable<TimeSpan> stands) : TimeProvider
{
    private readonly object _gate = new();
    private readonly Queue<TimeSpan> _stands = new(stands);
    private readonly List<Wait> _waiting = [];
    /// <summary>
    /// What this thread read last. A replay reads the time and then asks for its wait: counted from that reading, the wait ends where
    /// the replay meant it to, however long the thread was held up in between, and the sample due at the stand itself still comes.
    /// </summary>
    private readonly ThreadLocal<TimeSpan?> _read = new();
    private long? _began;
    private TimeSpan _stood;

    /// <summary>The first reading is the start exactly, so at a stand the time is the stand's.</summary>
    private TimeSpan Unheld
    {
        get
        {
            if (_began is { } began) return real.GetElapsedTime(began) - _stood;
            _began = real.GetTimestamp();
            return TimeSpan.Zero;
        }
    }

    private TimeSpan Passed => Unheld is var passed && _stands.TryPeek(out var stand) && passed > stand ? stand : passed;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            var passed = Passed;
            _read.Value = passed;
            return DateTimeOffset.UnixEpoch + passed;
        }
    }

    public void GoOn()
    {
        lock (_gate)
        {
            if (!_stands.TryPeek(out var stand)) throw new InvalidOperationException("There is no stand left to go on from.");
            if (Unheld > stand) _stood += Unheld - stand;
            _stands.Dequeue();
            Wait[] waits = [.. _waiting];
            _waiting.Clear();
            foreach (var wait in waits) wait.Begin();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var never = dueTime == Timeout.InfiniteTimeSpan;
        if ((dueTime < TimeSpan.Zero && !never) || period != Timeout.InfiniteTimeSpan) throw new NotSupportedException("Only single waits, as a replay's.");
        lock (_gate)
        {
            var wait = new Wait(this, callback, state, never ? TimeSpan.MaxValue : (_read.Value ?? Passed) + dueTime);
            wait.Begin();
            return wait;
        }
    }

    private sealed class Wait(StandingClock clock, TimerCallback callback, object? state, TimeSpan due) : ITimer
    {
        private ITimer? _timer;

        /// <summary>Called in the clock's gate.</summary>
        public void Begin()
        {
            // A flight that ends closed waits for ever.
            if (due == TimeSpan.MaxValue) return;
            if (clock._stands.TryPeek(out var stand) && due > stand) clock._waiting.Add(this);
            // Read once: a second reading may be past the wait's end, and a wait of less than nothing is refused or never ends.
            else _timer = clock.Real.CreateTimer(callback, state, due - clock.Passed is var left && left > TimeSpan.Zero ? left : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
        public void Dispose()
        {
            lock (clock._gate)
            {
                clock._waiting.Remove(this);
                _timer?.Dispose();
            }
        }
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }

    private TimeProvider Real => real;
}

internal static class Pumped
{
    /// <summary>
    /// Plays <paramref name="flight"/> into <paramref name="source"/>, moving its clock to each signal, at the pace the worker takes it:
    /// every <paramref name="every"/> samples the last one written has to be in before more are written. After the flight its last
    /// sample keeps coming, a second apart, as a replay's does, until <paramref name="done"/> holds for the state.
    /// <paramref name="sent"/> is told of each sample once it is written.
    /// No wall-clock time is waited for and the worker's queue never holds more than a few dozen samples.
    /// </summary>
    public static async Task<System.Text.Json.JsonElement> Fly(this Host host, PumpedSource source, FixtureFlight flight,
        Func<System.Text.Json.JsonElement, bool> done, int every = 50, int tailSeconds = 7200, Action<SimSampled>? sent = null)
    {
        var sink = await source.Sink;
        var samples = 0;
        SimSampled? last = null;
        async Task<System.Text.Json.JsonElement> In(SimSampled sent)
        {
            for (var tries = 0; ; tries++)
            {
                var state = await host.State();
                if (state.GetProperty("sim").GetProperty("lastSampleAt") is { ValueKind: System.Text.Json.JsonValueKind.String } at
                    && at.GetDateTimeOffset() >= sent.At) return state;
                Assert.True(tries < 5000, $"the sample at {sent.At:o} never arrived");
            }
        }
        void Write(SimSignal signal)
        {
            var ahead = signal.At - source.Hand.GetUtcNow();
            if (ahead > TimeSpan.Zero) source.Hand.Advance(ahead);
            sink.TryWrite(signal);
            if (signal is SimSampled one) sent?.Invoke(one);
        }
        foreach (var signal in flight.Signals())
        {
            Write(signal);
            if (signal is not SimSampled sampled) continue;
            last = sampled;
            if (++samples % every == 0) await In(sampled);
        }
        Assert.NotNull(last);
        var state = await In(last);
        for (var s = 1; !done(state); s++)
        {
            Assert.True(s <= tailSeconds, $"not done {tailSeconds} s after the flight's end: {state}");
            var tail = last with { At = last.At.AddSeconds(s) };
            Write(tail);
            if (s % every == 0) state = await In(tail);
        }
        return state;
    }
}

/// <summary>
/// Runs <see cref="Times"/> times as fast as the PC's clock. For the whole ways in the real browser: the product's own waits
/// (a page is settled after 3 s, a press is given up after 60 s) are nearly all their time. The invented pages' timers run as
/// much faster, so every wait keeps its length against every other. The tests' own time limits stay on the PC's clock.
/// </summary>
internal sealed class QuickClock : TimeProvider
{
    public const int Times = 4;
    private readonly DateTimeOffset _from = System.GetUtcNow();
    private readonly long _began = System.GetTimestamp();

    /// <summary>
    /// Waits that long in the product's time, to show that nothing more happens. The browser and its requests are no faster,
    /// so it is never under 1.5 s of the PC's clock, or under the whole wait where that is shorter.
    /// </summary>
    public static Task Passes(double seconds) => Task.Delay(TimeSpan.FromSeconds(Math.Max(seconds / Times, Math.Min(seconds, 1.5))));

    public override DateTimeOffset GetUtcNow() => _from + System.GetElapsedTime(_began) * Times;
    public override long GetTimestamp() => _began + (System.GetTimestamp() - _began) * Times;
    public override long TimestampFrequency => System.TimestampFrequency;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        new Quick(System.CreateTimer(callback, state, Real(dueTime), Real(period)));

    private static TimeSpan Real(TimeSpan time) => time == Timeout.InfiniteTimeSpan ? time : time / Times;

    private sealed class Quick(ITimer inner) : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(Real(dueTime), Real(period));
        public void Dispose() => inner.Dispose();
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}

/// <summary>Time moves only when told to; timers fire as it passes them, a periodic one once in each move that passes it.</summary>
internal sealed class ManualClock : TimeProvider
{
    private readonly object _gate = new();
    private readonly List<Timer> _timers = [];
    private DateTimeOffset _now = Support.T0;
    private long _ticks;

    public int TimersCreated { get; private set; }
    public List<TimeSpan> Delays { get; } = [];

    public override DateTimeOffset GetUtcNow() { lock (_gate) return _now; }

    /// <summary>The monotonic count, moved by <see cref="Advance"/> alone: setting the wall clock does not touch it.</summary>
    public override long GetTimestamp() { lock (_gate) return _ticks; }
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>Moves the wall clock only, as setting the PC's clock would.</summary>
    public void SetWall(DateTimeOffset to) { lock (_gate) _now = to; }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (_gate)
        {
            var timer = new Timer(this, callback, state) { Due = _now + dueTime, Period = period };
            _timers.Add(timer);
            TimersCreated++;
            Delays.Add(dueTime);
            return timer;
        }
    }

    public void Advance(TimeSpan by)
    {
        List<Timer> due;
        lock (_gate)
        {
            _now += by;
            _ticks += by.Ticks;
            due = _timers.Where(t => t.Due <= _now).ToList();
            foreach (var t in due)
                if (t.Period > TimeSpan.Zero && t.Period != Timeout.InfiniteTimeSpan) t.Due = _now + t.Period;
                else _timers.Remove(t);
        }
        foreach (var t in due) t.Fire();
    }

    /// <summary>
    /// A window waits for its next look. Not while a look is still at work: a longer wait or a round that comes again and again
    /// does not count, or the time would go on during that look.
    /// </summary>
    private bool Awaited { get { lock (_gate) return _timers.Any(t => t.Period == Timeout.InfiniteTimeSpan && t.Due <= _now + Look); } }

    /// <summary>How long the windows wait between two looks; all of them the same, which TestRunShapeTests checks.</summary>
    internal static readonly TimeSpan Look = WayPoint.Core.Booking.JumpseatWindow.Every;

    /// <summary>
    /// Moves look by look until <paramref name="done"/>. The time stands while a look is still at work, so a busy PC makes no limit
    /// of the program run out early. This clock and the PC's have <paramref name="seconds"/> each.
    /// </summary>
    /// <returns>Whether it was done in that time.</returns>
    public async Task<bool> Until(Func<Task<bool>> done, int seconds)
    {
        var (from, real) = (GetTimestamp(), Stopwatch.StartNew());
        var most = TimeSpan.FromSeconds(seconds);
        while (!await done())
        {
            if (real.Elapsed >= most || GetElapsedTime(from) >= most) return false;
            if (Awaited) Advance(Look);
            await Task.Delay(5);
        }
        return true;
    }

    private sealed class Timer(ManualClock clock, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset Due;
        public TimeSpan Period;
        public void Fire() => callback(state);
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;
        public void Dispose() { lock (clock._gate) clock._timers.Remove(this); }
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}

/// <summary>Invented plan data for the tests.</summary>
internal static class Plans
{
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "fixtures", "simbrief");

    /// <summary>A planned Start with the pilot's choices: X-EXMP, XTWN, departure 11:00 on the day of <see cref="Support.T0"/>.</summary>
    public static StartRequest Start(string scenario, string callsign = "XMP123", string from = "XEXA", string to = "XEXB") =>
        new(scenario, from, to) { Registration = "X-EXMP", AircraftType = "XTWN", Callsign = callsign, DepartureTime = "11:00" };
    public static string Text(string file, string staticId = "wp-test") => File.ReadAllText(Path.Combine(Folder, file)).Replace("{static_id}", staticId);

    public static WayPoint.Core.Plans.PlanAnswer.Got Read(string file, string staticId = "wp-test")
    {
        var raw = Text(file, staticId);
        return new(Plugins.SimBriefPlugged.Plan(raw), raw);
    }

    /// <summary>Settings of today's shape with every switch off, so a test turns on what it is about.</summary>
    public static WayPoint.Core.Setup.SetupSettings Off => WayPoint.Core.Setup.SetupSettings.Empty with
    {
        MakePlan = false, BookForMe = false, StartTools = false, CloseTools = false, HandleTracker = false, SubmitReport = false,
    };

    public static WayPoint.Core.Setup.SetupSettings Setup => Off with
    {
        Stored = true, StartTools = true,
        Tools = new Dictionary<string, bool> { ["msfs2024"] = true, ["gsx"] = true, ["any2gsx"] = true, ["activeSky"] = true },
        Planner = WayPoint.Core.Setup.PlannerId.Parse("example-pilot"),
        FileForMe = false, ConnectForMe = false,
    };
}

/// <summary>A store that fails the next save or load, or every one of them when told to.</summary>
internal sealed class FailsOnce(IFlightStore inner) : IFlightStore
{
    public bool Fail, FailNetwork, FailPlan, FailCancelled;
    /// <summary>Every network load fails, and each one is counted.</summary>
    public bool FailNetworkAlways;
    public int NetworkLoads;
    public StoredFlight? Load(string id) => inner.Load(id);
    public IReadOnlyList<RecentFlight> LoadRecent(int count) => inner.LoadRecent(count);
        public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => inner.LoadNewest(source, count, completedOnly);
        public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => inner.LoadAirports(source, flightIds);
    public StoredFlight? LoadUnfinished() => inner.LoadUnfinished();
    public IReadOnlyList<TrackRow> LoadTrack(string id) => inner.LoadTrack(id);
    public void Save(FlightBatch batch)
    {
        if (Fail) { Fail = false; throw new StoreException("store-unavailable", "no"); }
        inner.Save(batch);
    }
    public void RequestResume(string id, DateTimeOffset at) => inner.RequestResume(id, at);
    public void Resume(ResumeBatch batch) => inner.Resume(batch);
    public void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) => inner.EndAsIncomplete(id, kept);
    public void Cancel(string id, CancelledFlight cancelled) => inner.Cancel(id, cancelled);
    public IReadOnlyList<CancelledFlight> LoadCancelled() =>
        Once(ref FailCancelled) ? throw new StoreException("store-unavailable", "no") : inner.LoadCancelled();
    public void Discard(string id) => inner.Discard(id);
    public void SavePlan(string flightId, PlanRecord plan) => inner.SavePlan(flightId, plan);
    public PlanRecord? LoadPlan(string flightId) =>
        Once(ref FailPlan) ? throw new StoreException("store-unavailable", "no") : inner.LoadPlan(flightId);
    private static bool Once(ref bool flag) => flag && Clear(ref flag);
    private static bool Clear(ref bool flag) { flag = false; return true; }
    public NetworkRows LoadNetwork(string flightId) =>
        (++NetworkLoads > 0 && FailNetworkAlways) || Once(ref FailNetwork) ? throw new StoreException("store-unavailable", "no") : inner.LoadNetwork(flightId);
    public IReadOnlyList<EventRow> LoadEvents(string id) => inner.LoadEvents(id);
    public IReadOnlyList<WayPoint.Core.Insights.Metric> LoadMetrics(string flightId) => inner.LoadMetrics(flightId);
    public void SaveMetrics(string flightId, IReadOnlyList<WayPoint.Core.Insights.Metric> metrics) => inner.SaveMetrics(flightId, metrics);
    public IReadOnlyList<EarlierFlight> LoadEarlier(string flightId) => inner.LoadEarlier(flightId);
    public IReadOnlyList<EarlierFlight> LoadCompleted(string source) => inner.LoadCompleted(source);
    public TrackEnds LoadEnds(string id) => inner.LoadEnds(id);
    public IReadOnlyList<CoachingRow> LoadCoaching() => inner.LoadCoaching();
    public void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) => inner.SaveCoaching(kind, rows);
    public DateTimeOffset? LoadSince(string topic) => inner.LoadSince(topic);
    public IReadOnlyList<ImportedSession> LoadImported(string origin) => inner.LoadImported(origin);
    public int SaveImported(string origin, string source, IReadOnlyList<WayPoint.Core.Network.HistorySession> sessions, DateTimeOffset at) => inner.SaveImported(origin, source, sessions, at);
    public int RemoveImported(string origin) => inner.RemoveImported(origin);
    public void SaveReal(string flightId, string provider, string kind, string body, string? attribution, DateTimeOffset receivedAt) => inner.SaveReal(flightId, provider, kind, body, attribution, receivedAt);
    public WayPoint.Core.Recording.RealRow? LoadReal(string flightId, string kind) => inner.LoadReal(flightId, kind);
    public int PurgeReal(DateTimeOffset now) => inner.PurgeReal(now);
    public bool RebuildOnce() => inner.RebuildOnce();
    public void SaveTwin(string flightId, WayPoint.Core.Recording.TwinRecord twin) => inner.SaveTwin(flightId, twin);
    public WayPoint.Core.Recording.TwinRecord? LoadTwin(string flightId) => inner.LoadTwin(flightId);
    public WayPoint.Core.Recording.ApproachRecord? LoadApproach(string flightId) => inner.LoadApproach(flightId);
    public void SaveApproach(string flightId, WayPoint.Core.Recording.ApproachRecord approach) => inner.SaveApproach(flightId, approach);
    public WayPoint.Core.Recording.BriefingRecord? LoadBriefing(string flightId) => inner.LoadBriefing(flightId);
    public void SaveBriefing(string flightId, WayPoint.Core.Recording.BriefingRecord briefing) => inner.SaveBriefing(flightId, briefing);
    public IReadOnlyList<string> TwinsAwaitingFull(DateTimeOffset since) => inner.TwinsAwaitingFull(since);
    public void SaveCall(string provider, string call, int credits, DateTimeOffset at) => inner.SaveCall(provider, call, credits, at);
    public int CreditsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CreditsBetween(provider, from, to);
    public int CallsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CallsBetween(provider, from, to);
    public DateTimeOffset? HeldUntil(string provider) => inner.HeldUntil(provider);
    public void Hold(string provider, DateTimeOffset until) => inner.Hold(provider, until);
    public void Unhold(string provider) => inner.Unhold(provider);
    public void Dispose() { }
}

internal sealed class NoSimBrief : IPlanReads
{
    public string Planner => "SimBrief";

    public Task<PlanAnswer> ReadByIdAsync(PlannerId id, string staticId, CancellationToken ct) => ReadLatestAsync(id, ct);

    public Task<PlanAnswer> ReadLatestAsync(PlannerId id, CancellationToken ct) =>
        Task.FromResult<PlanAnswer>(new PlanAnswer.NoAnswer("x"));
}

/// <summary>The invented pilot and filing of the online flights.</summary>
internal static class NetFacts
{
    public const string Cid = "9000001";
    public static readonly Filing Filed = new("XAMPLE1", "XEXA", "XEXB", "XEXC", "25000", "XTWN", "XAAAB XAAAC XAAAD XAAAE", Support.At(40));
    public static NetworkPilot Pilot(Filing? plan = null, string cid = Cid) => new(cid, "XAMPLE1", "2000", "4021", plan ?? Filed with { FiledAt = null });
}

/// <summary>A PIN store in memory. It can be told to fail or to hold a file that can't be read.</summary>
internal sealed class InMemoryPinStore : WayPoint.Core.Lock.IPinStore
{
    public WayPoint.Core.Lock.PinFile State { get; set; } = WayPoint.Core.Lock.PinFile.None;
    public WayPoint.Core.Lock.PinRecord? Record { get; set; }
    public bool FailSave, FailDelete;
    public int Loads;

    public (WayPoint.Core.Lock.PinFile State, WayPoint.Core.Lock.PinRecord? Record) Load() { Loads++; return (State, Record); }

    public bool Save(WayPoint.Core.Lock.PinRecord record)
    {
        if (FailSave) return false;
        Record = record;
        State = WayPoint.Core.Lock.PinFile.Held;
        return true;
    }

    public bool Delete()
    {
        if (FailDelete) return false;
        Record = null;
        State = WayPoint.Core.Lock.PinFile.None;
        return true;
    }
}

/// <summary>Reversible and readable by nobody: bytes flipped and marked. Never DPAPI.</summary>
internal sealed class InMemoryDeviceStore : WayPoint.Core.Lock.IDeviceStore
{
    public List<WayPoint.Core.Lock.DeviceRecord> Kept { get; set; } = [];
    public bool FailSave;
    public int Saves;

    public IReadOnlyList<WayPoint.Core.Lock.DeviceRecord> Load() => Kept.ToList();

    public bool Save(IReadOnlyList<WayPoint.Core.Lock.DeviceRecord> records)
    {
        Saves++;
        if (FailSave) return false;
        Kept = records.ToList();
        return true;
    }
}

internal sealed class FakeProtector : WayPoint.Core.Lock.IProtector
{
    public bool Fail;
    public byte[] Protect(byte[] plain) => Fail ? throw new System.Security.Cryptography.CryptographicException("no") : [0xA5, .. plain.Select(b => (byte)~b)];
    public byte[] Unprotect(byte[] kept) =>
        Fail || kept.Length == 0 || kept[0] != 0xA5 ? throw new System.Security.Cryptography.CryptographicException("no") : kept.Skip(1).Select(b => (byte)~b).ToArray();
}

/// <summary>PINs for the tests. Use 8 digits wherever a test searches text for the PIN: 4 random digits turn up in timestamps.</summary>
internal static class Pins
{
    public static string NewPin(int digits = 8)
    {
        var text = new char[digits];
        for (var i = 0; i < digits; i++) text[i] = (char)('0' + System.Security.Cryptography.RandomNumberGenerator.GetInt32(10));
        return new string(text);
    }

    /// <summary>A record with few iterations, so a test that tries often doesn't pay a full hash each time.</summary>
    public static WayPoint.Core.Lock.PinRecord Cheap(string pin, int minutes = 15)
    {
        var salt = new byte[16];
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(
            System.Text.Encoding.ASCII.GetBytes(pin), salt, 1000, System.Security.Cryptography.HashAlgorithmName.SHA256, 32);
        return new(new WayPoint.Core.Lock.PinHash(salt, hash, 1000), minutes);
    }
}

internal static class BookSteps
{
    /// <summary>The whole logbook read and worked out, as the background does it step by step. The flights in the order they were worked out.</summary>
    public static IReadOnlyList<string> WorkOutBook(this FlightSession session)
    {
        List<string> done = [];
        var until = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            Assert.True(DateTime.UtcNow < until, "the book is never done");
            while (session.FillBook(10).More) session.KeptPlans.Reading?.Wait(10_000);
            var (turn, work) = session.NextBookWork();
            if (turn is BookTurn.Done or BookTurn.Later) return done;
            if (work is null) session.KeptPlans.Reading?.Wait(10_000);
            else
            {
                if (!session.ReadAll(work)) continue;
                session.BookWorked(work, work.WorkOut());
                done.Add(work.FlightId);
            }
        }
    }

    /// <summary>Its whole track, a part at a time. False: it can't be read now.</summary>
    public static bool ReadAll(this FlightSession session, BookWork work)
    {
        BookTurn turn;
        do turn = session.ReadTrackOf(work);
        while (turn is BookTurn.Again);
        return turn is BookTurn.Work;
    }
}
