using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What a plan source says of itself once.</summary>
public sealed record PlanSourceFacts
{
    public DoneBy Making { get; init; } = DoneBy.None;
}

/// <summary>
/// A flight plan with what only its source knows of it. The core matches it by <paramref name="Tag"/>, or by route, aircraft
/// and time where there is none.
/// </summary>
/// <param name="Id">The plan's own id, a text.</param>
/// <param name="Tag">What wayPoint gave along when the plan was made; null when the source keeps none.</param>
public sealed record SourcePlan(string Id, string? Tag, string? Callsign, string From, string To, string? AircraftType, string? Registration,
    DateTimeOffset? DepartsAt)
{
    /// <summary>Filing links by the key a flying network declares. Text from outside: opened only on that network's hosts.</summary>
    public ImmutableDictionary<string, string> FilingLinks { get; init; } = ImmutableDictionary<string, string>.Empty;
    /// <summary>The whole plan to read, as a link.</summary>
    public string? Briefing { get; init; }
}

public sealed record PlanAircraftType(string Code, string Name);

/// <param name="Key">What the source knows the airframe by.</param>
public sealed record PlanAirframe(string Key, string Name, string? AircraftType, string? Registration);

/// <summary>Where the flight plan comes from. Every part is optional. It is read on a press or a changed plan id, never by itself: the core's rule.</summary>
public interface IPlanSource : IRole
{
    PlanSourceFacts Facts { get; }

    /// <summary>Whether the pilot is known under this name, shown by their latest plan.</summary>
    Task<Answer<SourcePlan>> ProveAsync(string pilot, CancellationToken ct) => Answer.NoneAsync<SourcePlan>();

    Task<Answer<SourcePlan>> LatestAsync(string pilot, CancellationToken ct) => Answer.NoneAsync<SourcePlan>();

    Task<Answer<SourcePlan>> TaggedAsync(string pilot, string tag, CancellationToken ct) => Answer.NoneAsync<SourcePlan>();

    Task<Answer<ImmutableList<PlanAircraftType>>> TypesAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<PlanAircraftType>>();

    Task<Answer<ImmutableList<PlanAirframe>>> AirframesAsync(string aircraftType, CancellationToken ct) =>
        Answer.NoneAsync<ImmutableList<PlanAirframe>>();
}

/// <summary><c>action.makePlan</c>, by the plan source.</summary>
public interface IMakesPlans : IAct
{
    Task<Answer<ActState>> MakeAsync(PlanningHandOver flight, CancellationToken ct);
}
