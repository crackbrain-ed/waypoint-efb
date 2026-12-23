using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Plugins.SimBrief;

namespace WayPoint.Tests.Plugins;

/// <summary>A planner that reads the plans kept with flights as SimBrief's does, when it is told to, and whose service never answers.</summary>
internal sealed class KeepingPlanner(string id = "simbrief") : IPlugin, IPlanSource
{
    private readonly SimBriefPlugin _reads = new();
    private int _looked;

    public bool Down;
    /// <summary>What a reading waits for.</summary>
    public Task Until = Task.CompletedTask;
    /// <summary>What becomes of a plan it has read.</summary>
    public Func<SourcePlan, SourcePlan> Gives = plan => plan;
    public int Looked => Volatile.Read(ref _looked);

    public PluginManifest Manifest { get; } = TestPlugin.Manifested(id);
    public PlanSourceFacts Facts => _reads.Facts;
    public void Start(IPluginHost host) { }
    public Task<Answer<PlanFound>> LatestAsync(string pilot, CancellationToken ct) => throw new InvalidOperationException();

    public async Task<Answer<SourcePlan>> KeptAsync(string document, CancellationToken ct)
    {
        Interlocked.Increment(ref _looked);
        if (Down) throw new InvalidOperationException();
        await Until;
        var read = await _reads.KeptAsync(document, ct);
        return read.Is(out var plan) ? Answer.Of(Gives(plan)) : read;
    }
}

internal static class RestoredFlow
{
    /// <summary>Takes up what the file kept, with its plan read as SimBrief's plugin does.</summary>
    public static void Restore(this PlanFlow flow, PlanRecord? record, IReadOnlyList<EventRow> events) =>
        flow.Restore(record, record is null ? null : SimBriefPlugged.Parsed(record.RawJson), events);
}
