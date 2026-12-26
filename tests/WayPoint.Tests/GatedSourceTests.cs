using System.Text.Json;
using System.Threading.Channels;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The stands of the replayed flight, which other tests rely on to see what is only there for a while.</summary>
public sealed class GatedSourceTests
{
    [Fact]
    public async Task At_a_stand_time_and_samples_stop_and_go_on_without_a_gap()
    {
        var hand = new ManualClock();
        var source = new GatedSource(1, real: hand, stands: [10, 20]);
        var signals = Channel.CreateUnbounded<SimSignal>();
        using var stop = new CancellationTokenSource();
        var run = source.RunAsync(signals.Writer, stop.Token);
        source.Release();
        List<DateTimeOffset> samples = [];
        async Task To(double second)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (samples.Count == 0 || samples[^1] < At(second))
            {
                hand.Advance(TimeSpan.FromSeconds(1));
                while (signals.Reader.TryRead(out var signal)) if (signal is SimSampled s) samples.Add(s.At);
                await Task.Delay(5, limit.Token);
            }
        }

        await To(10);
        // Far more than the samples ahead would wait for.
        for (var i = 0; i < 20; i++) { hand.Advance(TimeSpan.FromSeconds(60)); await Task.Delay(5); }
        Assert.Equal(At(10), source.Clock.GetUtcNow());
        Assert.False(signals.Reader.TryRead(out _), "a sample came while the flight stood");

        source.GoOn();
        Assert.Equal(At(10), source.Clock.GetUtcNow());
        // Told to go on ahead of the second stand, or at it: either way without a gap.
        await To(15);
        source.GoOn();
        await To(30);
        Assert.Equal(Enumerable.Range(5, samples.Count).Select(s => At(s)), samples);
        Assert.Throws<InvalidOperationException>(source.GoOn);
        await stop.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task A_wait_counts_from_the_time_read_before_it_and_one_without_an_end_never_ends()
    {
        var stand = TimeSpan.FromMilliseconds(50);
        var clock = new StandingClock(TimeProvider.System, [stand]);
        Assert.Equal(DateTimeOffset.UnixEpoch, clock.GetUtcNow());
        TaskCompletionSource at = new(), past = new(), never = new();
        // Held up between the reading and the wait, as a replay is on a busy PC.
        Thread.Sleep(20);
        using var first = clock.CreateTimer(_ => at.TrySetResult(), null, stand, Timeout.InfiniteTimeSpan);
        using var second = clock.CreateTimer(_ => past.TrySetResult(), null, stand + TimeSpan.FromMilliseconds(1), Timeout.InfiniteTimeSpan);
        using var third = clock.CreateTimer(_ => never.TrySetResult(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        await at.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(100);
        Assert.False(past.Task.IsCompleted, "a wait past the stand ended while the clock stood");
        clock.GoOn();
        await past.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(never.Task.IsCompleted);
    }

    /// <summary>A PC so busy that 5 ms pass at every reading of its clock.</summary>
    private sealed class Hasty : TimeProvider
    {
        private long _ticks;
        public List<TimeSpan> Waits { get; } = [];
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks += TimeSpan.TicksPerMillisecond * 5;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Waits.Add(dueTime);
            return System.CreateTimer(_ => { }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    [Fact]
    public void A_wait_whose_end_passes_while_it_is_made_is_over_and_never_less_than_nothing()
    {
        var hasty = new Hasty();
        var clock = new StandingClock(hasty, []);
        for (var ms = 1; ms <= 20; ms++)
        {
            clock.GetUtcNow();
            clock.CreateTimer(_ => { }, null, TimeSpan.FromMilliseconds(ms), Timeout.InfiniteTimeSpan).Dispose();
        }
        Assert.Equal(20, hasty.Waits.Count);
        Assert.All(hasty.Waits, w => Assert.True(w >= TimeSpan.Zero, $"{w}"));
    }

    [Fact]
    public async Task What_never_comes_fails_with_its_name_and_the_sim_is_not_silent_meanwhile()
    {
        var source = new GatedSource(40, stands: [20]);
        await using var host = await Host.Start(source);
        source.Release();
        DateTimeOffset? Last(JsonElement s) => s.GetProperty("sim").GetProperty("lastSampleAt") is { ValueKind: JsonValueKind.String } last ? last.GetDateTimeOffset() : null;
        await host.Until(s => Last(s) == At(20), 30);
        // The second waited here would be 40 s of the flight: four times what makes a sim silent.
        var none = await Assert.ThrowsAsync<TimeoutException>(() => host.SeenBeforeGoingOn(source, "a thing that never comes", s => Last(s) > At(20), 1));
        Assert.Contains("at 10:00:20: a thing that never comes", none.Message);
        var sim = (await host.State()).GetProperty("sim");
        Assert.Equal(("running", At(20)), (sim.GetProperty("state").GetString(), sim.GetProperty("lastSampleAt").GetDateTimeOffset()));

        source.GoOn();
        sim = (await host.Until(s => Last(s) > At(25), 30)).GetProperty("sim");
        Assert.Equal("running", sim.GetProperty("state").GetString());
    }
}
