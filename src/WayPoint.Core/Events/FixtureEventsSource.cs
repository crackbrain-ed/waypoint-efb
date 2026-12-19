using WayPoint.Core.Network;

namespace WayPoint.Core.Events;

/// <summary>Invented VATSIM events from a file, read at the replay's time. A missing or broken file is no answer.</summary>
public sealed class FixtureEventsSource(string file, Func<DateTimeOffset> now) : IVatsimEventsSource
{
    private int _reads;

    /// <summary>How often the feed was read, for the tests.</summary>
    public int Reads => Volatile.Read(ref _reads);

    public Task<VatsimRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref _reads);
        VatsimRead<NetworkEventsRead> answer = File.Exists(file) && EventsDocument.Parse(File.ReadAllText(file)) is { } events
            ? new VatsimRead<NetworkEventsRead>.Got(new(events, now()), now())
            : new VatsimRead<NetworkEventsRead>.NoAnswer(NoAnswerReason.Unreachable);
        return Task.FromResult(answer);
    }
}
