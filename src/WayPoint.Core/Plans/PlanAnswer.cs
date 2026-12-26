using WayPoint.Core.Setup;

namespace WayPoint.Core.Plans;

/// <summary>What a read of the pilot's planner gave.</summary>
public abstract record PlanAnswer
{
    /// <param name="Raw">The planner's own document, kept with the flight.</param>
    public sealed record Got(PlanSummary Plan, string Raw) : PlanAnswer
    {
        /// <summary>From a planner that keeps no tag: the pilot's other plans of late, the newer first. Which one is the flight's, <see cref="PlanMatch"/> says.</summary>
        public IReadOnlyList<Got> Earlier { get; init; } = [];
    }

    public sealed record UnknownPilot : PlanAnswer;

    /// <param name="Said">Words of its own, when wayPoint's limit kept it from asking.</param>
    public sealed record NoAnswer(string Why, string? Said = null) : PlanAnswer;

    /// <summary>No plan under the tag asked for. Only between the two requests of a read: the reader never returns it.</summary>
    public sealed record NotFound : PlanAnswer;

    /// <summary>The words for a read that got no plan.</summary>
    /// <param name="planner">What the pilot calls the planner.</param>
    public string? Problem(string planner) => this switch
    {
        Got => null,
        UnknownPilot => $"{planner} doesn't know that name or pilot ID.",
        NoAnswer { Said: { } said } => said,
        _ => $"No answer from {planner}.",
    };
}

/// <summary>Where the pilot's plans are read. <see cref="PlanReader"/> is its one caller.</summary>
public interface IPlanReads
{
    /// <summary>What sentences call the planner of a flight without one.</summary>
    const string Unknown = "your planner";

    string Planner => Unknown;

    /// <summary>The site a read is counted at; null when no planner is in use.</summary>
    string? Site => null;

    /// <summary>The same of the planner of this id; what it names no planner for answers itself.</summary>
    IPlanReads By(string? planner) => this;

    Task<PlanAnswer> ReadLatestAsync(PlannerId id, CancellationToken ct);
    Task<PlanAnswer> ReadByIdAsync(PlannerId id, string staticId, CancellationToken ct);

    /// <summary>The latest plan, looked at on the pilot's press on Fly. A source that plays a script does not move on for it; one that does not offer it says so, and Fly lists no plan.</summary>
    Task<PlanAnswer> PeekLatestAsync(PlannerId id, CancellationToken ct) => Task.FromResult<PlanAnswer>(new PlanAnswer.NoAnswer("no look"));
}
