using WayPoint.Core.Outside;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Plans;

/// <summary>
/// Why the planner is read: always a press of the pilot's. A plan is fetched only in response to a user action and never polled
/// for a new one, whichever planner it is, so there is no timed read, none at wayPoint's start and none when a page comes back
/// into focus. Start is the Dispatch press on a plan chosen on Fly. BriefingSeen and
/// BookingSeen belong to the earlier windows, which no program builds any more; their tests do.
/// </summary>
public enum ReadReason { Start, MadeThePlan, ConnectionsSave, FirstRunProof, BriefingSeen, BookingSeen }

/// <summary>What the gate needs to know about the flight that asks.</summary>
public sealed record ReadContext(bool HasPlan = false, bool MakePlanSkipped = false);

public abstract record Decision
{
    public sealed record Allowed : Decision;
    public sealed record Refused(string Code, string Message) : Decision;
    public sealed record Busy : Decision;
}

/// <summary>Pure but for its own memory of the read under way.</summary>
public sealed class ReadGate
{
    public string? Running { get; set; }

    private static Decision Refuse() => new Decision.Refused("read-refused", "wayPoint reads your plan only when you ask.");

    /// <summary>Asks, and when allowed counts the read as made.</summary>
    public Decision Ask(ReadReason reason, ReadContext c, DateTimeOffset now)
    {
        var allowed = reason switch
        {
            ReadReason.Start or ReadReason.MadeThePlan or ReadReason.BriefingSeen or ReadReason.BookingSeen => c.HasPlan && !c.MakePlanSkipped,
            ReadReason.ConnectionsSave or ReadReason.FirstRunProof => true,
            _ => false,
        };
        if (!allowed) return Refuse();
        if (Running is not null) return new Decision.Busy();
        return new Decision.Allowed();
    }
}

/// <summary>The one caller of <see cref="IPlanReads"/>: a read is claimed at the gate, then made.</summary>
public sealed class PlanReader(IPlanReads source, Action<string>? log = null)
{
    private readonly IPlanReads source = source;
    /// <summary>What the pilot calls the planner.</summary>
    public string Planner => source.Planner;

    /// <summary>The site a read of this planner is counted at.</summary>
    public string SiteOf(string? planner) => source.By(planner).Site ?? OutsideSites.NotDeclared;

    private readonly object _gate = new();

    /// <summary>Told of each plan read, for the names of its airports.</summary>
    public Action<PlanSummary>? Seen { get; init; }

    private PlanAnswer Saw(PlanAnswer read)
    {
        if (read is PlanAnswer.Got got) Seen?.Invoke(got.Plan);
        return read;
    }
    private readonly ReadGate _rules = new();
    private TaskCompletionSource _freed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="owner">Who asks; only that owner's release frees the gate.</param>
    public Decision Claim(ReadReason reason, ReadContext context, DateTimeOffset now, string owner)
    {
        lock (_gate)
        {
            var decision = _rules.Ask(reason, context, now);
            if (decision is Decision.Allowed) _rules.Running = owner;
            return decision;
        }
    }

    /// <summary>Gives up a claim: the read is over, or nobody waits for it any more.</summary>
    public void Release(string owner)
    {
        lock (_gate)
        {
            if (_rules.Running != owner) return;
            _rules.Running = null;
            _freed.TrySetResult();
        }
    }

    /// <summary>Whether the read under way is this owner's.</summary>
    public bool Holds(string owner)
    {
        lock (_gate) return _rules.Running == owner;
    }

    /// <summary>Done once no read is under way.</summary>
    public Task WhenFree()
    {
        lock (_gate)
        {
            if (_rules.Running is null) return Task.CompletedTask;
            if (_freed.Task.IsCompleted) _freed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return _freed.Task;
        }
    }

    /// <summary>The pilot's press on Fly: the latest plan, outside the gate, as it decides nothing for a flight.</summary>
    public async Task<PlanAnswer> LookAsync(PlannerId id, CancellationToken ct)
    {
        try { return Saw(await source.PeekLatestAsync(id, ct)); }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            log?.Invoke($"{source.Planner} look failed: {e.GetType().Name}");
            return new PlanAnswer.NoAnswer(e.GetType().Name);
        }
    }

    /// <summary>Makes a claimed read and releases the claim.</summary>
    /// <param name="planner">The flight's; null for the pilot's.</param>
    /// <param name="staticId">The flight's id, when its plan is asked for by it first and the latest only if it is not there.</param>
    public async Task<PlanAnswer> ReadAsync(ReadReason reason, PlannerId id, string owner, CancellationToken ct, string? staticId = null, string? planner = null)
    {
        var source = planner is null ? this.source : this.source.By(planner);
        log?.Invoke($"{source.Planner} read: {reason}, {id.Masked}");
        try
        {
            if (staticId is not null)
            {
                var found = await source.ReadByIdAsync(id, staticId, ct);
                if (found is not PlanAnswer.NotFound) return Saw(found);
                // A cancelled read makes no second request.
                ct.ThrowIfCancellationRequested();
                log?.Invoke("No plan by wayPoint's id: the latest plan is read.");
            }
            return Saw(await source.ReadLatestAsync(id, ct));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            log?.Invoke($"{source.Planner} read failed: {e.GetType().Name}");
            return new PlanAnswer.NoAnswer(e.GetType().Name);
        }
        finally { Release(owner); }
    }
}
