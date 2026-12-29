using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <summary>What the flow knows of a plan made in wayPoint's own window: the press, the step and its words.</summary>
public sealed partial class PlanFlow
{
    /// <summary>The one press of this Start is used.</summary>
    public bool Pressed { get; private set; }

    /// <summary>That press never went to the page: nothing was pressed. Known in the run it was allowed in only.</summary>
    public bool GivenBack { get; set; }

    /// <summary>The button was pressed, as far as wayPoint can tell: a plan may be there.</summary>
    private bool PressMade => Pressed && !GivenBack;

    /// <summary>Where the window's job stands; null when there is none. Held in memory only.</summary>
    public MakingStep? Making { get; set; }

    /// <summary>The button that opens the planner opens wayPoint's window for this flight, not the browser.</summary>
    public bool OpensWindow { get; set; }

    public PlanEffects Press(DateTimeOffset now)
    {
        List<PlanEvent> events = [];
        Pressed = true;
        Add(events, now, EventKind.PlanPressed, new { at = now });
        return new(events);
    }

    /// <summary>working or stopped; null while there is no job.</summary>
    private string? MakingWindowState => MakingOver || Making is not { At: not MakingAt.InBrowser } step ? null : step.Works ? "working" : "stopped";

    private string FillWords => $"Fill in {_planner.Planner}";
    private string MakingSignInWords => $"Sign in to {_planner.Planner}";
    private string GenerateWords => $"Generate it in {_planner.Planner}";
    private string MakingLookWords => $"Look at {_planner.Planner}";
    private string MakingAgainWords => $"Open {_planner.Planner} again";

    /// <summary>No window yet, after a restart or with the switch turned on since Start: with the press unused, it presses.</summary>
    private bool MakingIdle => Making is null && OpensWindow && !PressMade;

    /// <summary>The ask is about the pilot's own browser, or nothing is open.</summary>
    private bool NoPlanWindow => Making is null or { At: MakingAt.InBrowser or MakingAt.NoRuntime };

    /// <summary>The planner is switched off: of its window only a press already made still counts, until the page has answered it.</summary>
    private bool MakingOver => PlannerOff && Making is not { At: MakingAt.Pressed };

    /// <summary>The one filled button, by what it does; null while wayPoint works, and where reading the plan is the thing to do.</summary>
    private string? MakingOpenWords => MakingOver ? null : Making is not { } step ? MakingIdle ? FillWords : null
        : step.Works ? null
        : step.At switch
        {
            MakingAt.NoRuntime or MakingAt.InBrowser or MakingAt.NotFound => null,
            MakingAt.Changed => FillWords,
            MakingAt.SignedOut => MakingSignInWords,
            MakingAt.RobotCheck => CheckWords,
            MakingAt.Yours => GenerateWords,
            MakingAt.Closed or MakingAt.Limited => MakingAgainWords,
            MakingAt.PageChanged or MakingAt.NoAnswer => MakingLookWords,
            _ => FormWords,
        };

    /// <summary>The one value that stopped it, both sides.</summary>
    private AskDifference? MakingDifference => MakingOver || Making is not { At: MakingAt.Differs } step ? null : new(
        $"wayPoint did not press {_planner.Making?.Button}: {step.Label} is not the same.", $"Correct it on the form, then press {_planner.Making?.Button} there.",
        new("This flight", step.Sent), new($"The {_planner.Planner} form", step.Shown));

    /// <summary>wayPoint pressed and has no window to see what came of it, as after a restart: a plan may be there, so it is looked for first.</summary>
    private string PressedWords(string line)
    {
        if (_read == "checking" && NoPlanWindow) return line;
        return NotThere && NoPlanWindow ? $"{line} {NotAgain}: look in {_planner.Planner} before you generate another."
            : $"{MayBeThere} Generate it there only if it is missing, then press I've generated it. {NotAgain}.";
    }

