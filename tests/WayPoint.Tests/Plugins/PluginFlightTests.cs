using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;
using Xunit.Abstractions;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// X19, X20 and risk 2: the example flight with plugins that are asked at each sample, on the worker's own loop, as the
/// contracts will be once a product stands behind one.
/// </summary>
public sealed class PluginFlightTests(ITestOutputHelper output)
{
    private static readonly SourcePlan Plan = new("1", null, null, "XEXA", "XEXB", null, null, null);

    private static readonly int SamplesOfTheFlight = Support.Example().Signals().OfType<SimSampled>().Count();

    private static async Task<(JsonElement Debrief, int Samples)> Fly(PluginRegistry registry, Action<SimSample> onTheLoop)
    {
        var source = new PumpedSource();
        await using var host = await Host.Start(source, plugins: registry);
        var asked = new List<Task>();
        var state = await host.Fly(source, Support.Example(), s => s.GetProperty("flight").ValueKind != JsonValueKind.Null
            && s.GetProperty("flight").GetProperty("status").GetString() == "completed" && s.GetProperty("recorder").GetProperty("state").GetString() == "idle",
            sent: s => asked.Add(host.Command((_, _) => { onTheLoop(s.Sample); return true; })));
        await Task.WhenAll(asked);
        using var debrief = await host.Http.GetAsync($"/api/flights/{state.GetProperty("flight").GetProperty("id").GetString()}/debrief");
        Assert.Equal(HttpStatusCode.OK, debrief.StatusCode);
        return (JsonDocument.Parse(await debrief.Content.ReadAsStringAsync()).RootElement, asked.Count);
    }

    /// <summary>One call for each member of each contract and action.</summary>
    private static Func<SimSample, IEnumerable<(string Contract, Func<Task<string?>> Ask)>> EveryCall(PluginRegistry registry)
    {
        static string? Said<T>(Answer<T> answer) where T : notnull => answer.CantTell;
        var flight = new FlightRoles(registry);
        var id = registry.All.Single().Id;
        flight.Choose<IFlyingNetwork>(id);
        flight.Choose<IAirline>(id);
        flight.Choose<IPlanSource>(id);
        var (samples, network, airline, plans) = (registry.Filling<IReadsSample>().Single(), flight.Of<IFlyingNetwork>()!, flight.Of<IAirline>()!, flight.Of<IPlanSource>()!);
        var actions = new PluginActions(_ => true);

        (string, Func<Task<string?>>) Loop<T, TValue>(Filled<T> part, Func<T, Answer<TValue>> call) where T : class, IContract where TValue : notnull =>
            (typeof(T).Name, () => Task.FromResult(Said(part.Ask(call))));
        (string, Func<Task<string?>>) Long<T, TValue>(Filled<T> part, Func<T, CancellationToken, Task<Answer<TValue>>> call) where T : class, IContract where TValue : notnull =>
            (typeof(T).Name, async () => Said(await part.AskAsync(call, default)));
        (string, Func<Task<string?>>) Act<T>(Func<T, CancellationToken, Task<Answer<ActState>>> call) where T : class, IAct =>
            (typeof(T).Name, async () => Said(await actions.DoAsync(flight, call, default)));

        return sample =>
        [
            Loop(samples, p => p.Height(sample)),
            Loop(network, p => Answer.Of(p.Facts)), Long(network, (p, ct) => p.OnlineAsync(ct)), Long(network, (p, ct) => p.MineAsync("1", ct)),
            Long(network, (p, ct) => p.FiledAsync("1", ct)), Long(network, (p, ct) => p.StationsAsync(ct)), Loop(network, p => p.KindOf("XEXA")),
            Long(network, (p, ct) => p.OutlinesAsync(ct)), Long(network, (p, ct) => p.AtisAsync("XEXA", ct)), Long(network, (p, ct) => p.HistoryAsync("1", ct)),
            Long(network, (p, ct) => p.EventsAsync(ct)), Loop(network, p => p.MapLink("WPT101")),
            Loop(airline, p => Answer.Of(p.Facts)), Long(airline, (p, ct) => p.PlaceAsync(ct)), Long(airline, (p, ct) => p.FlightsAsync("XEXA", ct)),
            Long(airline, (p, ct) => p.AircraftAsync(new(null, "XEXA", "XEXB", [], null), ct)), Long(airline, (p, ct) => p.BookingsAsync(ct)),
            Long(airline, (p, ct) => p.AirlinesAsync(ct)), Long(airline, (p, ct) => p.EventsAsync(ct)),
            Loop(plans, p => Answer.Of(p.Facts)), Long(plans, (p, ct) => p.ProveAsync("example", ct)), Long(plans, (p, ct) => p.LatestAsync("example", ct)),
            Long(plans, (p, ct) => p.TaggedAsync("example", "tag", ct)), Long(plans, (p, ct) => p.TypesAsync(ct)), Long(plans, (p, ct) => p.AirframesAsync("XTWN", ct)),
            Act<IFilesPlans>((p, ct) => p.FileAsync(new("WPT101", "XEXA", "XEXB", null, null, null, null, null, null, null, null, null, null), ct)),
            Act<IBooksFlights>((p, ct) => p.BookAsync(new("XEXA", "XEXB", "X-EXMP", null, null, null), ct)), Act<IJumpseats>((p, ct) => p.JumpseatAsync("XEXA", ct)),
            Act<ISendsPlans>((p, ct) => p.SendAsync(new("1", "example"), ct)),
            Act<IMakesPlans>((p, ct) => p.MakeAsync(new("XEXA", "XEXB", null, null, null, null, null, null, null, "tag"), ct)),
        ];
    }

