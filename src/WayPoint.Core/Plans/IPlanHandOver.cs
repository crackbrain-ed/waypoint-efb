using WayPoint.Core.Session;

namespace WayPoint.Core.Plans;

/// <summary>Where the flight's values go when a plan is to be made with them.</summary>
public interface IPlanHandOver
{
    Uri Page(FlightValues values, string staticId, string? airframe = null);

    /// <summary>Makes the plan in a window of wayPoint's own. Returns at once.</summary>
    void Make(PlanJob job) => job.Told.NoWindow();

    /// <summary>Nobody waits for the plan any more.</summary>
    void Stop() { }

    /// <summary>
    /// The press is the pilot's now, and the window stays. True: one was asked for and is not made, also when the flight said yes
    /// to it. False: none was asked for, or it was handed to the page already.
    /// </summary>
    bool TakeBack() => false;

    /// <summary>A job is running.</summary>
    bool Busy => false;
}

/// <param name="Pressed">The one press of this Start is used already.</param>
/// <param name="Presses">wayPoint presses Generate Flight itself; without it the pilot does, and wayPoint only watches the page.</param>
public sealed record PlanJob(string FlightId, Uri Address, IReadOnlyList<PlanField> Fields, bool Pressed, IPlanJobTold Told, bool Presses = true);

/// <summary>What a job tells its flight. Every call returns at once.</summary>
public interface IPlanJobTold
{
    void Step(MakingStep step);
    /// <summary>True only after the press is in the file.</summary>
    Task<bool> MayPressAsync();
    void BriefingSeen();
    void NoWindow();
    /// <summary>The pilot chose their own browser in the window's notice.</summary>
    void UseBrowser() { }
}

/// <summary>Where the making of a plan stands. Never stored.</summary>
public enum MakingAt
{
    Working, Pressed, Yours, SignedOut, RobotCheck, Differs, Missing, NoButton, PageChanged, NoRuntime, NoAnswer, Closed, NotRecorded, Reading, NotFound, Limited,
}

/// <param name="Shown">What the page showed. It is held in memory only: never logged or stored.</param>
public sealed record MakingStep(MakingAt At, string? Label = null, string? Sent = null, string? Shown = null)
{
    public bool Works => At is MakingAt.Working or MakingAt.Pressed or MakingAt.Reading;
    /// <summary>The pilot has something to do on the page, after which wayPoint goes on by itself.</summary>
    public bool Waits => At is MakingAt.SignedOut or MakingAt.RobotCheck or MakingAt.Yours;
}

/// <summary>SimBrief's planning page, with the values in its address.</summary>
public sealed class PrefilledPage : IPlanHandOver
{
    public Uri Page(FlightValues values, string staticId, string? airframe = null) => SimBriefAddress.Prefill(values, staticId, airframe);
}
