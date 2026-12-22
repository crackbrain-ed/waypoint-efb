using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K2.3: whatever a plugin does, the caller gets an answer in time. Long limits here unless the limit is what is tested, so a busy PC fails nothing.</summary>
public sealed class GuardTests
{
    private const string Marker = @"C:\Example\marker\key-1234";
    private static readonly PluginLimits Patient = new() { SimLoop = TimeSpan.FromSeconds(30) };

    private static (Filled<IReadsSample> Part, System.Collections.Concurrent.ConcurrentQueue<string> Log) Reads(Func<double, Answer<double>> does, PluginLimits? limits = null)
    {
        var (registry, log) = Started([new TestPlugin(Manifested("one"), s => does(s.AltitudeFt!.Value))], limits ?? Patient);
        return (registry.Filling<IReadsSample>().Single(), log);
    }

    private static Answer<double> At(Filled<IReadsSample> part, double altitude) => part.Ask(p => p.Height(Support.Ground() with { AltitudeFt = altitude }));

    [Fact]
    public void An_answer_comes_through_as_it_was_given()
    {
        var (part, log) = Reads(a => a > 0 ? Answer.Of(a) : Answer.CantTell<double>("The gauge is off."));
        Assert.True(At(part, 500).Is(out var height));
        Assert.Equal(500, height);
        var none = At(part, 0);
        Assert.False(none.Is(out _));
        Assert.Equal((false, "The gauge is off.", true), (none.Known, none.CantTell, none.Given));
        // "Can't tell" is an answer, not a failure.
        for (var i = 0; i < 10; i++) At(part, 0);
        Assert.Equal((12, 0, false), (part.Plugin.Counts["IReadsSample"] is var c ? c.Calls : 0, c.Failures, c.Off));
        Assert.Empty(log);
    }

    [Fact]
    public void After_a_failure_the_value_is_cant_tell_and_not_the_last_good_one()
    {
        var (part, _) = Reads(a => a == 2 ? throw new InvalidOperationException() : a == 3 ? null! : Answer.Of(a));
        Assert.True(At(part, 1).Known);
        foreach (var failing in new[] { 2, 3 })
        {
            var after = At(part, failing);
            Assert.False(after.Is(out _));
            Assert.Equal("Example one could not answer.", after.CantTell);
        }
        // One good answer, and the count of failures in a row begins again.
        Assert.True(At(part, 4).Is(out var value) && value == 4);
        At(part, 2);
        At(part, 2);
        Assert.True(At(part, 5).Known);
        Assert.False(part.Plugin.Counts["IReadsSample"].Off);
    }

    [Fact]
    public void The_log_holds_the_kind_of_failure_and_nothing_it_said()
    {
        var (part, log) = Reads(_ => throw new FileNotFoundException(Marker, Marker, new IOException(Marker)));
        Assert.DoesNotContain("marker", At(part, 1).CantTell);
        Assert.Equal("Plugin one: IReadsSample failed (FileNotFoundException).", Assert.Single(log));
    }

    [Fact]
    public void Three_failures_in_a_row_switch_the_contract_off_until_the_restart()
    {
        var (part, log) = Reads(_ => throw new InvalidOperationException(Marker));
        for (var i = 0; i < 20; i++) Assert.False(At(part, 1).Known);
        var count = part.Plugin.Counts["IReadsSample"];
        Assert.Equal((3, 3, true), (count.Calls, count.Failures, count.Off));
        Assert.Equal("Example one stopped answering. It is off until wayPoint restarts.", At(part, 1).CantTell);
        Assert.Equal(["Plugin one: IReadsSample failed (InvalidOperationException).",
            "Plugin one: IReadsSample is off until wayPoint restarts, after 3 failures in a row (InvalidOperationException)."], log);
    }

