namespace WayPoint.Core.Plugins.Contracts;

/// <param name="Phase">In the program's own word; empty when it says none.</param>
/// <param name="PlanId">The plan it holds, by the number the plan's own source gave it; null when it holds none.</param>
public sealed record LoadingStatus(string Phase, string? PlanId)
{
    /// <summary>It gets the aircraft ready and has not begun to load it. False also from a plugin that can't tell.</summary>
    public bool Preparing { get; init; }
}

/// <summary>A program that loads the aircraft by a plan of its own. It is read and never told anything.</summary>
public interface ILoadingStatus : IRole
{
    /// <summary>No answer means that it is silent, with the reason.</summary>
    Task<Answer<LoadingStatus>> ReadAsync(CancellationToken ct);
}
