using WayPoint.Core.Booking;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <summary>What the flow knows of a booking made in wayPoint's own window: the step and its words.</summary>
public sealed partial class PlanFlow
{
    /// <summary>Where the booking stands; null when there is nothing to say. Held in memory only.</summary>
    public BookingStep? Booking { get; set; }

    /// <summary>The switch "Book for me" is on.</summary>
    public bool BooksInWindow { get; set; }

    /// <summary>The one press of this flight is used.</summary>
    public bool BookPressed { get; set; }

    /// <summary>A press was used before the newest one, or is about to be tried again.</summary>
    public bool PressedBefore { get; set; }

    /// <summary>The booking's number was seen.</summary>
    public bool BookedAlready { get; set; }

    public PlanEffects BookingSaid(BookingAt at, DateTimeOffset now)
    {
        List<PlanEvent> events = [];
        Add(events, now, EventKind.BookingStep, new { at = now, step = System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(at.ToString()) });
        return new(events);
    }

    /// <summary>The booking ask stays for the plan's reads; only the jumpseat closes with the booking.</summary>
    public PlanEffects BookedAtAirline(DateTimeOffset now)
    {
        List<PlanEvent> events = [];
        if (IsOpen(AskId.Jumpseat)) Close(events, AskId.Jumpseat, "seen", $"Your flight from {_start.From} is booked.", now);
        return new(events);
    }

    /// <summary>working, stopped or booked; null when the window has nothing to say.</summary>
    private string? BookingWindowState => Booking is not { } step ? null
        : step.At is BookingAt.Booked or BookingAt.NoPlanYet ? "booked" : step.Works ? "working" : "stopped";

    /// <summary>The press is used and no number seen. Only a first press that was not clicked is known to have booked nothing.</summary>
    private bool PressMayHaveBooked => BookPressed && !BookedAlready && !(Booking is { At: BookingAt.NotPressed or BookingAt.OtherAirline } && !PressedBefore);

    /// <summary>A booking was seen, or one may exist: a second one must not be invited.</summary>
    private bool MayBeBooked => BookingWindowState is not null && Booking is { } step
        && (BookedAlready || step.At is BookingAt.Booked or BookingAt.NoPlanYet or BookingAt.Pressed or BookingAt.CantTell or BookingAt.AlreadyBooked
            || PressMayHaveBooked);

    /// <summary>A stop the pilot may answer with "Try again".</summary>
    private bool MayRetry => BooksInWindow && !BookedAlready && Booking is { Works: false, Waits: false, At: not BookingAt.Yours } step
        && step.At is not (BookingAt.NoRuntime or BookingAt.NoPlanYet or BookingAt.Limited);

    private const string BookWords = "Book it for me", AirlineWords = "Choose the airline", FlightWords = "Choose the flight", AircraftWords = "Choose the aircraft";
    private string BookingSignInWords => $"Sign in to {_site.Name}";
    private string BookThereWords => $"Book it in {_site.Name}";
    private string BookingLookWords => $"Look at {_site.Name}";
    private string BookingAgainWords => $"Open {_site.Name} again";
    /// <summary>What the airline's form calls the button that books, and the network of this flight.</summary>
    private string BookButton => _site.Books?.Button ?? "its button";
    private string NetworkWord => _site.NetworkWord(_online ? _names.Network : null);

    /// <summary>No window yet, after a restart or with the switch turned on since Start: with the press unused, it presses.</summary>
    private bool BookingIdle => Booking is null && BooksInWindow && !BookPressed;

    /// <summary>Booked, and the plan did not come by itself, or can't: its planner is switched off.</summary>
    private bool BookedNoPlan => Booking is { At: BookingAt.NoPlanYet } || (PlannerOff && Booking is { At: BookingAt.Booked });

    /// <summary>The pilot said it is booked, and the plan wasn't there: that is said over where the window stands.</summary>
    private bool BookedNotThere => NotThere && Booking is { At: BookingAt.Yours or BookingAt.Closed or BookingAt.NoRuntime };