    [Fact]
    public void Only_the_contract_that_failed_is_off()
    {
        var (registry, _) = Started([Whatever.Make(Manifested("one", PluginKind.Network),
            m => m.Name == nameof(IReadsSample.Height) ? throw new InvalidOperationException() : Answer.Of(new Uri("https://one.example")))], Patient);
        var reads = registry.Filling<IReadsSample>().Single();
        for (var i = 0; i < 3; i++) reads.Ask(p => p.Height(Support.Ground()));
        Assert.True(registry.All[0].Counts["IReadsSample"].Off);
        Assert.True(registry.Filling<IFlyingNetwork>().Single().Ask(n => n.MapLink("WPT101")).Known);
        var shown = Assert.Single(PluginCatalogue.Of(registry).Plugins);
        Assert.Equal((PluginState.Failed, "Example one stopped answering. It is off until wayPoint restarts."), (shown.State, shown.Reason));
    }

    [Fact]
    public void A_short_call_that_never_returns_is_given_up_and_not_made_again_while_it_hangs()
    {
        using var never = new ManualResetEventSlim();
        var asked = 0;
        var (part, log) = Reads(_ =>
        {
            Interlocked.Increment(ref asked);
            never.Wait();
            return Answer.Of(1.0);
        }, new());
        // On a busy PC the call may not even begin in 50 ms: that is not held against the plugin.
        var first = At(part, 1);
        for (; first.CantTell == "This PC was too busy to ask."; first = At(part, 1)) Assert.False(part.Plugin.Counts["IReadsSample"].Failures > 0);
        Assert.Equal("Example one did not answer in time.", first.CantTell);
        Assert.Equal("Example one did not answer in time.", At(part, 1).CantTell);
        Assert.Equal("Example one did not answer in time.", At(part, 1).CantTell);
        Assert.Contains("stopped answering", At(part, 1).CantTell);
        // It hangs on one thread, however often the loop came by.
        Assert.Equal((1, 1L), (Volatile.Read(ref asked), part.Plugin.Counts["IReadsSample"].Calls));
        Assert.Contains(log, l => l.Contains("off until wayPoint restarts"));
        never.Set();
    }

    [Fact]
    public void The_limits_are_the_plan_s()
    {
        var limits = new PluginLimits();
        Assert.Equal((50, 10, 3), (limits.SimLoop.TotalMilliseconds, limits.Elsewhere.TotalSeconds, limits.FailuresInARow));
    }

    private static (Filled<IPlanSource> Part, ManualClock Clock, System.Collections.Concurrent.ConcurrentQueue<string> Log) Plans(Func<object?> does)
    {
        var clock = new ManualClock();
        var (registry, log) = Started([Whatever.Make(Manifested("one", PluginKind.Network), _ => does())], Patient, clock);
        return (registry.Filling<IPlanSource>().Single(), clock, log);
    }

    private static Task<Answer<SourcePlan>> Latest(Filled<IPlanSource> part, TimeSpan? within = null, CancellationToken ct = default) =>
        part.AskAsync((p, stop) => p.LatestAsync("example", stop), ct, within);

    /// <summary>The wait is on the clock before it is moved.</summary>
    private static async Task Waiting(ManualClock clock, int timers)
    {
        while (clock.TimersCreated < timers) await Task.Delay(1);
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData(4, 4)]
    [InlineData(60, 10)] // a contract may allow less, never more
    public async Task A_long_call_is_given_up_at_its_limit(int? within, int limit)
    {
        var never = new TaskCompletionSource<Answer<SourcePlan>>();
        var (part, clock, log) = Plans(() => never.Task);
        var asked = Latest(part, within is { } s ? TimeSpan.FromSeconds(s) : null);
        await Waiting(clock, 1);
        clock.Advance(TimeSpan.FromSeconds(limit) - TimeSpan.FromMilliseconds(10));
        Assert.False(asked.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(10));
        Assert.Equal("Example one did not answer in time.", (await asked.WaitAsync(TimeSpan.FromSeconds(30))).CantTell);
        Assert.Equal("Plugin one: IPlanSource failed (no answer in time).", Assert.Single(log));
        // Until it came back it is not asked again; then it is.
        Assert.False((await Latest(part)).Known);
        Assert.Equal(1, part.Plugin.Counts["IPlanSource"].Calls);
        never.SetResult(Answer.CantTell<SourcePlan>("There is no plan."));
        while ((await Latest(part)).CantTell != "There is no plan.") Assert.False(part.Plugin.Counts["IPlanSource"].Off);
    }

