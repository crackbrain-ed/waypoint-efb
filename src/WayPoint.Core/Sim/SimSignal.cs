namespace WayPoint.Core.Sim;

public abstract record SimSignal(DateTimeOffset At);

public sealed record SimConnected(DateTimeOffset At, string SimName) : SimSignal(At)
{
    /// <summary>When the sim's program was started; null when that can't be told.</summary>
    public DateTimeOffset? StartedAt { get; init; }
}

/// <summary>The sim quit, or the link to it broke.</summary>
public sealed record SimClosed(DateTimeOffset At) : SimSignal(At);

public sealed record SimSampled(DateTimeOffset At, SimSample Sample) : SimSignal(At);

/// <summary>0 = running, any other value = paused.</summary>
public sealed record SimPaused(DateTimeOffset At, uint Flags) : SimSignal(At);

/// <param name="Initial">The answer to our question at connect, not a load that just happened.</param>
public sealed record SimFlightLoaded(DateTimeOffset At, bool IsMainMenu, bool Initial) : SimSignal(At);

/// <summary>The airports read around the aircraft, all that still count: none after a flight load. A close of the sim forgets them too.</summary>
public sealed record SimAirports(DateTimeOffset At, IReadOnlyList<AirportMap> Airports) : SimSignal(At);

public sealed record SimRunning(DateTimeOffset At, bool Running) : SimSignal(At);