    /// <summary>
    /// The one filled button, by what it does; null while wayPoint works, and where "Try again" or reading the plan is the
    /// thing to do. With the press used it only ever looks: nothing invites a second booking.
    /// </summary>
    private string? BookingOpenWords => Booking is not { } step ? BookingIdle ? BookWords : null
        : step.Works || BookedNotThere ? null
        : step.At switch
        {
            BookingAt.NoRuntime or BookingAt.NoPlanYet => null,
            BookingAt.NotPressed when step.NoPart && !PressMayHaveBooked => FormWords,
            BookingAt.NotPressed or BookingAt.NotRecorded when MayRetry => null,
            BookingAt.SignedOut => BookingSignInWords,
            BookingAt.RobotCheck => CheckWords,
            BookingAt.ChooseAirline => AirlineWords,
            BookingAt.Yours => BookThereWords,
            BookingAt.Closed or BookingAt.Limited => BookingAgainWords,
            BookingAt.NoFlight or BookingAt.SeveralFlights or BookingAt.ListUnread => FlightWords,
            _ when PressMayHaveBooked => BookingLookWords,
            BookingAt.NoAircraft or BookingAt.SeveralAircraft => AircraftWords,
            BookingAt.NoTimeZone or BookingAt.DayUnclear or BookingAt.Differs or BookingAt.Missing or BookingAt.NotReady or BookingAt.NoButton => FormWords,
            _ => BookingLookWords,
        };

    /// <summary>The one value that stopped it, both sides. Not while a booking may exist: then the pilot only looks.</summary>
    private AskDifference? BookingFormDifference => PressMayHaveBooked || Booking is not { At: BookingAt.Differs } step ? null : new(
        $"wayPoint did not book: {step.Label} is not the same.", $"Check the form, correct it and press {BookButton} there.",
        new("This flight", step.Flight), new($"The {_site.Name} form", step.Shown));

    /// <summary>The booking speaks first: with a window state its ask is the current one.</summary>
    private bool BookingSpeaks => IsOpen(AskId.MakePlan) && BookingWindowState is not null;

