using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

/// <summary>The fixture run's and the tests' front: it brings nothing forward and records what was asked.</summary>
public sealed class ScriptedAppFront(FrontResult result = FrontResult.Brought) : IAppFront
{
    private readonly List<ToolId> _asked = [];
    public IReadOnlyList<ToolId> Asked { get { lock (_asked) return [.. _asked]; } }
    public FrontResult Result { get; set; } = result;

    public Task<FrontResult> BringAsync(ToolId tool, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_asked) _asked.Add(tool);
        return Task.FromResult(Result);
    }
}
