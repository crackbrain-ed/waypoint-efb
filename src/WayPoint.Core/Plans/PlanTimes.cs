namespace WayPoint.Core.Plans;

public sealed record PlannedTimes(
    DateTimeOffset? OffBlocks, DateTimeOffset? TakeOff, DateTimeOffset? TopOfClimb, DateTimeOffset? TopOfDescent,
    DateTimeOffset? Landing, DateTimeOffset? OnBlocks);

/// <summary>The estimated times; the two tops are take-off plus the navlog fix's time.</summary>
public static class PlanTimes
{
    public static PlannedTimes From(PlanSummary p)
    {
        var t = p.Times;
        DateTimeOffset? Top(string ident) =>
            p.Fixes.FirstOrDefault(f => f.Ident == ident)?.SecondsFromTakeOff is { } s && t.EstOff is { } off ? off.AddSeconds(s) : null;
        return new(t.EstOut, t.EstOff, Top("TOC"), Top("TOD"), t.EstOn, t.EstIn);
    }
}