    [Fact]
    public async Task A_long_call_that_throws_at_once_or_later_or_answers_nothing_is_cant_tell()
    {
        foreach (var does in new Func<object?>[]
        {
            () => throw new InvalidOperationException(Marker), () => Task.FromException<Answer<SourcePlan>>(new InvalidOperationException(Marker)),
            () => null, () => Task.FromResult<Answer<SourcePlan>>(null!), () => Task.FromCanceled<Answer<SourcePlan>>(new CancellationToken(true)),
        })
        {
            var (part, _, log) = Plans(does);
            Assert.Equal("Example one could not answer.", (await Latest(part)).CantTell);
            Assert.DoesNotContain("marker", Assert.Single(log));
            await Latest(part);
            await Latest(part);
            Assert.Contains("stopped answering", (await Latest(part)).CantTell);
        }
    }

    [Fact]
    public async Task The_core_changing_its_mind_is_not_the_plugin_s_failure()
    {
        CancellationToken told = default;
        var never = new TaskCompletionSource<Answer<SourcePlan>>();
        var clock = new ManualClock();
        var (registry, log) = Started([new Cancelled(ct => { told = ct; return never.Task; })], Patient, clock);
        using var mind = new CancellationTokenSource();
        var asked = Latest(registry.Filling<IPlanSource>().Single(), ct: mind.Token);
        await Waiting(clock, 1);
        while (!told.CanBeCanceled) await Task.Delay(1);
        mind.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
        while (!told.IsCancellationRequested) await Task.Delay(1);
        // It is not asked a second time beside the first; that counts against it only once its time is over.
        for (var i = 0; i < 5; i++) Assert.Equal("Example one is busy.", (await Latest(registry.Filling<IPlanSource>().Single())).CantTell);
        Assert.Equal((0L, false), (registry.All[0].Counts["IPlanSource"].Failures, registry.All[0].Counts["IPlanSource"].Off));
        Assert.Empty(log);
    }

    private sealed class Cancelled(Func<CancellationToken, Task<Answer<SourcePlan>>> latest) : IPlugin, IPlanSource
    {
        public PluginManifest Manifest { get; } = Manifested("one", PluginKind.Network);
        public PlanSourceFacts Facts { get; } = new();
        public Task<Answer<SourcePlan>> LatestAsync(string pilot, CancellationToken ct) => latest(ct);
    }

    [Fact]
    public async Task A_part_the_plugin_does_not_have_says_so_and_is_no_failure()
    {
        var (registry, _) = Started([new Cancelled(_ => null!)], Patient);
        var part = registry.Filling<IPlanSource>().Single();
        for (var i = 0; i < 4; i++)
        {
            var none = await part.AskAsync((p, ct) => p.TypesAsync(ct), default);
            Assert.Equal((false, false), (none.Known, none.Given));
        }
        Assert.False(registry.All[0].Counts["IPlanSource"].Off);
    }

    [Fact]
    public void An_answer_is_a_value_or_a_reason()
    {
        Assert.Throws<ArgumentNullException>(() => Answer.Of<string>(null!));
        Assert.Throws<ArgumentException>(() => Answer.CantTell<string>(" "));
        // The text of an answer never gives the value to a log.
        Assert.Equal("known", Answer.Of(Marker).ToString());
        Assert.False(Answer.CantTell<double>("No.").Is(out _));
    }
}
