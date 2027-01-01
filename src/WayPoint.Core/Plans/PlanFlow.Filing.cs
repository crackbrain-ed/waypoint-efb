using WayPoint.Core.Network;

namespace WayPoint.Core.Plans;

/// <summary>What the filing ask says while wayPoint files, or has stopped, and what its own filing needs of the plan.</summary>
public sealed partial class PlanFlow
{
    /// <summary>Where the filing stands; null while wayPoint does not file, and the ask then reads as ever.</summary>
    public FilingStep? Filing { get; set; }
    /// <summary>The one press is used: no line may tell the pilot to press the button that files.</summary>
    public bool FilingPressed { get; set; }
    /// <summary>A filing after this is the flight's, also when its plan was made later: that of a press before the stop.</summary>
    public DateTimeOffset? FiledSince { get; set; }

    /// <summary>When the flight's filing was gone from the network: one made before closes the ask no more.</summary>
    public DateTimeOffset? FilingGoneAt { get; set; }

    /// <summary>It is filed once more, or passed over: its ask is open again.</summary>
    public void FileAgain()
    {
        if (_asks.TryGetValue(AskId.SubmitFiling, out var ask) && ask is { Done: true, Close: "seen" }) (ask.Done, ask.ClosedAt, ask.Fact) = (false, null, null);
    }

    /// <summary>The press that filed this flight before a Dispatch of it was stopped; null when there was none.</summary>
    public Recording.FilingRecord? PressedBefore(PlanSummary plan) =>
        _cancelled.Select(c => c.Filing).FirstOrDefault(f => f is { MayBeFiled: true } && f.Of?.Same(plan) == true);

    /// <summary>
    /// The checks a filing rests on: the plan is tonight's and the pick's aircraft, nothing newer was read, and it is no
    /// older plan taken by hand, which the airline's own may still replace.
    /// </summary>
    public bool FilingChecksPass => _picked is not null && _matched is not { Plan: null } && !Newer && _accepted is null
        && Judged(_picked) is Verdict.Tonights
        && !(_airline && AircraftCheck().State == "differs") && BookingDifference is null;

    /// <summary>
    /// For a booked flight: the first way the plan the airline dispatched differs from the booking (callsign, airports, aircraft).
    /// What can't be compared does not count. Null otherwise.
    /// </summary>
    public MatchDifference? BookingDifference => _airline && _picked is { } plan && _pick is { } pick
        ? PlanBookingMatch.Judge(plan, _start, pick).FirstOrDefault(d => !d.CantCompare) : null;

    /// <summary>The one press was made, and its network was switched off: nobody sees whether the plan was filed, and no window of it opens.</summary>
    private bool FiledUnseen => NetworkOff && FilingPressed;
    private string FiledUnseenWords => $"wayPoint pressed {FilingPress}. {_names.Network} is switched off, so wayPoint doesn't know if the plan was filed. Look at {FilingSite} in your browser, then press Done.";

    private string? FilingWindowState => FiledUnseen || Filing is not { } step ? null
        : step.Works ? "working" : step.Waits || step.At == FilingAt.StillConnected ? "waiting" : FilingUntil is not null ? "limited" : "stopped";

    /// <summary>When wayPoint files by itself again, as the whole minute after its limit; null when it is not waiting for that.</summary>
    private DateTimeOffset? FilingUntil => !FilingPressed && Filing is { At: FilingAt.Limited, Until: { } until }
        ? new DateTimeOffset(until.UtcTicks + TimeSpan.TicksPerMinute - 1 - (until.UtcTicks + TimeSpan.TicksPerMinute - 1) % TimeSpan.TicksPerMinute, TimeSpan.Zero) : null;

    /// <summary>The one value that stopped the filing, both sides; null when the stop is not one value.</summary>
    private AskDifference? FilingDifference => FilingPressed || Filing is not { Label: { } label } step || label.StartsWith('?') ? null
        : step.At switch
        {
            FilingAt.Differs => Filed(label, "Your plan", $"The {_names.Network} form"),
            FilingAt.TextDiffers => Filed(Field(label), "Your plan", "The filing link"),
            FilingAt.ChecksDiffer => Filed(Field(label), "Your plan", "Your booking"),
            _ => null,
        };

    private AskDifference Filed(string field, string here, string there) => new(
        $"wayPoint did not file: the {field} is not the same.", $"wayPoint doesn't know {(Filing!.At == FilingAt.ChecksDiffer ? "if your plan or your booking" : "which")} is right. {OnceCorrect(field)}",
        new(here, Filing.Sent), new(there, Filing.Shown));

    private const string CheckWords = "Do the security check", FormWords = "Look at the form", FileItMyselfWords = "File it myself";
    private static string OnceCorrect(string field) => $"Correct the {field} on the form if it is wrong, then file it there.";
    private string FilingSignInWords => $"Sign in to {_names.Network}";
    private string FilingLookWords => $"Look at {FilingSite}";

    /// <summary>What the site of the network's filing page is called, and the button there that files.</summary>
    private string FilingSite => _filesOn?.Site ?? _names.Network;
    private string FilingPress => _filesOn?.Button ?? "filing";

    /// <summary>The one filled button, by what it does; null while wayPoint works and nothing is to be pressed.</summary>
    private string? FilingOpenWords => FiledUnseen || Filing is not { } step || step.Works || FilingUntil is not null || step.At == FilingAt.StillConnected ? null
        : FilingPressed && step.At != FilingAt.SignedOut || step.At is FilingAt.CantTell or FilingAt.NotRecorded ? FilingLookWords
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
    private bool MayBeFiled => FiledUnseen || Filing is { Works: false } step && step.At != FilingAt.NotRecorded && (FilingPressed || step.At == FilingAt.CantTell);

