using WayPoint.Core.Network;

namespace WayPoint.Core.Plans;

/// <summary>What the filing ask says while wayPoint files, or has stopped, and what its own filing needs of the plan.</summary>
public sealed partial class PlanFlow
{
    /// <summary>Where the filing stands; null while wayPoint does not file, and the ask then reads as ever.</summary>
    public FilingStep? Filing { get; set; }
    /// <summary>The one press is used: no line may tell the pilot to press File Plan.</summary>
    public bool FilingPressed { get; set; }

    /// <summary>
    /// The checks a filing rests on: the plan is tonight's and the pick's aircraft, nothing newer was read, and it is no
    /// older plan taken by hand, which the airline's own may still replace.
    /// </summary>
    public bool FilingChecksPass => _picked is not null && !Newer && _accepted is null
        && TonightsPlan.Judge(_picked, _start, _staticId, _cancelled, Accepted) is Verdict.Tonights
        && !(_airline && AircraftCheck().State == "differs") && BookingDifference is null;

    /// <summary>
    /// For a booked flight: the first way the plan vAMSYS dispatched differs from the booking (callsign, airports, aircraft).
    /// What can't be compared does not count. Null otherwise.
    /// </summary>
    public MatchDifference? BookingDifference => _airline && _picked is { } plan && _pick is { } pick
        ? PlanBookingMatch.Judge(plan, _start, pick).FirstOrDefault(d => !d.CantCompare) : null;

    private string? FilingWindowState => Filing is not { } step ? null
        : step.Works ? "working" : step.Waits || step.At == FilingAt.StillConnected ? "waiting" : FilingUntil is not null ? "limited" : "stopped";

    /// <summary>When wayPoint files by itself again, as the whole minute after its limit; null when it is not waiting for that.</summary>
    private DateTimeOffset? FilingUntil => !FilingPressed && Filing is { At: FilingAt.Limited, Until: { } until }
        ? new DateTimeOffset(until.UtcTicks + TimeSpan.TicksPerMinute - 1 - (until.UtcTicks + TimeSpan.TicksPerMinute - 1) % TimeSpan.TicksPerMinute, TimeSpan.Zero) : null;

    /// <summary>The one value that stopped the filing, both sides; null when the stop is not one value.</summary>
    private AskDifference? FilingDifference => FilingPressed || Filing is not { Label: { } label } step || label.StartsWith('?') ? null
        : step.At switch
        {
            FilingAt.Differs => Filed(label, "Your plan", "The VATSIM form"),
            FilingAt.TextDiffers => Filed(label, "Your plan", "The filing link"),
            FilingAt.ChecksDiffer => Filed(Field(label), "Your plan", "Your booking"),
            _ => null,
        };

    private AskDifference Filed(string field, string here, string there) => new(
        $"wayPoint did not file: the {field} is not the same.", "wayPoint can't tell which is right. Check the form and file it there.",
        new(here, Filing!.Sent), new(there, Filing!.Shown));

    private const string CheckWords = "Do the security check", FormWords = "Look at the form";
    private const string FilingSignInWords = "Sign in to VATSIM", FilingLookWords = "Look at myVATSIM", FileItMyselfWords = "File it myself";

    /// <summary>The one filled button, by what it does; null while wayPoint works and nothing is to be pressed.</summary>
    private string? FilingOpenWords => Filing is not { } step || step.Works || FilingUntil is not null || step.At == FilingAt.StillConnected ? null
        : FilingPressed || step.At is FilingAt.CantTell or FilingAt.NotRecorded ? FilingLookWords
        : step.At switch
        {
            FilingAt.SignedOut => FilingSignInWords,
            FilingAt.RobotCheck => CheckWords,
            // Within wayPoint's own limit its window can't open: the pilot's way is the one that works now.
            FilingAt.NoRuntime or FilingAt.Limited => FileItMyselfWords,
            _ => FormWords,
        };

    /// <summary>wayPoint's own limit holds its window back until the time in the line, and wayPoint does not go on by itself then.</summary>
    private bool FilingLimited => Filing is { At: FilingAt.Limited } && !FilingPressed && FilingUntil is null;

    /// <summary>The press was made, and whether it filed is not known: nothing invites a second filing.</summary>
    private bool MayBeFiled => Filing is { Works: false } step && step.At != FilingAt.NotRecorded && (FilingPressed || step.At == FilingAt.CantTell);