    /// <summary>To wake another thread and hear back takes about 15 us where a core is free for it, and 30 us and more where none is.</summary>
    private static readonly TimeSpan FreeCore = TimeSpan.FromMicroseconds(20);

    /// <summary>What it takes to have another thread do nothing and say so, in stretches of 50 times.</summary>
    private static List<TimeSpan> BareChanges()
    {
        using var go = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        var over = false;
        var other = new Thread(() =>
        {
            while (true)
            {
                go.Wait();
                go.Reset();
                if (over) return;
                done.Set();
            }
        }) { IsBackground = true };
        other.Start();
        List<TimeSpan> took = [];
        for (var stretch = 0; stretch < 60; stretch++)
        {
            var all = TimeSpan.Zero;
            for (var i = 0; i < 50; i++)
            {
                // Between two samples the other thread has gone to sleep, so here too.
                var rested = Stopwatch.GetTimestamp();
                while (Stopwatch.GetElapsedTime(rested) < TimeSpan.FromMicroseconds(300)) Thread.SpinWait(20);
                var began = Stopwatch.GetTimestamp();
                go.Set();
                done.Wait();
                done.Reset();
                all += Stopwatch.GetElapsedTime(began);
            }
            took.Add(all);
        }
        over = true;
        go.Set();
        other.Join();
        return took;
    }