    private (string Title, string Line) BookingWords(bool open, string title, string line)
    {
        if (Booking is not { } step)
            return (title, open && BookingIdle
                ? $"Press {BookWords}: wayPoint fills in {_site.Name}'s form and presses {BookButton} once."
                : line);
        if (open && BookedNotThere) return (title, line);
        if (open && (step.At is BookingAt.Booked or BookingAt.NoPlanYet || BookedAlready)) 
            title = (step.At == BookingAt.Booked ? step.Flight : null) is { } route ? $"Booked {route}" : _start.To is null ? $"Booked in {_site.Name}" : $"Booked {_start.From} to {_start.To} in {_site.Name}";
        else if (open && step.Works) title = "Booking your flight";
        else if (open && !BooksInWindow) title = $"Book your flight in {_site.Name}";
        var open_ = $" Press {FlightWords} and open the one you want; wayPoint goes on from its form.";
        // With the press used nothing names another one: the pilot is sent to look.
        var whether = $" Press {BookingLookWords} to see whether the booking was made.";
        var used = PressMayHaveBooked;
        var choose = used ? whether : $" Press {AircraftWords}, then {BookButton} there.";
        var set = used ? whether : $" Press {FormWords}, set it, then press {BookButton} there.";
        var correct = used ? whether : $" Press {FormWords}, correct it, then press {BookButton} there.";
        var look = used ? whether : $" Press {FormWords} and book there.";
        var again = MayRetry ? "Press Try again: wayPoint looks for a booking first." : $"Press {BookingLookWords} to see it there.";
        var flight = $"{_start.From} to {_start.To}";
        line = step.At switch
        {
            BookingAt.Yours => $"Press {BookThereWords}. Pick your flight, set network {NetworkWord}{(PlannerOff ? "" : $" and {_planner.Planner} on")}, then press {BookButton} there. "
                + (PlannerOff ? $"Then press I've booked it to go on. {NoPlanRead}" : "wayPoint reads the plan after that."),
            BookingAt.Booked or BookingAt.NoPlanYet when PlannerOff => $"Booked. {NoPlanRead} Press I've booked it to go on.",
            BookingAt.Opening => Working("opening the route list"),
            BookingAt.Finding => Working("finding the flight"),
            BookingAt.FormOpening => Working("opening the form"),
            BookingAt.Aircraft => Working("choosing the aircraft"),
            BookingAt.Setting => Working("setting network and time"),
            BookingAt.Checking => Working("checking the form"),
            BookingAt.Pressed => $"wayPoint pressed {BookButton} and waits for {_site.Name}. Nothing to press.",
            BookingAt.Booked => "Booked. wayPoint picks up the plan. Nothing to press.",
            BookingAt.NoPlanYet => $"Booked, but the plan is not in {_planner.Planner} yet. Press I've booked it in a moment.",
            BookingAt.SignedOut => $"You are not signed in to {_site.Name}. Press {BookingSignInWords}: wayPoint goes on by itself after that.",
            BookingAt.ChooseAirline => $"{_site.Name} asks which airline. Press {AirlineWords}: wayPoint goes on by itself after that.",
            BookingAt.RobotCheck => $"{_site.Name} asks for a security check. Press {CheckWords}: wayPoint goes on by itself after that.",
            BookingAt.BookingOpen => $"{_site.Name} already has a booking open, and wayPoint never changes or cancels one. Press {BookingLookWords} to see it.",
            BookingAt.AlreadyBooked => $"{_site.Name} has a booking open, so wayPoint did not book again. Press {BookingLookWords} to see it.",
            BookingAt.Elsewhere => $"{_site.Name} has you at {step.Shown}. Press {BookingLookWords}, jumpseat there, then press Try again.",
            BookingAt.NoFlight => $"{_site.Name} lists no flight {flight}.{open_}",
            BookingAt.SeveralFlights => $"{_site.Name} lists more than one flight {flight}.{open_}",
            BookingAt.ListUnread => $"wayPoint can't read the flight list.{open_}",
            BookingAt.NoAircraft => $"{_site.Name} offers no aircraft {step.Flight}.{choose}",
            BookingAt.SeveralAircraft => $"{_site.Name} offers more than one {step.Flight}.{choose}",
            BookingAt.NoTimeZone => $"wayPoint can't tell the time zone of {_site.Name}'s departure time.{set}",
            BookingAt.DayUnclear => $"wayPoint can't tell which day of {_site.Name}'s departure time it is.{set}",
            BookingAt.Differs => $"{step.Label} is {Or(step.Shown)} on {_site.Name}'s page, and the flight has {Or(step.Flight)}.{correct}",
            BookingAt.Missing => $"wayPoint can't find {step.Label} on {_site.Name}'s form.{look}",
            BookingAt.NotReady => $"{_site.Name} does not say Ready to dispatch.{look}",
            BookingAt.NoButton => $"wayPoint can't find {BookButton}.{look}",
            BookingAt.Refused => $"{_site.Name} says: {Ended(step.Shown)} Press {BookingLookWords} to see it there.",
            BookingAt.PageChanged => $"wayPoint doesn't know the page {_site.Name} shows." + (used ? whether : $" Press {BookingLookWords} and book there."),
            BookingAt.NoAnswer => $"{_site.Name} has not answered in time. Press {BookingLookWords} to see why.",
            BookingAt.Closed => $"{_site.Name}'s page is closed. Press {BookingAgainWords} to go on" + (BooksInWindow ? "." : ", or I've booked it if the booking is made."),
            BookingAt.NoRuntime when step.NoPart => $"wayPoint can't book in {_site.Name} now, so your airline's site is in your browser. Press {BookButton} there, then come back and press I've booked it.",
            BookingAt.NoRuntime => $"wayPoint's own browser can't run on this PC, so your airline's site is in your browser. Press {BookButton} there, then come back and press I've booked it.",
            BookingAt.Limited => $"{step.Shown} Press {BookingAgainWords} then, or book in your browser and press I've booked it.",
            BookingAt.NotRecorded => $"wayPoint can't save right now, so it did not press. {again}",
            BookingAt.Moved => $"An engine ran or the aircraft moved, so wayPoint does not book it. Press {BookingLookWords} to see it there.",
            BookingAt.NotPressed when step.NoPart => $"wayPoint could not press {BookButton}." + (used ? whether : $" Press {FormWords} and press it there{(MayRetry ? ", or press Try again" : "")}."),
            BookingAt.NotPressed => $"The page changed, so wayPoint did not press. {again}",
            BookingAt.OtherAirline => $"{_site.Name} is open at another airline than the one you picked this flight from, so wayPoint did not press."
                + (used ? whether : $" Press {BookingLookWords}, change the airline there, then press Try again."),
            BookingAt.CantTell => $"Can't tell if the booking was made. Press {BookingLookWords} to see.",
            _ => line,
        };
        if (BookPressed && !step.Works && step.At is not (BookingAt.CantTell or BookingAt.NoPlanYet or BookingAt.AlreadyBooked)
            && !(MayRetry && (BookingOpenWords is null || step.At == BookingAt.OtherAirline)))
            line += " wayPoint's one press for this flight is used.";
        return (title, line);

        static string Working(string what) => $"wayPoint is booking: {what}. Nothing to press.";
        static string Ended(string? said) => said is [.., '.' or '!' or '?'] ? said : said + ".";
        static string Or(string? value) => string.IsNullOrEmpty(value) ? "empty" : value;
    }
}