    /// <summary>How the pilot files it: on the booking only at an airline that said it has the button for it. A network without a filing page wayPoint knows is only named.</summary>
    private string FileYourself => _site.SendsPlans ? $"Press Send to {_names.Network} on your booking at your airline's site."
        : _filesOn is not null ? $"{FilingSite} opens filled in from your plan. Press {FilingPress} there."
        : $"File it on {_names.Network} yourself.";

    private static string Field(string field) => field switch { "from" => "departure", "to" or "arrival" => "destination", _ => field };

    /// <summary>The line and the button of a filing made again in flight, where no ask stands for it.</summary>
    public string FilingSays => FilingLine(true, $"wayPoint files your plan on {_names.Network}.");
    public string? FilingButton => FilingOpenWords;

    private string FilingLine(bool open, string usual)
    {
        if (!open || Filing is not { } step) return usual;
        var (network, first) = (_names.Network, NetworkClient.ClientNames.First(_names.Network));
        var cantTell = $"wayPoint doesn't know if the plan was filed. Look on {FilingSite} first.";
        var said = step.At switch
        {
            FilingAt.Checking => $"Checking your plan and {network} before filing.",
            FilingAt.Working => $"wayPoint files your plan on {network}.",
            FilingAt.Pressed => "Sent. If your plan doesn't show, wayPoint says so here.",
            FilingAt.CantTell => cantTell,
            FilingAt.NotRecorded => $"wayPoint can't save the flight, so it did not press. File your plan on {FilingSite} yourself.",
            FilingAt.SignedOut when FilingPressed => $"You're signed out of {network}, and your plan may already be filed. Sign in, then look on {FilingSite} before you file it.",
            _ when FilingPressed => cantTell,
            FilingAt.SignedOut => Core.Words.SignedOut(network),
            FilingAt.RobotCheck => Core.Words.SecurityCheck(first),
            FilingAt.StillConnected => $"You are still connected as {step.Label}. Disconnect in {_names.Client}: wayPoint files after that.",
            FilingAt.OtherFiling => $"{first} already shows a plan of yours for these airports, so wayPoint filed nothing.",
            FilingAt.ChecksDiffer when step.Label is { } field =>
                $"wayPoint did not file: the plan has {Field(field)} {step.Sent}, the booking {step.Shown}.",
            FilingAt.ChecksDiffer => "wayPoint did not file: the plan's checks don't all pass.",
            FilingAt.NoText => "wayPoint did not file: the plan has no filing text it can read.",
            // A difference with nothing shown is one that could not be compared.
            FilingAt.TextDiffers when step.Label?.StartsWith("?", StringComparison.Ordinal) == true =>
                $"wayPoint did not file: it can't compare the {Field(step.Label[1..])}, {step.Shown} in the link and {step.Sent} in the plan.",
            FilingAt.TextDiffers => $"wayPoint did not file: the link has {Field(step.Label!)} {step.Shown}, the plan {step.Sent}.",
            FilingAt.Unread when step.NotShown => $"wayPoint did not file: {network} doesn't show you now.",
            FilingAt.Unread => $"wayPoint did not file: {network}'s data was not read.",
            FilingAt.Differs => $"wayPoint did not file: the form shows {step.Label} {step.Shown}, not {step.Sent}.",
            FilingAt.Missing => $"wayPoint did not file: it can't find the {step.Label} on the page.",
            FilingAt.PageError => "wayPoint did not file: the page shows an error.",
            FilingAt.NoButton => $"wayPoint did not file: it can't find the {FilingPress} button.",
            FilingAt.ButtonOff => $"wayPoint did not file: the {FilingPress} button can't be pressed.",
            FilingAt.PageChanged => "wayPoint did not file: the page is not the form it knows.",
            FilingAt.NoAnswer => $"wayPoint did not file: {FilingSite} didn't answer.",
            FilingAt.NoLongerFits => "wayPoint did not file: the flight or its plan changed.",
            FilingAt.Moved => "wayPoint did not file: the aircraft moved, or wayPoint lost sight of it.",
            FilingAt.Limited when FilingUntil is not null => $"{step.Shown} Then wayPoint files by itself.",
            FilingAt.Limited => $"wayPoint did not file. {step.Shown} File it yourself now, or on the form after that time.",
            FilingAt.Closed => $"wayPoint did not file: {FilingSite}'s page was closed.",
            FilingAt.NoRuntime => $"{Core.Words.NoWindow} {FileYourself}",
            _ => usual,
        };
        if (FilingOpenWords != FormWords) return said;
        return $"{said} " + step.At switch
        {
            // Another filing could replace the one that is there.
            FilingAt.OtherFiling => "To replace it with this flight's plan, file on the form.",
            FilingAt.ChecksDiffer when step.Label is null => "If it is the right plan, file it on the form.",
            FilingAt.ChecksDiffer or FilingAt.TextDiffers or FilingAt.Differs => OnceCorrect(Field(step.Label!.TrimStart('?'))),
            FilingAt.Missing or FilingAt.PageChanged or FilingAt.PageError => "Look over the form, then file it there.",
            // The plan may stand on the network already.
            FilingAt.NoLongerFits => $"Look on {FilingSite} first. File your plan on the form only if none is there.",
            _ => "File it on the form.",
        };
    }
}
