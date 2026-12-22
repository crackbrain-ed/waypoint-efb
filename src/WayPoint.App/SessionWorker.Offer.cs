using WayPoint.Core.Outside;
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

    /// <summary>What a press that reads again must not come between: a booking, a filing or a jumpseat at work.</summary>
    private CommandResult AtWork(FlightSession session) => Jumpseating ? CommandResult.Jumpseating
        : !session.CanStart && _plans?.Booking?.Busy == true ? CommandResult.BookingBusy
        : _plans?.Filing?.Busy == true ? CommandResult.FilingBusy : CommandResult.Ok;

    public Task<CommandResult> AtWorkAsync() => Command<CommandResult>((s, _) => AtWork(s));

    /// <summary>Why SimBrief can't be asked for the flight's plan now. A short gap is waited out.</summary>
    public OutsideHold? PlanHeld => _plans?.Outside?.Until(SimBriefAddress.Site);

    /// <returns>Held: why SimBrief can't be asked now and from when it can. Nothing was read, and what was read stays.</returns>
    public async Task<(CommandResult Result, Snapshot Snapshot, OutsideHold? Held)> CheckPlanAsync()
    {
        OutsideHold? held = null;
        var (result, snapshot) = await Command((s, _) => CheckPlan(s, out held));
        return (result, snapshot, held);
    }

    private CommandResult CheckPlan(FlightSession s, out OutsideHold? held)
    {
        held = null;
        if (_plans is not { } plans || plans.Setup.Settings.SimBrief is not { } id) return CommandResult.SetupNeeded;
        if (!s.CanStart) return CommandResult.FlightOpen;
        // A press while the last one is being answered is that press.
        if (_look is { IsCompleted: false }) return CommandResult.Ok;
        if (AtWork(s) is var busy and not CommandResult.Ok) return busy;
        held = plans.Outside?.Until(SimBriefAddress.Site, pressed: true);
        if (held is not null) return CommandResult.ReadRefused;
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
                    session.PlanLooked(new(plan is null ? "failed" : "found", read.Problem, plan is null ? null : plans.Clock.GetUtcNow()), plan);
                });
            }
            catch (OperationCanceledException) { }
        });
        return CommandResult.Ok;
    }
}