    private string MayBeThere => $"The plan may already be in {_planner.Planner}.";

    /// <summary>Of a press that was made and of one that may have been: which of them it was, the pilot can't use.</summary>
    private string NotAgain => $"wayPoint does not press {_planner.Making?.Button ?? "it"} again for this Dispatch";

    private (string Title, string Line) MakingWords(bool open, string title, string line)
    {
        if (open && MakingOver) return (title, line);
        if (open && PressMade && Making is null or { At: MakingAt.InBrowser or MakingAt.NoRuntime }) return (title, PressedWords(line));
        if (Making is not { } step) return (title, open && MakingIdle ? $"{_planner.Planner}'s form is not filled in yet." : line);
        if (open && step.At is MakingAt.Working or MakingAt.Pressed) title = "Generating your plan";
        else if (open && step.At == MakingAt.Reading) title = "Reading your plan";
        var (planner, button) = (_planner.Planner, _planner.Making?.Button);
        // After a press a plan may be there, so another is generated only where it is not.
        var generate = PressMade ? $"{MayBeThere} Generate it there only if it is missing" : "Generate it there";
        line = step.At switch
        {
            MakingAt.Working => $"wayPoint fills in {planner}'s form and presses {button} once.",
            MakingAt.Yours => $"{planner} is filled in. Press {button} there: wayPoint reads the plan after that.",
            // With the planner switched off nothing more is said of its plan once the wait is over, so that is not promised.
            MakingAt.Pressed => $"Waiting for {planner}'s plan.{(PlannerOff ? "" : " If none comes, wayPoint says so here.")}",
            MakingAt.SignedOut => Core.Words.SignedOut(planner),
            MakingAt.RobotCheck => Core.Words.SecurityCheck(planner),
            MakingAt.Differs => $"{step.Label} is {Or(step.Shown)} on {planner}'s page, and wayPoint sent {Or(step.Sent)}. Correct it there, then press {button}.",
            MakingAt.Missing => $"wayPoint can't find {step.Label} on {planner}'s page. Set it there, then press {button}.",
            MakingAt.NoButton => $"wayPoint can't find {button} on {planner}'s page. {generate}.",
            MakingAt.PageChanged => $"wayPoint doesn't know the page {planner} shows. {generate}, then press I've generated it.",
            // The plan is being read, or it was not there: that is said, not where to make it.
            MakingAt.NoRuntime when _read == "checking" || NotThere => line,
            MakingAt.NoRuntime => $"{Core.Words.NoWindow} {planner} is open in your browser, filled in. Press {button} there, then press I've generated it.",
            MakingAt.NoAnswer => $"{planner} didn't answer. If the plan is missing there, generate it, then press I've generated it.",
            MakingAt.Closed => $"{planner}'s page is closed.",
            MakingAt.Limited when PressMade => $"{step.Shown} {MayBeThere} Generate it only if it is missing.",
            MakingAt.Limited => $"{step.Shown} {MakingAgainWords} then, or generate the plan in your browser.",
            MakingAt.NotRecorded => $"wayPoint can't save right now, so it did not press {button}. Press it there.",
            MakingAt.Reading => $"{planner} has generated it.",
            MakingAt.Changed => $"This flight or your {planner} ID changed, so wayPoint did not press {button}. {planner}'s form needs filling in again.",
            MakingAt.NotFound => $"{planner} showed a plan, but wayPoint can't find it yet. Press I've generated it.",
            _ => line,
        };
        if (PressMade && step.At is not (MakingAt.Working or MakingAt.Yours or MakingAt.Pressed or MakingAt.Reading or MakingAt.NotRecorded))
            line += $"{(step.At is MakingAt.Differs or MakingAt.Missing or MakingAt.Closed or MakingAt.Changed ? $" {MayBeThere}" : "")} {NotAgain}.";
        return (title, line);

        static string Or(string? value) => string.IsNullOrEmpty(value) ? "empty" : value;
    }
}
