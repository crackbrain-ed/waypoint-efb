using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>"Check SimBrief for a plan" on Fly: one press is one read. Nothing looks by itself.</summary>
public sealed partial class SessionWorker
{
    private SimBriefIdentity? _lookedFor;
    private Task? _look;

    /// <summary>After each work item: a plan looked up for another pilot is not shown.</summary>
    private void ForgetLook()
    {
        if (_plans is not { } plans || _lookedFor is not { } id || plans.Setup.Settings.SimBrief == id) return;
        _lookedFor = null;
        _session.PlanLooked(null, null);
    }

    public Task<(CommandResult Result, Snapshot Snapshot)> CheckPlanAsync() => Command((s, _) =>
    {
        if (_plans is not { } plans || plans.Setup.Settings.SimBrief is not { } id) return CommandResult.SetupNeeded;
        if (!s.CanStart) return CommandResult.FlightOpen;
        // A press while the last one is being answered is that press.
        if (_look is { IsCompleted: false }) return CommandResult.Ok;
        _lookedFor = id;
        s.PlanLooked(new("checking", null), null);
        _look = Task.Run(async () =>
        {
            try
            {
                var read = await plans.Reader.LookAsync(id, _stop.Token);
                _work.Writer.TryWrite((session, _) =>
                {
                    // Another pilot was saved meanwhile: the look is not theirs.
                    if (_lookedFor != id) return;
                    var plan = (read as SimBriefRead.Got)?.Plan;
                    session.PlanLooked(new(plan is null ? "failed" : "found", read.Problem), plan);
                });
            }
            catch (OperationCanceledException) { }
        });
        return CommandResult.Ok;
    });
}
