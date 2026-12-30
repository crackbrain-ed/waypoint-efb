using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

/// <summary>The fixture run's and the tests' front: it brings nothing forward and records what was asked.</summary>
public sealed class ScriptedAppFront(FrontResult result = FrontResult.Brought) : IAppFront
{
    private readonly List<string> _asked = [];
    public IReadOnlyList<string> Asked { get { lock (_asked) return [.. _asked]; } }
    public FrontResult Result { get; set; } = result;
    /// <summary>Runs while it is being brought.</summary>
    public Func<Task> Meanwhile { get; set; } = () => Task.CompletedTask;

    public async Task<FrontResult> BringAsync(string tool, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_asked) _asked.Add(tool);
        await Meanwhile();
        return Result;
    }
}
