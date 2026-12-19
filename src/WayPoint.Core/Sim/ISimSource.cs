using System.Threading.Channels;

namespace WayPoint.Core.Sim;

public enum SimSourceKind { Real, Replay }

/// <summary>Anything that reports what the sim does: the real link or a replayed flight.</summary>
public interface ISimSource
{
    SimSourceKind Kind { get; }
    TimeProvider Clock { get; }
    Task RunAsync(ChannelWriter<SimSignal> sink, CancellationToken ct);
}
