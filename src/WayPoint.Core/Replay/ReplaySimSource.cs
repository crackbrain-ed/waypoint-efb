using System.Threading.Channels;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Replay;

/// <summary>Plays a fixture flight at its own pace.</summary>
public sealed class ReplaySimSource(FixtureFlight fixture, double speed, TimeSpan from, TimeProvider? real = null) : ISimSource
{
    private readonly TimeProvider _real = real ?? TimeProvider.System;

    public SimSourceKind Kind => SimSourceKind.Replay;
    public TimeProvider Clock { get; } = new ReplayClock(fixture.StartUtc + from, speed, real);

    public async Task RunAsync(ChannelWriter<SimSignal> sink, CancellationToken ct)
    {
        try
        {
            SimSampled? last = null;
            foreach (var signal in fixture.Signals(from))
            {
                await WaitFor(signal.At, ct);
                sink.TryWrite(signal);
                if (signal is SimSampled sampled) last = sampled;
            }
            // The last sample keeps coming so that the end of the flight stays on the page.
            if (fixture.EndsClosed || last is null)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, _real, ct);
                return;
            }
            for (var at = last.At.AddSeconds(1); ; at = at.AddSeconds(1))
            {
                await WaitFor(at, ct);
                sink.TryWrite(last with { At = at });
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task WaitFor(DateTimeOffset at, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var wait = (at - Clock.GetUtcNow()) / speed;
        if (wait > TimeSpan.Zero) await Task.Delay(wait, _real, ct);
    }
}