    [Fact]
    public async Task With_a_plugin_that_throws_in_every_contract_the_example_flight_runs_to_its_debrief()
    {
        const string marker = @"C:\Example\marker";
        var (registry, log) = Started([Whatever.Make(Manifested("throws", PluginKind.App, [.. Capability.Actions]), _ => throw new InvalidOperationException(marker))],
            new() { SimLoop = TimeSpan.FromSeconds(30) });
        var calls = EveryCall(registry);
        // No contract and no member is left out of this test.
        var parts = typeof(IPlugin).Assembly.GetTypes().Append(typeof(IReadsSample))
            .Where(t => t.IsInterface && (t.IsAssignableTo(typeof(IContract)) || t.IsAssignableTo(typeof(IAct))) && t.GetMethods().Length > 0).ToList();
        Assert.Equal(parts.Select(t => (t.Name, t.GetMethods().Length)).Order(), calls(Support.Ground()).GroupBy(c => c.Contract).Select(g => (g.Key, g.Count())).Order());

        var answers = new ConcurrentBag<Task<string?>>();
        var (debrief, samples) = await Fly(registry, sample => { foreach (var (_, ask) in calls(sample)) answers.Add(ask()); });

        Assert.Equal(JsonValueKind.Object, debrief.ValueKind);
        Assert.True(samples >= SamplesOfTheFlight, $"{samples} samples");
        var said = await Task.WhenAll(answers);
        // Not one value came of it, and each answer has its reason.
        Assert.All(said, s => Assert.StartsWith("Example throws ", s));
        Assert.All(parts, p => Assert.True(registry.All[0].Counts[p.Name].Off, p.Name));
        // For each contract the failure once, by its kind, and that it is off now.
        Assert.Equal(parts.SelectMany(p => new[]
        {
            $"Plugin throws: {p.Name} failed (InvalidOperationException).",
            $"Plugin throws: {p.Name} is off until wayPoint restarts, after 3 failures in a row (InvalidOperationException).",
        }).Order(), log.Order());
    }

    [Fact]
    public async Task A_plugin_that_never_returns_holds_the_sim_loop_for_one_call_of_the_whole_flight()
    {
        using var never = new ManualResetEventSlim();
        var plugin = new TestPlugin(Manifested("hangs"), _ => { never.Wait(); return Answer.Of(1.0); });
        // The program's own limits.
        var (registry, log) = Started([plugin]);
        var part = registry.Filling<IReadsSample>().Single();
        var known = 0;
        var (_, samples) = await Fly(registry, sample => known += part.Ask(p => p.Height(sample)).Known ? 1 : 0);
        var count = part.Plugin.Counts["IReadsSample"];
        never.Set();

        // Every sample was taken. The plugin was called once, given up at the limit, and twice more not waited for: then it was off.
        Assert.True(samples >= SamplesOfTheFlight, $"{samples} samples");
        Assert.Equal((0, 1, 1L, 3L, true), (known, plugin.Asked, count.Calls, count.Failures, count.Off));
        Assert.Equal(["Plugin hangs: IReadsSample failed (no answer in time).", "Plugin hangs: IReadsSample failed (still busy).",
            "Plugin hangs: IReadsSample is off until wayPoint restarts, after 3 failures in a row (still busy)."], log);
        Assert.Contains("stopped answering", PluginCatalogue.Of(registry).Plugins[0].Reason);
    }

    /// <summary>
    /// The example flight through the worker, from its first signal to its last sample handled: the recording, the stages and
    /// the state for the page at each sample, on a store of its own. No web server, no page and no plugin.
    /// </summary>
    /// <returns>For each stretch of 50 samples what it took in all, and what the plugins held the loop for in it.</returns>
    private static async Task<List<(TimeSpan Took, TimeSpan OnTheLoop)>> Replay(IReadOnlyList<SimSignal> signals, PluginRegistry registry)
    {
        using var rig = new Rig();
        var source = new PumpedSource();
        await using var worker = new WayPoint.App.SessionWorker(rig.Session, source, new WayPoint.App.SnapshotHub());
        worker.Start();
        var sink = await source.Sink;
        var parts = registry.Filling<IReadsSample>();
        List<(TimeSpan, TimeSpan)> stretches = [];
        List<Task> asked = [];
        var (asking, samples, began) = (TimeSpan.Zero, 0, Stopwatch.GetTimestamp());
        async Task Stretch()
        {
            await worker.Command((_, _) => true);
            stretches.Add((Stopwatch.GetElapsedTime(began), asking));
            (asking, began) = (TimeSpan.Zero, Stopwatch.GetTimestamp());
        }
        foreach (var signal in signals)
        {
            var ahead = signal.At - source.Hand.GetUtcNow();
            if (ahead > TimeSpan.Zero) source.Hand.Advance(ahead);
            sink.TryWrite(signal);
            if (signal is not SimSampled { Sample: var sample }) continue;
            if (parts.Count > 0) asked.Add(worker.Command((_, _) =>
            {
                var (from, handed) = (Stopwatch.GetTimestamp(), CallLane.Handed);
                parts.AskEach(p => p.Height(sample));
                asking += Stopwatch.GetElapsedTime(from);
                // Ten plugins cost the loop one change of threads, as one does.
                Assert.Equal(1, CallLane.Handed - handed);
                return true;
            }));
            // As in Pumped.Fly, the worker's queue is kept short.
            if (++samples % 50 == 0) await Stretch();
        }
        await Stretch();
        await Task.WhenAll(asked);
        return stretches;
    }

