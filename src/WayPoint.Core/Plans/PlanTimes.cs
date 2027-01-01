using WayPoint.Core.Recording;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Plans;

public sealed record PlannedTimes(
    DateTimeOffset? OffBlocks, DateTimeOffset? TakeOff, DateTimeOffset? TopOfClimb, DateTimeOffset? TopOfDescent,
    DateTimeOffset? Landing, DateTimeOffset? OnBlocks);

/// <param name="About">wayPoint worked them out; else they are the plan's own.</param>
public sealed record LeavingTimes(DateTimeOffset? TakeOff, DateTimeOffset? Landing, bool About);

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

    public static LeavingTimes Planned(PlanSummary p) => new(p.Times.EstOff, p.Times.EstOn, false);

    /// <summary>
    /// The take-off and the landing to expect before the take-off, at the gate as the earliest they can be. Never a take-off that
    /// has passed. Null for a flight that has been in the air.
    /// </summary>
    public static LeavingTimes? OnGround(PlanSummary p, IReadOnlyList<StageRow> stages, DateTimeOffset now)
    {
        if (stages.Any(s => s.Stage is not (null or FlightStage.Prepare or FlightStage.TaxiOut))) return null;
        var t = p.Times;
        // Back at the stand the off blocks of before says nothing of the next.
        var left = stages.LastOrDefault(s => s.Stage is not null)?.Stage == FlightStage.TaxiOut;
        var late = t.EstOut is not { } planned ? TimeSpan.Zero
            : left ? FlightFigures.Times(stages).OffBlocks - planned ?? TimeSpan.Zero
            : now > planned ? now - planned : TimeSpan.Zero;
        if (t.EstOff + late < now) late = now - t.EstOff!.Value;
        return new(t.EstOff + late, t.EstOn + late, late != TimeSpan.Zero);
    }

    /// <summary>The plan's landing, as late or early as the latest gate that was seen and has a time on the plan.</summary>
    public static DateTimeOffset? LandingAfter(PlanSummary p, IReadOnlyList<StageRow> stages, DateTimeOffset? topOfDescent)
    {
        var t = From(p);
        var flown = stages.Standing().SkipWhile(s => s.Stage != FlightStage.Cruise).ToList();
        // A cruise after another climb is a step's, or the one before it was a level on the way up: neither is the plan's top of climb.
        var level = flown.SkipWhile(s => s.Stage != FlightStage.Climb).Any(s => s.Stage == FlightStage.Cruise) ? null : flown.FirstOrDefault()?.At;
        return t.Landing + (topOfDescent - t.TopOfDescent ?? level - t.TopOfClimb ?? FlightFigures.Times(stages).TakeOff - t.TakeOff ?? TimeSpan.Zero);
    }
}
