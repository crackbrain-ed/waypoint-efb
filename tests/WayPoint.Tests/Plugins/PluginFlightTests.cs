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
        flight.Choose<INetworkClient>(id);
        flight.Choose<IAirline>(id);
        flight.Choose<IPlanSource>(id);
        flight.Choose<IFlightTracker>(id);
        var (samples, network, airline, plans) = (registry.Filling<IReadsSample>().Single(), flight.Of<IFlyingNetwork>()!, flight.Of<IAirline>()!, flight.Of<IPlanSource>()!);
        var (ground, loader) = (registry.Filling<IGroundHandling>().Single(), registry.Filling<ILoadingStatus>().Single());
        var (signIn, planning, filing) = (registry.Filling<ISignInPage>().Single(), registry.Filling<IPlanningPage>().Single(), registry.Filling<IFilingPage>().Single());
        var (guard, tracker) = (registry.Filling<IClosingGuard>().Single(), registry.Filler<IFlightTracker>()!);
        var (sky, forecast, charts) = (registry.Filler<ISimWeather>()!, registry.Filler<IForecast>()!, registry.Filler<ICharts>()!);
        var (real, finds, knows) = (registry.Filling<IRealFlights>().Single(), registry.Filling<IFindsFlights>().Single(), registry.Filling<IKnowsRoutes>().Single());
        var client = flight.Of<INetworkClient>()!;
        var actions = new PluginActions(_ => true);

        (string, Func<Task<string?>>) Loop<T, TValue>(Filled<T> part, Func<T, Answer<TValue>> call) where T : class, IContract where TValue : notnull =>
            (typeof(T).Name, () => Task.FromResult(Said(part.Ask(call))));
        (string, Func<Task<string?>>) Long<T, TValue>(Filled<T> part, Func<T, CancellationToken, Task<Answer<TValue>>> call) where T : class, IContract where TValue : notnull =>
            (typeof(T).Name, async () => Said(await part.AskAsync(call, default)));
        (string, Func<Task<string?>>) Act<T>(Func<T, CancellationToken, Task<Answer<ActState>>> call) where T : class, IAct =>
            (typeof(T).Name, async () => Said(await actions.DoAsync(flight, call, default)));

        return sample =>
        [
            Loop(samples, p => p.Height(sample)), Loop(ground, p => p.Read(new(id, sample))), Long(loader, (p, ct) => p.ReadAsync(ct)),
            Long(guard, (p, ct) => p.WaitAsync(false, ct)), Long(tracker, (p, _) => Task.FromResult(p.Hear(["a line"]))), Long(tracker, (p, ct) => p.LookAsync(null, ct)),
            Act<IStartsFlights>((p, ct) => p.StartAsync(new(1, TrackerStep.Start, null), ct)), Act<ICompletesFlights>((p, ct) => p.CompleteAsync(new(2, TrackerStep.Complete, null), ct)),
            Act<ISubmitsReports>((p, ct) => p.SubmitAsync(new(3, TrackerStep.Submit, null), ct)),
            Long(sky, (p, ct) => p.ReadAsync(["XEXA"], ct)), Long(forecast, (p, ct) => p.ReadAsync(["XEXA"], Support.At(0), ct)), Loop(charts, p => p.Link(new("XEXA", "XEXB", null))),
            Loop(real, p => p.AskTrack("example")), Loop(real, p => p.ReadTrack("{}")), Loop(finds, p => p.AskUsage()), Loop(finds, p => p.ReadUsage("{}")),
            Loop(finds, p => p.AskFlights("XEXA", "XEXB", Support.At(0), Support.At(1), 10)), Loop(finds, p => p.ReadFlights("{}")), Loop(finds, p => p.AskSummary("example")), Loop(finds, p => p.ReadSummary("{}")),
            Loop(knows, p => p.AskRoute("WPT101", null, null)), Loop(knows, p => p.ReadRoute("[]", "WPT101")), Loop(knows, p => p.AskLive("WPT101")), Loop(knows, p => p.ReadLive("{}")),
            Loop(network, p => Answer.Of(p.Facts)), Long(network, (p, ct) => p.LookAsync("1", Support.At(0), ct)), Long(network, (p, ct) => p.PlacesAsync([], ct)), Long(network, (p, ct) => p.AreasAsync(ct)),
            Long(network, (p, ct) => p.FiledAsync("1", ct)), Long(network, (p, ct) => p.PastFilingsAsync("1", ct)), Loop(network, p => p.KindOf("XEXA")),
            Long(network, (p, ct) => p.HoursAsync("1", ct)), Long(network, (p, ct) => p.AtisAsync(ct)), Long(network, (p, ct) => p.HistoryAsync("1", 0, 100, ct)),
            Long(network, (p, ct) => p.EventsAsync(ct)),
            Loop(airline, p => Answer.Of(p.Facts)), Long(airline, (p, ct) => p.PlaceAsync(ct)), Long(airline, (p, ct) => p.FlightsAsync("XEXA", ct)),
            Long(airline, (p, ct) => p.AircraftAsync(new(null, "XEXA", "XEXB", [], null), ct)), Long(airline, (p, ct) => p.BookingsAsync(ct)),
            Long(airline, (p, ct) => p.AirlinesAsync(ct)), Long(airline, (p, ct) => p.EventsAsync(ct)),
            Loop(registry.Filling<IAirlinePages>().Single(), p => p.Read("https://site.example/", "{}")), Loop(registry.Filling<IAirlinePages>().Single(), p => p.ReadEvents("https://site.example/", "{}")),
            Loop(plans, p => Answer.Of(p.Facts)), Long(plans, (p, ct) => p.LatestAsync("example", ct)),
            Long(plans, (p, ct) => p.TaggedAsync("example", "tag", ct)), Long(plans, (p, ct) => p.RecentAsync("example", ct)), Long(registry.Filling<IReadsKeptPlans>().Single(), (p, ct) => p.KeptAsync("{}", ct)), Long(plans, (p, ct) => p.AirframesAsync(ct)),
            Loop(client, p => Answer.Of(p.Facts)), Loop(client, p => p.Hear("hello")),
            Act<IConnects>((p, ct) => p.ConnectAsync(new(1, "WPT101", "XTWN", null), ct)), Act<IDisconnects>((p, ct) => p.DisconnectAsync(2, ct)),
            Loop(signIn, p => p.Judge(new("https://site.example/", "https://site.example/", false, "{}"))),
            Loop(planning, p => p.Read("{}")),
            Act<IFilesPlans>((p, ct) => p.FileAsync(new("WPT101", "XTWN", "XEXA", "XEXB", "", "F250", "1003", "DCT", null, null, null, null, null, null, null), null!, ct)),
            Loop(filing, p => p.Read("{}")),
            Act<IBooksFlights>((p, ct) => p.BookAsync(new("XEXA", "XEXB", "X-EXMP", null, null, null), null!, ct)), Act<IJumpseats>((p, ct) => p.JumpseatAsync("XEXA", null!, ct)), Act<ISwitchesAirlines>((p, ct) => p.SwitchAsync("Sample Air", null!, ct)),
            Loop(registry.Filling<IBookingPage>().Single(), p => p.Read("{}")), Loop(registry.Filling<IJumpseatPage>().Single(), p => p.Read("{}")),
            Act<ISendsPlans>((p, ct) => p.SendAsync(new("1", "example"), ct)),
            Act<IMakesPlans>((p, ct) => p.MakeAsync(new("XEXA", "XEXB", null, null, null, null, null, null, null, null, "tag"), null!, ct)),
        ];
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
    /// the state for the page at each sample, on a store of its own. No web server, no page and no plugin but the registry's.
    /// </summary>
    /// <returns>What the replay took in all, and for each sample what the plugins held the loop for.</returns>
    private static async Task<(TimeSpan Took, List<TimeSpan> OnTheLoop)> Replay(IReadOnlyList<SimSignal> signals, PluginRegistry registry)
    {
        using var rig = new Rig();
        var source = new PumpedSource();
        await using var worker = new WayPoint.App.SessionWorker(rig.Session, source, new WayPoint.App.SnapshotHub());
        worker.Start();
        var sink = await source.Sink;
        var parts = registry.Filling<IReadsSample>();
        List<TimeSpan> held = [];
        List<Task> asked = [];
        var (samples, began) = (0, Stopwatch.GetTimestamp());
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
                held.Add(Stopwatch.GetElapsedTime(from));
                // Ten plugins cost the loop one change of threads, as one does.
                Assert.Equal(1, CallLane.Handed - handed);
                return true;
            }));
            // As in Pumped.Fly, the worker's queue is kept short.
            if (++samples % 50 == 0) await worker.Command((_, _) => true);
        }
        await worker.Command((_, _) => true);
        await Task.WhenAll(asked);
        return (Stopwatch.GetElapsedTime(began), held);
    }

    /// <summary>
    /// The sim gives one sample a second (SimConnectLink asks for its values by SIMCONNECT_PERIOD.SECOND), so the loop has a
    /// second for each. A thousandth of it is for the plugins: twenty times and more what ten of them were measured to take, and far
    /// below anything a pilot could notice.
    /// </summary>
    private static readonly TimeSpan MostForASample = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// What decides on every PC is counted: one change of threads for a sample, one call to each plugin, no failure.
    /// The time is the median of what ten plugins hold the loop for at a sample, from before the calls are handed to the
    /// spare thread until the answers are there: a hiccup of a busy PC is in a few samples and does not move it.
    /// The share of a replay is printed and decides nothing: a replay takes four times as long cold as warmed up, while the
    /// plugins take the same.
    /// </summary>
    [Fact]
    public async Task Ten_plugins_that_do_nothing_cost_a_sample_one_change_of_threads_and_less_than_a_millisecond()
    {
        var plugins = Enumerable.Range(0, 10).Select(i => new TestPlugin(Manifested($"idle{i}"))).ToList();
        var (registry, _) = Started(plugins, new() { SimLoop = TimeSpan.FromSeconds(30) });
        var signals = Support.Example().Signals().ToList();
        var (alone, _) = await Replay(signals, Started([]).Registry);
        var (_, held) = await Replay(signals, registry);

        Assert.Equal(SamplesOfTheFlight, held.Count);
        Assert.All(plugins, p => Assert.Equal(SamplesOfTheFlight, p.Asked));
        Assert.All(registry.All, p => Assert.Equal((SamplesOfTheFlight, 0L), (p.Counts["IReadsSample"].Calls, p.Counts["IReadsSample"].Failures)));

        var (median, all) = (held.Order().ElementAt(held.Count / 2), held.Aggregate(TimeSpan.Zero, (a, b) => a + b));
        var said = $"ten idle plugins: {median.TotalMicroseconds:0} us a sample (median of {held.Count}), at most {MostForASample.TotalMicroseconds:0} us; {all.TotalMilliseconds:0} ms in all, {all / alone:P1} of a replay of {alone.TotalMilliseconds:0} ms";
        output.WriteLine(said);
        Assert.True(median <= MostForASample, said);
    }
}
