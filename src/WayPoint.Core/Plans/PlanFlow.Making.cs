using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <summary>What the flow knows of a plan made in wayPoint's own window: the press, the step and its words.</summary>
public sealed partial class PlanFlow
{
    /// <summary>The one press of this Start is used.</summary>
    public bool Pressed { get; private set; }

    /// <summary>That press never went to the page: nothing was pressed. Known in the run it was allowed in only.</summary>
    public bool GivenBack { get; set; }

    /// <summary>It was allowed in this run, and what came of it is known here. One that is only in the file may have been pressed or not.</summary>
    public bool PressedInThisRun { get; set; }

    /// <summary>The button was pressed, as far as wayPoint can tell: a plan may be there.</summary>
    private bool PressMade => Pressed && !GivenBack;

    /// <summary>Where the window's job stands; null when there is none. Held in memory only.</summary>
    public MakingStep? Making { get; set; }

    /// <summary>The button that opens the planner opens wayPoint's window for this flight, not the browser.</summary>
    public bool OpensWindow { get; set; }

    public PlanEffects Press(DateTimeOffset now)
    {
        List<PlanEvent> events = [];
        Pressed = PressedInThisRun = true;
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
        $"wayPoint did not press {_planner.Making?.Button}: {step.Label} is not the same.", $"Check the form, correct it and press {_planner.Making?.Button} there.",
        new("This flight", step.Sent), new($"The {_planner.Planner} form", step.Shown));

    private string FillLine => $"Press {FillWords}: wayPoint fills in its form with this flight.";

    /// <summary>wayPoint pressed and has no window to see what came of it, as after a restart: a plan may be there, so it is looked for first.</summary>
    private string PressedWords(string line)
    {
        if (_read == "checking" && NoPlanWindow) return line;
        var button = _planner.Making?.Button ?? "it";
        var once = PressedInThisRun ? $"wayPoint pressed {button} once for this Dispatch and does not press again" : MayHavePressed(button);
        return NotThere && NoPlanWindow ? $"{line} {once}: look in {_planner.Planner} before you make another."
            : $"The plan may already be in {_planner.Planner}: look there first and make it there if it is missing, then press I've generated it. {once}.";
    }

    private static string MayHavePressed(string button) => $"wayPoint may have pressed {button} for this Dispatch and does not press again";

    private (string Title, string Line) MakingWords(bool open, string title, string line)
    {
        if (open && MakingOver) return (title, line);
        if (open && PressMade && Making is null or { At: MakingAt.InBrowser or MakingAt.NoRuntime }) return (title, PressedWords(line));
        if (Making is not { } step) return (title, open && MakingIdle ? FillLine : line);
        if (open && step.At is MakingAt.Working or MakingAt.Pressed or MakingAt.Reading) title = "Making your plan";
        var (planner, button) = (_planner.Planner, _planner.Making?.Button);
        line = step.At switch
        {
            MakingAt.Working => $"wayPoint fills in {planner}'s form, checks it and presses {button} once. Nothing to press.",
            MakingAt.Yours => $"{planner} is filled in. Press {GenerateWords}, then {button} there; wayPoint reads the plan after that.",
            // With the planner switched off nothing more is said of its plan once the wait is over, so that is not promised.
            MakingAt.Pressed => $"wayPoint {(PressedInThisRun ? "" : "may have ")}pressed {button} and waits for {planner}'s plan. Nothing to press.{(PlannerOff ? "" : " If no plan comes, wayPoint says so here.")}",
            MakingAt.SignedOut => $"You are not signed in to {planner}. Press {MakingSignInWords}: wayPoint goes on by itself after that.",
            MakingAt.RobotCheck => $"{planner} asks for a security check. Press {CheckWords}: wayPoint goes on by itself after that.",
            MakingAt.Differs => $"{step.Label} is {Or(step.Shown)} on {planner}'s page, and wayPoint sent {Or(step.Sent)}. Press {FormWords}, correct it, then press {button} there.",
            MakingAt.Missing => $"wayPoint can't find {step.Label} on {planner}'s page. Press {FormWords}, check it, then press {button} there.",
            MakingAt.NoButton => $"wayPoint can't find {button} on {planner}'s page. Press {FormWords} and generate the plan there.",
            MakingAt.PageChanged => $"wayPoint doesn't know the page {planner} shows. Press {MakingLookWords} and make the plan there, then press I've generated it.",
            // The plan is being read, or it was not there: that is said, not where to make it.
            MakingAt.NoRuntime when _read == "checking" || NotThere => line,
            MakingAt.NoRuntime => $"wayPoint's own browser can't run on this PC, so {planner} is in your browser. Press Generate there, then come back and press I've generated it.",
            MakingAt.NoAnswer => $"{planner} has not answered in time. Press {MakingLookWords}: make the plan there if it is missing, then press I've generated it.",
            MakingAt.Closed => $"{planner}'s page is closed. Press {MakingAgainWords} to go on, or I've generated it if the plan is made.",
            MakingAt.Limited => $"{step.Shown} Press {MakingAgainWords} then, or make the plan in your browser and press I've generated it.",
            MakingAt.NotRecorded => $"wayPoint can't save right now, so it did not press. Press Look at the form, then {button} there.",
            MakingAt.Reading => $"{planner} made the plan. wayPoint is reading it. Nothing to press.",
            MakingAt.Changed => $"This flight or your {planner} ID changed after wayPoint filled in the form, so it did not press {button}. {FillLine}",
            MakingAt.NotFound => $"{planner} showed a plan, but wayPoint can't find it yet. Press I've generated it.",
            _ => line,
        };
        if (PressMade && step.At is not (MakingAt.Working or MakingAt.Yours or MakingAt.Pressed or MakingAt.Reading or MakingAt.NotRecorded))
            line += PressedInThisRun ? " wayPoint pressed it once for this Dispatch and does not press again." : $" {MayHavePressed(button ?? "it")}.";
        return (title, line);

        static string Or(string? value) => string.IsNullOrEmpty(value) ? "empty" : value;
    }
}
