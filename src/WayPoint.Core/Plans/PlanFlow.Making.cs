using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <summary>What the flow knows of a plan made in wayPoint's own window: the press, the step and its words.</summary>
public sealed partial class PlanFlow
{
    /// <summary>The one press of this Start is used.</summary>
    public bool Pressed { get; private set; }

    /// <summary>Where the window's job stands; null when there is none. Held in memory only.</summary>
    public MakingStep? Making { get; set; }

    /// <summary><b>Open SimBrief</b> opens wayPoint's window for this flight, not the browser.</summary>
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

    private const string FillWords = "Fill in SimBrief", MakingSignInWords = "Sign in to SimBrief", GenerateWords = "Generate it in SimBrief",
        MakingLookWords = "Look at SimBrief", MakingAgainWords = "Open SimBrief again";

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
        $"wayPoint did not press Generate Flight: {step.Label} is not the same.", "Check the form, correct it and press Generate Flight there.",
        new("This flight", step.Sent), new("The SimBrief form", step.Shown));

    private (string Title, string Line) MakingWords(bool open, string title, string line)
    {
        if (Making is not { } step)
            return (title, open && MakingIdle ? $"Press {FillWords}: wayPoint fills in its form with this flight." : line);
        if (open && step.At is MakingAt.Working or MakingAt.Pressed or MakingAt.Reading) title = "Making your plan";
        line = step.At switch
        {
            MakingAt.Working => "wayPoint fills in SimBrief's form, checks it and presses Generate Flight once. Nothing to press.",
            MakingAt.Yours => $"SimBrief is filled in. Press {GenerateWords}, then Generate Flight there; wayPoint reads the plan after that.",
            MakingAt.Pressed => "wayPoint pressed Generate Flight and waits for SimBrief's plan. Nothing to press.",
            MakingAt.SignedOut => $"You are not signed in to SimBrief. Press {MakingSignInWords}: wayPoint goes on by itself after that.",
            MakingAt.RobotCheck => $"SimBrief asks for a security check. Press {CheckWords}: wayPoint goes on by itself after that.",
            MakingAt.Differs => $"{step.Label} is {Or(step.Shown)} on SimBrief's page, and wayPoint sent {Or(step.Sent)}. Press {FormWords}, correct it, then press Generate Flight there.",
            MakingAt.Missing => $"wayPoint can't find {step.Label} on SimBrief's page. Press {FormWords}, check it, then press Generate Flight there.",
            MakingAt.NoButton => $"wayPoint can't find Generate Flight on SimBrief's page. Press {FormWords} and generate the plan there.",
            MakingAt.PageChanged => $"wayPoint doesn't know the page SimBrief shows. Press {MakingLookWords} and make the plan there, then press I've generated it.",
            MakingAt.NoRuntime => "wayPoint's own browser can't run on this PC, so SimBrief is in your browser. Press Generate there, then come back and press I've generated it.",
            MakingAt.NoAnswer => $"SimBrief has not answered in time. Press {MakingLookWords}: make the plan there if it is missing, then press I've generated it.",
            MakingAt.Closed => $"SimBrief's page is closed. Press {MakingAgainWords} to go on, or I've generated it if the plan is made.",
            MakingAt.Limited => $"{step.Shown} Press {MakingAgainWords} then, or make the plan in your browser and press I've generated it.",
            MakingAt.NotRecorded => "wayPoint can't save right now, so it did not press. Press Look at the form, then Generate Flight there.",
            MakingAt.Reading => "SimBrief made the plan. wayPoint is reading it. Nothing to press.",
            MakingAt.NotFound => "SimBrief showed a plan, but wayPoint can't find it yet. Press I've generated it.",
            _ => line,
        };
        if (Pressed && step.At is not (MakingAt.Working or MakingAt.Yours or MakingAt.Pressed or MakingAt.Reading or MakingAt.NotRecorded))
            line += " wayPoint pressed it once for this Dispatch and does not press again.";
        return (title, line);

        static string Or(string? value) => string.IsNullOrEmpty(value) ? "empty" : value;
    }
}