    private const string FileAtAirline = $"Press {FileItMyselfWords}: your airline's site opens, and Send to VATSIM on your booking files the plan.";
    private const string FileAtVatsim = $"Press {FileItMyselfWords}: myVATSIM opens, filled in from your plan, and Submit there files it.";

    private static string Field(string field) => field switch { "from" => "departure", "to" => "destination", _ => field };

    /// <summary>The line and the button of a filing made again in flight, where no ask stands for it.</summary>
    public string FilingSays => FilingLine(true, "wayPoint is filing your plan on VATSIM. Nothing to press.");
    public string? FilingButton => FilingOpenWords;

    private string FilingLine(bool open, string usual)
    {
        if (!open || Filing is not { } step) return usual;
        const string cantTell = $"Can't tell if the plan was filed. Press {FilingLookWords} to see.";
        var said = step.At switch
        {
            FilingAt.Checking => "wayPoint is checking your plan and VATSIM before it files. Nothing to press.",
            FilingAt.Working => "wayPoint is filing your plan on VATSIM. Nothing to press.",
            FilingAt.Pressed => "wayPoint pressed File Plan and waits for VATSIM to show the filing. Nothing to press.",
            FilingAt.CantTell => cantTell,
            FilingAt.NotRecorded => $"wayPoint can't save the press, so it did not press. Press {FilingLookWords} to see the site.",
            _ when FilingPressed => cantTell,
            FilingAt.SignedOut => $"You are not signed in to VATSIM. Press {FilingSignInWords}: wayPoint goes on by itself after that.",
            FilingAt.RobotCheck => $"VATSIM asks for a security check. Press {CheckWords}: wayPoint goes on by itself after that.",
            FilingAt.StillConnected => $"You are still connected as {step.Label}. Disconnect in vPilot: wayPoint files after that.",
            FilingAt.OtherFiling => "VATSIM already shows a plan of yours for these airports, so wayPoint filed nothing.",
            FilingAt.ChecksDiffer when step.Label is { } field =>
                $"wayPoint did not file: the plan has {Field(field)} {step.Sent}, the booking {step.Shown}.",
            FilingAt.ChecksDiffer => "wayPoint did not file: the plan's checks don't all pass.",
            FilingAt.NoText => "wayPoint did not file: the plan has no filing text it can read.",
            // A difference with nothing shown is one that could not be compared.
            FilingAt.TextDiffers when step.Label?.StartsWith("?", StringComparison.Ordinal) == true =>
                $"wayPoint did not file: it can't compare the {step.Label[1..]}, {step.Shown} in the link and {step.Sent} in the plan.",
            FilingAt.TextDiffers => $"wayPoint did not file: the link has {step.Label} {step.Shown}, the plan {step.Sent}.",
            FilingAt.Unread => "wayPoint did not file: VATSIM can't be read right now.",
            FilingAt.Differs => $"wayPoint did not file: the form shows {step.Label} {step.Shown}, not {step.Sent}.",
            FilingAt.Missing => $"wayPoint did not file: it can't find the {step.Label} on the page.",
            FilingAt.PageError => "wayPoint did not file: the page reports an error.",
            FilingAt.NoButton => "wayPoint did not file: it can't find one File Plan button.",
            FilingAt.ButtonOff => "wayPoint did not file: the File Plan button is off.",
            FilingAt.PageChanged => "wayPoint did not file: the page is not the form it knows.",
            FilingAt.NoAnswer => "wayPoint did not file: the page doesn't answer.",
            FilingAt.NoLongerFits => "wayPoint did not file: the flight or its plan changed.",
            FilingAt.Moved => "wayPoint did not file: the flight has left its stand, or wayPoint lost sight of the aircraft.",
            FilingAt.Limited when FilingUntil is { } until =>
                $"wayPoint files by itself at {until.UtcDateTime:HH:mm}Z. It has asked myVATSIM as often as it may for now.",
            FilingAt.Limited => $"wayPoint did not file. {step.Shown} Press {FileItMyselfWords} to file it now, or {FormWords} after that time.",
            FilingAt.Closed => "The window was closed before wayPoint filed.",
            FilingAt.NoRuntime => $"wayPoint can't open its own window on this PC. {(_airline ? FileAtAirline : FileAtVatsim)}",
            _ => usual,
        };
        // Every other stop has the form to look at.
        return FilingOpenWords == FormWords ? $"{said} Press {FormWords} to check it and file it there." : said;
    }
}
