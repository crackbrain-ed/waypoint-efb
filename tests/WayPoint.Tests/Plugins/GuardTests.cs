using System.Collections.Concurrent;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K2.3: whatever a plugin does, the caller gets an answer in time. Long limits here unless the limit is what is tested, so a busy PC fails nothing.</summary>
public sealed class GuardTests
{
    private const string Marker = @"C:\Example\marker\key-1234";
    private static readonly PluginLimits Patient = new() { SimLoop = TimeSpan.FromSeconds(30) };

    private static (Filled<IReadsSample> Part, ConcurrentQueue<string> Log) Reads(Func<double, Answer<double>> does, PluginLimits? limits = null)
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
            m => m.Name == nameof(IReadsSample.Height) ? throw new InvalidOperationException() : Answer.Of(NetworkStationKind.Tower))], Patient);
        var reads = registry.Filling<IReadsSample>().Single();
        for (var i = 0; i < 3; i++) reads.Ask(p => p.Height(Support.Ground()));
        Assert.True(registry.All[0].Counts["IReadsSample"].Off);
        Assert.True(registry.Filling<IFlyingNetwork>().Single().Ask(n => n.KindOf("XEXA")).Known);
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
        Assert.Equal("Example one didn't answer.", first.CantTell);
        Assert.Equal("Example one didn't answer.", At(part, 1).CantTell);
        Assert.Equal("Example one didn't answer.", At(part, 1).CantTell);
        Assert.Contains("stopped answering", At(part, 1).CantTell);
        // It hangs on one thread, however often the loop came by.
        Assert.Equal((1, 1L), (Volatile.Read(ref asked), part.Plugin.Counts["IReadsSample"].Calls));
        Assert.Contains(log, l => l.Contains("off until wayPoint restarts"));
        never.Set();
    }

    /// <summary>
    /// The moment a call's time is over and the call comes back all the same, made by hand: the thread has reported back and
    /// waits for more, when the caller, who has not looked yet, gives it up.
    /// </summary>
    [Fact]
    public void A_thread_given_up_in_the_moment_it_came_back_ends()
    {
        var called = 0;
        var lane = new CallLane();
        var batch = new CallLane.Batch([() => called++], 0);
        lane.Give(batch);
        Assert.True(lane.Done((int)Support.Hung.TotalMilliseconds));
        Assert.False(lane.Ended);
        Assert.Equal((1, CallEnd.Ended), batch.Stop(TimeSpan.Zero));
        lane.Retire(batch);
        Assert.True(SpinWait.SpinUntil(() => lane.Ended, Support.Hung), "its thread waits for good");
        Assert.Equal(1, called);
    }

    [Fact]
    public void A_thread_given_up_before_or_in_a_call_ends_and_makes_no_other_call()
    {
        using var inside = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        var second = false;
        var lane = new CallLane();
        var batch = new CallLane.Batch([() => { inside.Set(); gate.Wait(); }, () => second = true], 0);
        lane.Give(batch);
        Assert.True(inside.Wait(Support.Hung));
        Assert.Equal((0, CallEnd.StillRuns), batch.Stop(TimeSpan.Zero));
        lane.Retire(batch);
        Assert.False(lane.Ended);
        gate.Set();
        Assert.True(SpinWait.SpinUntil(() => lane.Ended, Support.Hung));

        var never = new CallLane();
        var unbegun = new CallLane.Batch([() => second = true], 0);
        Assert.Equal((0, CallEnd.NeverBegan), unbegun.Stop(TimeSpan.Zero));
        never.Give(unbegun);
        never.Retire(unbegun);
        Assert.True(SpinWait.SpinUntil(() => never.Ended, Support.Hung));
        Assert.False(second);
    }

    /// <summary>Asked together: whatever one does, each of the others has its own answer.</summary>
    [Fact]
    public void Of_several_asked_together_one_that_hangs_and_one_that_throws_keep_nothing_from_the_others()
    {
        using var never = new ManualResetEventSlim();
        var hangs = new TestPlugin(Manifested("hangs"), _ => { never.Wait(); return Answer.Of(1.0); });
        var fine = new[] { "first", "between", "last" }.Select(id => new TestPlugin(Manifested(id))).ToList();
        // A second, so that a busy PC does not fail one of the fine ones.
        var (registry, _) = Started([fine[0], hangs, fine[1], new TestPlugin(Manifested("throws"), _ => throw new InvalidOperationException()), fine[2]],
            new() { SimLoop = TimeSpan.FromSeconds(1) });
        var parts = registry.Filling<IReadsSample>();
        string?[] wanted = [null, "Example hangs didn't answer.", null, "Example throws could not answer.", null];
        for (var round = 0; round < 3; round++) Assert.Equal(wanted, parts.AskEach(p => p.Height(Support.Ground())).Select(a => a.CantTell));
        Assert.Equal([null, "Example hangs stopped answering. It is off until wayPoint restarts.", null, "Example throws stopped answering. It is off until wayPoint restarts.", null],
            parts.AskEach(p => p.Height(Support.Ground())).Select(a => a.CantTell));
        Assert.Equal(1, hangs.Asked);
        Assert.All(fine, p => Assert.Equal(4, p.Asked));
        Assert.Empty(new List<Filled<IReadsSample>>().AskEach(p => p.Height(Support.Ground())));
        never.Set();
    }

    [Fact]
    public void The_limits_are_the_plan_s()
    {
        var limits = new PluginLimits();
        Assert.Equal((50, 10, 3), (limits.SimLoop.TotalMilliseconds, limits.Elsewhere.TotalSeconds, limits.FailuresInARow));
    }

    /// <summary>Calls that began: that one waits for its limit says nothing of it.</summary>
    private int _began;

    private (Filled<IPlanSource> Part, ManualClock Clock, ConcurrentQueue<string> Log) Plans(Func<object?> does, TimeProvider? over = null)
    {
        var clock = (over as NoThread)?.Inner ?? new ManualClock();
        var (registry, log) = Started([Whatever.Make(Manifested("one", PluginKind.Network), _ =>
        {
            Interlocked.Increment(ref _began);
            return does();
        })], Patient, over ?? clock);
        return (registry.Filling<IPlanSource>().Single(), clock, log);
    }

    /// <summary>A PC that gives a call no thread: its beginning, the first to ask for the time, waits until <see cref="Free"/>.</summary>
    private sealed class NoThread : TimeProvider
    {
        public readonly ManualClock Inner = new();
        public readonly ManualResetEventSlim Free = new();
        public override long TimestampFrequency => Inner.TimestampFrequency;
        public override DateTimeOffset GetUtcNow() => Inner.GetUtcNow();
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => Inner.CreateTimer(callback, state, dueTime, period);
        public override long GetTimestamp()
        {
            Free.Wait();
            return Inner.GetTimestamp();
        }
    }

    private static Task<Answer<PlanFound>> Latest(Filled<IPlanSource> part, TimeSpan? within = null, CancellationToken ct = default) =>
        part.AskAsync((p, stop) => p.LatestAsync("example", stop), ct, within);

    /// <summary>The wait is on the clock before it is moved, and so many calls began.</summary>
    private async Task Waiting(ManualClock clock, int timers, int? began = null)
    {
        for (var until = DateTime.UtcNow + Support.Hung; clock.TimersCreated < timers || Volatile.Read(ref _began) < (began ?? timers); await Task.Delay(1))
            Assert.True(DateTime.UtcNow < until);
    }

    /// <summary>A stalled PC: no call finds a thread, more often than failures in a row are allowed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_call_that_never_began_is_no_failure_and_is_not_made_later(bool cancelled)
    {
        NoThread pc = new();
        var (part, clock, log) = Plans(() => Task.FromResult(Answer.CantTell<PlanFound>("There is no plan.")), pc);
        var most = new PluginLimits().FailuresInARow + 1;
        for (var i = 1; i <= most; i++)
        {
            using var mind = new CancellationTokenSource();
            var asked = Latest(part, ct: mind.Token);
            await Waiting(clock, i, 0);
            if (cancelled)
            {
                mind.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked.WaitAsync(Support.Hung));
            }
            clock.Advance(TimeSpan.FromSeconds(10));
            if (!cancelled) Assert.Equal("This PC was too busy to ask.", (await asked.WaitAsync(Support.Hung)).CantTell);
            Assert.Equal((0L, 0L, false), Counted(part));
        }
        pc.Free.Set();
        Assert.Equal("There is no plan.", (await Latest(part).WaitAsync(Support.Hung)).CantTell);
        Assert.Equal(((1L, 0L, false), 1), (Counted(part), _began));
        Assert.Empty(log);
    }

    [Fact]
    public async Task A_call_that_began_late_has_its_whole_time_and_is_then_a_failure()
    {
        NoThread pc = new();
        var (part, clock, _) = Plans(() => new TaskCompletionSource<Answer<PlanFound>>().Task, pc);
        var asked = Latest(part);
        await Waiting(clock, 1, 0);
        clock.Advance(TimeSpan.FromSeconds(9));
        pc.Free.Set();
        await Waiting(clock, 1);
        clock.Advance(TimeSpan.FromSeconds(1));
        await Waiting(clock, 2, 1);
        Assert.False(asked.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal("Example one didn't answer.", (await asked.WaitAsync(Support.Hung)).CantTell);
        Assert.Equal((1L, 1L, false), Counted(part));
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData(4, 4)]
    [InlineData(60, 10)] // a contract may allow less, never more
    public async Task A_long_call_is_given_up_at_its_limit(int? within, int limit)
    {
        var never = new TaskCompletionSource<Answer<PlanFound>>();
        var (part, clock, log) = Plans(() => never.Task);
        var asked = Latest(part, within is { } s ? TimeSpan.FromSeconds(s) : null);
        await Waiting(clock, 1);
        clock.Advance(TimeSpan.FromSeconds(limit) - TimeSpan.FromMilliseconds(10));
        Assert.False(asked.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(10));
        Assert.Equal("Example one didn't answer.", (await asked.WaitAsync(TimeSpan.FromSeconds(30))).CantTell);
        Assert.Equal("Plugin one: IPlanSource failed (no answer in time).", Assert.Single(log));
        // Until it came back it is not asked again; then it is.
        Assert.False((await Latest(part)).Known);
        Assert.Equal(1, part.Plugin.Counts["IPlanSource"].Calls);
        never.SetResult(Answer.CantTell<PlanFound>("There is no plan."));
        while ((await Latest(part)).CantTell != "There is no plan.") Assert.False(part.Plugin.Counts["IPlanSource"].Off);
    }

    /// <summary>The PC slept or was very busy: one call stays out a little past its limit, and those who ask in between find it busy.</summary>
    [Fact]
    public async Task A_stall_of_eleven_seconds_with_a_caller_every_half_second_switches_nothing_off()
    {
        var stalled = new TaskCompletionSource<Answer<PlanFound>>();
        var (part, clock, log) = Plans(() => stalled.Task);
        var first = Latest(part);
        await Waiting(clock, 1);
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal("Example one didn't answer.", (await first).CantTell);
        for (var i = 0; i < 2; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(0.5));
            var busy = await Latest(part);
            Assert.Equal(("Example one didn't answer.", NoAnswerReason.Timeout), (busy.CantTell, busy.Miss!.Why));
        }
        Assert.Equal((1L, 1L, false), Counted(part));
        stalled.SetResult(Answer.CantTell<PlanFound>("There is no plan."));
        var until = DateTime.UtcNow + Support.Hung;
        while ((await Latest(part)).CantTell != "There is no plan.") Assert.True(DateTime.UtcNow < until);
        Assert.Equal((2L, 1L, false), Counted(part));
        Assert.Single(log);
    }

    [Theory]
    [InlineData(false, null, 10)]
    [InlineData(false, 4, 4)]
    // The core changed its mind about it: from the same time on, and for the same.
    [InlineData(true, null, 10)]
    public async Task A_call_that_never_returns_switches_the_contract_off_after_three_of_its_limits(bool cancelled, int? within, int limit)
    {
        var never = new TaskCompletionSource<Answer<PlanFound>>();
        var (part, clock, log) = Plans(() => never.Task);
        using var mind = new CancellationTokenSource();
        var first = Latest(part, within is { } s ? TimeSpan.FromSeconds(s) : null, mind.Token);
        await Waiting(clock, 1);
        if (cancelled)
        {
            mind.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        }
        clock.Advance(TimeSpan.FromSeconds(limit));
        if (!cancelled) await first;
        for (var past = TimeSpan.FromSeconds(limit); past < TimeSpan.FromSeconds(3 * limit); past += TimeSpan.FromSeconds(0.5), clock.Advance(TimeSpan.FromSeconds(0.5)))
        {
            Assert.Equal("Example one didn't answer.", (await Latest(part)).CantTell);
            Assert.Equal((1L, (long)(past.TotalSeconds / limit), false), Counted(part));
        }
        await Latest(part);
        Assert.Equal((1L, 3L, true), Counted(part));
        Assert.Contains("stopped answering", (await Latest(part)).CantTell);
        Assert.Contains("off until wayPoint restarts, after 3 failures in a row", log.Last());
    }

    private static (long, long, bool) Counted(Filled<IPlanSource> part) => part.Plugin.Counts["IPlanSource"] is var c ? (c.Calls, c.Failures, c.Off) : default;

    [Fact]
    public async Task A_long_call_that_throws_at_once_or_later_or_answers_nothing_is_cant_tell()
    {
        foreach (var does in new Func<object?>[]
        {
            () => throw new InvalidOperationException(Marker), () => Task.FromException<Answer<PlanFound>>(new InvalidOperationException(Marker)),
            () => null, () => Task.FromResult<Answer<PlanFound>>(null!), () => Task.FromCanceled<Answer<PlanFound>>(new CancellationToken(true)),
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
        var never = new TaskCompletionSource<Answer<PlanFound>>();
        var clock = new ManualClock();
        var (registry, log) = Started([new Cancelled(ct => { told = ct; Interlocked.Increment(ref _began); return never.Task; })], Patient, clock);
        using var mind = new CancellationTokenSource();
        var asked = Latest(registry.Filling<IPlanSource>().Single(), ct: mind.Token);
        await Waiting(clock, 1);
        while (!told.CanBeCanceled) await Task.Delay(1);
        mind.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
        while (!told.IsCancellationRequested) await Task.Delay(1);
        Assert.Equal((0L, false), (registry.All[0].Counts["IPlanSource"].Failures, registry.All[0].Counts["IPlanSource"].Off));
        Assert.Empty(log);
        // Until the time it had is over its running on is no failure; after that it is, and it is not asked again.
        var again = Latest(registry.Filling<IPlanSource>().Single());
        await Waiting(clock, 2);
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal("Example one didn't answer.", (await again).CantTell);
        Assert.Equal("Example one didn't answer.", (await Latest(registry.Filling<IPlanSource>().Single())).CantTell);
        Assert.Equal((2L, 2L), (registry.All[0].Counts["IPlanSource"].Calls, registry.All[0].Counts["IPlanSource"].Failures));
    }

    [Fact]
    public async Task Of_many_calls_at_once_into_a_contract_that_blocks_a_few_are_made_and_the_rest_cost_nothing()
    {
        using var gate = new ManualResetEventSlim();
        var (inside, most) = (0, 0);
        var (part, clock, log) = Plans(() =>
        {
            var now = Interlocked.Increment(ref inside);
            lock (gate) most = Math.Max(most, now);
            // It holds its thread, as a plugin that waits in the wrong way does.
            gate.Wait();
            Interlocked.Decrement(ref inside);
            return Task.FromResult(Answer.CantTell<PlanFound>("There is no plan."));
        });
        var atOnce = new PluginLimits().AtOnce;
        var many = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => Task.Run(() => (Asked: Latest(part), 0))));
        var refused = many.Where(m => m.Asked.IsCompleted).ToList();
        Assert.Equal(60 - atOnce, refused.Count);
        foreach (var (asked, _) in refused) Assert.Equal("Example one is busy.", (await asked).CantTell);
        Assert.Equal((0L, false), (part.Plugin.Counts["IPlanSource"].Failures, part.Plugin.Counts["IPlanSource"].Off));

        gate.Set();
        foreach (var (asked, _) in many.Except(refused)) Assert.Equal("There is no plan.", (await asked).CantTell);
        Assert.True(most <= atOnce, $"{most} at once");
        // All are back, so it is asked again.
        Assert.Equal("There is no plan.", (await Latest(part)).CantTell);
        Assert.Equal(atOnce + 1, part.Plugin.Counts["IPlanSource"].Calls);
        Assert.Empty(log);
    }

    [Fact]
    public async Task One_of_several_that_does_not_come_back_keeps_the_others_from_adding_to_it()
    {
        var calls = new ConcurrentQueue<TaskCompletionSource<Answer<PlanFound>>>();
        var (part, clock, _) = Plans(() =>
        {
            var call = new TaskCompletionSource<Answer<PlanFound>>();
            calls.Enqueue(call);
            return call.Task;
        });
        var first = Latest(part, TimeSpan.FromSeconds(1));
        while (calls.Count < 1) await Task.Delay(1);
        var second = Latest(part);
        while (calls.Count < 2) await Task.Delay(1);
        await Waiting(clock, 2);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("Example one didn't answer.", (await first).CantTell);
        // The other one coming back does not make the first forgotten.
        Assert.True(calls.TryDequeue(out var hanging) && calls.TryDequeue(out var fine) && fine.TrySetResult(Answer.CantTell<PlanFound>("There is no plan.")));
        Assert.Equal("There is no plan.", (await second).CantTell);
        Assert.Equal("Example one didn't answer.", (await Latest(part)).CantTell);
        Assert.Equal(2, part.Plugin.Counts["IPlanSource"].Calls);
        Assert.Empty(calls);
        hanging.SetResult(Answer.CantTell<PlanFound>("Late."));
    }

    private sealed class Cancelled(Func<CancellationToken, Task<Answer<PlanFound>>> latest) : IPlugin, IPlanSource
    {
        public PluginManifest Manifest { get; } = Manifested("one", PluginKind.Network);
        public PlanSourceFacts Facts { get; } = new();
        public Task<Answer<PlanFound>> LatestAsync(string pilot, CancellationToken ct) => latest(ct);
    }

    [Fact]
    public async Task A_part_the_plugin_does_not_have_says_so_and_is_no_failure()
    {
        var (registry, _) = Started([new Cancelled(_ => null!)], Patient);
        var part = registry.Filling<IPlanSource>().Single();
        for (var i = 0; i < 4; i++)
        {
            var none = await part.AskAsync((p, ct) => p.AirframesAsync(ct), default);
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
