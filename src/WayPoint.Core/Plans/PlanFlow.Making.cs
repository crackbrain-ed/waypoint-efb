using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <summary>What the flow knows of a plan made in wayPoint's own window: the press, the step and its words.</summary>
public sealed partial class PlanFlow
{
    /// <summary>The one press of this Start is used.</summary>
    public bool Pressed { get; private set; }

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
    private string? MakingWindowState => Making is not { } step ? null : step.Works ? "working" : "stopped";

    private string FillWords => $"Fill in {_planner.Planner}";
    private string MakingSignInWords => $"Sign in to {_planner.Planner}";
    private string GenerateWords => $"Generate it in {_planner.Planner}";
    private string MakingLookWords => $"Look at {_planner.Planner}";
    private string MakingAgainWords => $"Open {_planner.Planner} again";

    /// <summary>No window yet, after a restart or with the switch turned on since Start: with the press unused, it presses.</summary>
    private bool MakingIdle => Making is null && OpensWindow && !Pressed;

    /// <summary>The one filled button, by what it does; null while wayPoint works, and where reading the plan is the thing to do.</summary>
    private string? MakingOpenWords => Making is not { } step ? MakingIdle ? FillWords : null
        : step.Works ? null
        : step.At switch
        {
            MakingAt.NoRuntime or MakingAt.NotFound => null,
            MakingAt.SignedOut => MakingSignInWords,
            MakingAt.RobotCheck => CheckWords,
            MakingAt.Yours => GenerateWords,
            MakingAt.Closed or MakingAt.Limited => MakingAgainWords,
            MakingAt.PageChanged or MakingAt.NoAnswer => MakingLookWords,
            _ => FormWords,
        };

    /// <summary>The one value that stopped it, both sides.</summary>
    private AskDifference? MakingDifference => Making is not { At: MakingAt.Differs } step ? null : new(
        $"wayPoint did not press {_planner.Making?.Button}: {step.Label} is not the same.", $"Check the form, correct it and press {_planner.Making?.Button} there.",
        new("This flight", step.Sent), new($"The {_planner.Planner} form", step.Shown));

    private (string Title, string Line) MakingWords(bool open, string title, string line)
    {
        if (Making is not { } step)
            return (title, open && MakingIdle ? $"Press {FillWords}: wayPoint fills in its form with this flight." : line);
        if (open && step.At is MakingAt.Working or MakingAt.Pressed or MakingAt.Reading) title = "Making your plan";
        var (planner, button) = (_planner.Planner, _planner.Making?.Button);
        line = step.At switch
        {
            MakingAt.Working => $"wayPoint fills in {planner}'s form, checks it and presses {button} once. Nothing to press.",
            MakingAt.Yours => $"{planner} is filled in. Press {GenerateWords}, then {button} there; wayPoint reads the plan after that.",
            MakingAt.Pressed => $"wayPoint pressed {button} and waits for {planner}'s plan. Nothing to press.",
            MakingAt.SignedOut => $"You are not signed in to {planner}. Press {MakingSignInWords}: wayPoint goes on by itself after that.",
            MakingAt.RobotCheck => $"{planner} asks for a security check. Press {CheckWords}: wayPoint goes on by itself after that.",
            MakingAt.Differs => $"{step.Label} is {Or(step.Shown)} on {planner}'s page, and wayPoint sent {Or(step.Sent)}. Press {FormWords}, correct it, then press {button} there.",
            MakingAt.Missing => $"wayPoint can't find {step.Label} on {planner}'s page. Press {FormWords}, check it, then press {button} there.",
            MakingAt.NoButton => $"wayPoint can't find {button} on {planner}'s page. Press {FormWords} and generate the plan there.",
            MakingAt.PageChanged => $"wayPoint doesn't know the page {planner} shows. Press {MakingLookWords} and make the plan there, then press I've generated it.",
            MakingAt.NoRuntime => $"wayPoint's own browser can't run on this PC, so {planner} is in your browser. Press Generate there, then come back and press I've generated it.",
            MakingAt.NoAnswer => $"{planner} has not answered in time. Press {MakingLookWords}: make the plan there if it is missing, then press I've generated it.",
            MakingAt.Closed => $"{planner}'s page is closed. Press {MakingAgainWords} to go on, or I've generated it if the plan is made.",
            MakingAt.Limited => $"{step.Shown} Press {MakingAgainWords} then, or make the plan in your browser and press I've generated it.",
            MakingAt.NotRecorded => $"wayPoint can't save right now, so it did not press. Press Look at the form, then {button} there.",
            MakingAt.Reading => $"{planner} made the plan. wayPoint is reading it. Nothing to press.",
            MakingAt.NotFound => $"{planner} showed a plan, but wayPoint can't find it yet. Press I've generated it.",
            _ => line,
        };
        if (Pressed && step.At is not (MakingAt.Working or MakingAt.Yours or MakingAt.Pressed or MakingAt.Reading or MakingAt.NotRecorded))
            line += " wayPoint pressed it once for this Dispatch and does not press again.";
        return (title, line);

        static string Or(string? value) => string.IsNullOrEmpty(value) ? "empty" : value;
    }
}
