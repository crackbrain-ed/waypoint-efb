namespace WayPoint.Core.Replay;

/// <summary>Runs from <paramref name="origin"/> at <paramref name="speed"/> times the real clock.</summary>
public sealed class ReplayClock(DateTimeOffset origin, double speed, TimeProvider? real = null) : TimeProvider
{
    private readonly TimeProvider _real = real ?? System;
    private readonly DateTimeOffset _startedAt = (real ?? System).GetUtcNow();

    public override DateTimeOffset GetUtcNow() => origin + (_real.GetUtcNow() - _startedAt) * speed;
}
