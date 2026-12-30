namespace WayPoint.Core.Plans;

/// <summary>Where the flight's values go when a plan is to be made with them.</summary>
public interface IPlanHandOver
{
    /// <summary>Makes the plan in a window of wayPoint's own. Returns at once.</summary>
    void Make(PlanJob job) => job.Told.NoPage();

    /// <summary>Nobody waits for the plan any more.</summary>
    void Stop() { }

    /// <summary>
    /// The press is the pilot's now, and the window stays. True: one was asked for and is not made, also when the flight said yes
    /// to it. False: none was asked for, or it was handed to the page already.
    /// </summary>
    bool TakeBack() => false;

    /// <summary>A job is running.</summary>
    bool Busy => false;
    /// <summary>A press or wayPoint's own way to it is under way: the window does not merely wait for the pilot.</summary>
    bool Works => Busy;
}

/// <param name="Pressed">The one press of this Start is used already.</param>
/// <param name="Presses">wayPoint makes the press itself; without it the pilot does, and wayPoint only watches the page.</param>
public sealed record PlanJob(string FlightId, Uri Address, IReadOnlyList<PlanField> Fields, bool Pressed, IPlanJobTold Told, bool Presses = true)
{
    /// <summary>The flight's planner, whose page it is.</summary>
    public required PlanMaking On { get; init; }
}

/// <summary>What a job tells its flight. Every call returns at once.</summary>
public interface IPlanJobTold
{
    void Step(MakingStep step);
    /// <summary>True only after the press is in the file.</summary>
    Task<bool> MayPressAsync();
    /// <summary>It said yes, and nothing went to the page. Told only where that is certain.</summary>
    void NotPressed();
    /// <summary>The pilot's switch, as it is now: asked again when the press goes to the plugin and to the page.</summary>
    bool SwitchedOn { get; }
    /// <summary>This wayPoint acts. While it doesn't, nothing is done in the window, which stays as it is. Any thread.</summary>
    bool MayAct => true;
    void BriefingSeen();
    /// <summary>wayPoint's own browser can't run on this PC.</summary>
    void NoWindow();
    /// <summary>There is no window for this page, for any other reason.</summary>
    void NoPage();
    /// <summary>The pilot chose their own browser in the window's notice.</summary>
    void UseBrowser() { }
}

/// <summary>Where the making of a plan stands. Never stored.</summary>
public enum MakingAt
{
    Working, Pressed, Yours, SignedOut, RobotCheck, Differs, Missing, NoButton, PageChanged, NoRuntime, NoAnswer, Closed, NotRecorded, Reading, NotFound, Limited,
    /// <summary>The flight, or the pilot's id at the planner, is another than the form was filled in for. The window is closed and nothing was pressed.</summary>
    Changed,
    /// <summary>No window of wayPoint's for it: the page is in the pilot's browser.</summary>
    InBrowser,
}

/// <param name="Shown">What the page showed. It is held in memory only: never logged or stored.</param>
public sealed record MakingStep(MakingAt At, string? Label = null, string? Sent = null, string? Shown = null)
{
    public bool Works => At is MakingAt.Working or MakingAt.Pressed or MakingAt.Reading;
    /// <summary>The pilot has something to do on the page, after which wayPoint goes on by itself.</summary>
    public bool Waits => At is MakingAt.SignedOut or MakingAt.RobotCheck or MakingAt.Yours;
}

/// <summary>No window of wayPoint's own: the page opens in the pilot's browser.</summary>
public sealed class NoPlanWindow : IPlanHandOver;