    /// <summary>
    /// Measured: what one replay with an empty registry takes in all, and what ten plugins that do nothing hold the worker's
    /// loop for in all over the same replay, each asked at each sample. That is timed on the loop, from before the calls are
    /// handed to the spare thread until the answers are there, so the change of threads and every hiccup in it count.
    /// The two totals are not taken as the difference of two replays: that is smaller than how much two equal ones differ, and
    /// the test's own way onto the loop would count too.
    /// A busy PC only ever adds, so of each stretch of the flight the least disturbed round stands, in both totals alike; and
    /// a busy PC gets more rounds before the test fails.
    /// A PC without a free core can't be judged by time at all: there a change of threads waits for its turn, whoever asks for
    /// it. That is told by changes of threads without any of wayPoint's code, timed beside each round. Then the counts alone
    /// decide, which hold on every PC: one change of threads for a sample, and one call to each plugin.
    /// </summary>
    [Fact]
    public async Task Ten_plugins_that_do_nothing_add_less_than_a_twentieth_to_the_replay()
    {
        var plugins = Enumerable.Range(0, 10).Select(i => new TestPlugin(Manifested($"idle{i}"))).ToList();
        var (registry, _) = Started(plugins, new() { SimLoop = TimeSpan.FromSeconds(30) });
        var (empty, _) = Started([]);
        var signals = Support.Example().Signals().ToList();
        static List<TimeSpan> Least(IEnumerable<TimeSpan> now, List<TimeSpan>? before) =>
            before is null ? now.ToList() : now.Zip(before, (a, b) => a < b ? a : b).ToList();
        static TimeSpan Sum(IEnumerable<TimeSpan> all) => all.Aggregate(TimeSpan.Zero, (a, b) => a + b);
        List<TimeSpan>? without = null, with = null, bare = null;
        var (alone, added, rounds) = (TimeSpan.Zero, TimeSpan.Zero, 0);
        while (rounds < 2 || (rounds < 8 && added / alone > 0.05))
        {
            rounds++;
            without = Least((await Replay(signals, empty)).Select(s => s.Took), without);
            with = Least((await Replay(signals, registry)).Select(s => s.OnTheLoop), with);
            bare = Least(BareChanges(), bare);
            (alone, added) = (Sum(without), Sum(with));
        }
        var change = Sum(bare!) / (bare!.Count * 50);
        var judged = change <= FreeCore;
        var said = $"empty registry {alone.TotalMilliseconds:0} ms, ten idle plugins {added.TotalMilliseconds:0} ms more: {added / alone:P1}, {rounds} rounds; a bare change of threads {change.TotalMicroseconds:0.0} us, {(judged ? "a free core" : "no free core")}";
        output.WriteLine(said);
        Assert.True(added / alone <= 0.05 || !judged, said);
        // Counted, not timed: each was called once for a sample, and nothing was given up.
        Assert.All(plugins, p => Assert.Equal(SamplesOfTheFlight * rounds, p.Asked));
        Assert.All(registry.All, p => Assert.Equal(0, p.Counts["IReadsSample"].Failures));
    }
}
