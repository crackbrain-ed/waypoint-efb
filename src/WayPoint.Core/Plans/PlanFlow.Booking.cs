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

    /// <summary>An open press stands: it was allowed, and is neither known not made nor answered by a booking number. Also when nobody can tell whether one does.</summary>
    public bool BookPressed { get; set; }

    /// <summary>The open press is an earlier flight's.</summary>
    public BookingPress? EarlierPress { get; set; }

    /// <summary>The note of earlier presses can't be used, so wayPoint does not press.</summary>
    public PressNote PressNote { get; set; }

    /// <summary>The time of the flight's own open press.</summary>
    public DateTimeOffset? OwnPress { get; set; }

    /// <summary>"I've booked it" was pressed, also in an earlier run, and "Book it for me" not since.</summary>
    public bool PilotBooked { get; set; }

    /// <summary>The pilot went on while nobody could see whether a booking is open. Until a look shows none, every job only looks.</summary>
    public bool BookingUnseen { get; set; }

    /// <summary>The open booking this flight was started with; null on any other flight.</summary>
    public BookedFlight? FoundBooking { get; init; }

    private const string OpenBookingWords = "Open the booking";
    private string MakeOnPage => AirlineOut ? "Make the plan on the booking's page in your browser, then press I've booked it."
        : $"Make the plan on the booking's page: press {OpenBookingWords}. wayPoint reads it when you come back.";

    /// <summary>The window's job only looks, so a step that waits is not of the job that pressed.</summary>
    public bool BookingLooks { get; set; }

    /// <summary>The airline is switched off, or its plugin has no part to book with: wayPoint has no window there to look in.</summary>
    public bool AirlineOut { get; set; }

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

    /// <summary>An open press may have booked, whatever the step says.</summary>
    private bool PressMayHaveBooked => BookPressed && !BookedAlready;

    /// <summary>The same until the booking page is there: the words are of a look, and nothing is offered that books.</summary>
    private bool OnlyLooked => PressMayHaveBooked && Booking is not { At: BookingAt.Booked or BookingAt.NoPlanYet };

    /// <summary>A look that is over, with an answer the pilot can check on the page.</summary>
    public static bool EndsLook(BookingStep step) => step is { At: BookingAt.CantTell, Looked: true }
        or { At: BookingAt.Refused or BookingAt.ListUnread or BookingAt.PageChanged or BookingAt.NoAnswer or BookingAt.OtherAirline };

    /// <summary>
    /// "No booking there" may be said: a look has ended, waits for the pilot, or can't be made. Not while a job works, not at the sign of a
    /// booking, and not before a look that can be made.
    /// </summary>
    public bool MayEndPress => OnlyLooked && Booking is { Works: false } step && (step.Waits ? BookingLooks && (PressNote == PressNote.CantRead || (OwnPress ?? EarlierPress?.At) is not null)
        : NoteStops(step) ? PressNote == PressNote.CantRead
        : EndsLook(step) || (NoWindow(step) && step.At != BookingAt.AlreadyBooked));

    private bool NoWindow(BookingStep step) => step.InBrowser || AirlineOut;

    /// <summary>What an open press is about, for the page.</summary>
    private OpenPressView? OpenPressShown => !OnlyLooked ? null
        : new(OwnPress is not null ? "flight" : EarlierPress is not null ? "earlier" : "note", BookButton, OwnPress ?? EarlierPress?.At, MayEndPress);

    /// <summary>A booking was seen, or one may exist: a second one must not be invited.</summary>
    private bool MayBeBooked => PressMayHaveBooked || SaidBooked || (Booking is { } step
        && (BookedAlready || step.At is BookingAt.Booked or BookingAt.NoPlanYet or BookingAt.Pressed or BookingAt.CantTell or BookingAt.AlreadyBooked));

    /// <summary>The pilot's "I've booked it" is all there is to go by: every job only looks, and the words are of that.</summary>
    private bool SaidBooked => PilotBooked && !PressMayHaveBooked && !BookedAlready && _site.Books is not null
        && Booking is not { At: BookingAt.Booked or BookingAt.NoPlanYet };

    /// <summary>That look has ended and shows no booking: "Book it for me" is offered again.</summary>
    private bool SaidButNone => SaidBooked && BooksInWindow && Booking is { At: BookingAt.CantTell, Looked: true };

    /// <summary>A stop the pilot may answer with "Try again". After "I've booked it" only where a look says nothing more until it is made anew.</summary>
    private bool MayRetry => BooksInWindow && !BookedAlready && !BookedByPilot && (!SaidBooked || Booking is { At: BookingAt.AlreadyBooked or BookingAt.OtherAirline }) && Booking is { Works: false, Waits: false, At: not BookingAt.Yours, InBrowser: false } step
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

    /// <summary>
    /// The pilot said it is booked, and no job of wayPoint's is at it: that the plan is read, or wasn't there, is said over where the window
    /// stands, and nothing tells how to book. An open press keeps its own words.
    /// </summary>
    private bool BookedByPilot => PilotBooked && (NotThere || (_read == "checking" && !PlannerOff))
        && (Booking is null || (!PressMayHaveBooked && Booking is { At: BookingAt.Yours or BookingAt.Closed or BookingAt.NoRuntime or BookingAt.Limited }));

    /// <summary>The plan was read without that word and wasn't there: said over where the window of the pilot's own booking stands.</summary>
    private bool BookedNotThere => NotThere && Booking is { At: BookingAt.Yours or BookingAt.Closed or BookingAt.NoRuntime };

    /// <summary>
    /// The one filled button, by what it does; null while wayPoint works, and where "Try again" or reading the plan is the
    /// thing to do. With the press used it only ever looks: nothing invites a second booking.
    /// </summary>
    private string? BookingOpenWords => FoundBooking is not null ? AirlineOut ? null : OpenBookingWords : BookedByPilot ? null : SaidBooked ? SaidOpenWords : Booking is not { } step ? BookingIdle ? BookWords : null
        : step.Works || BookedNotThere ? null
        : OnlyLooked ? LookOpenWords(step)
        : step.At switch
        {
            BookingAt.NoRuntime or BookingAt.NoPlanYet => null,
            BookingAt.NotPressed when step.NoPart => FormWords,
            BookingAt.NotPressed or BookingAt.NotRecorded or BookingAt.CantTell when MayRetry => null,
            BookingAt.SignedOut => BookingSignInWords,
            BookingAt.RobotCheck => CheckWords,
            BookingAt.ChooseAirline => AirlineWords,
            BookingAt.Yours => BookThereWords,
            BookingAt.Closed or BookingAt.Limited => BookingAgainWords,
            BookingAt.NoFlight or BookingAt.SeveralFlights or BookingAt.ListUnread => FlightWords,
            BookingAt.NoAircraft or BookingAt.SeveralAircraft => AircraftWords,
            BookingAt.NoTimeZone or BookingAt.DayUnclear or BookingAt.Differs or BookingAt.Missing or BookingAt.NotReady or BookingAt.NoButton => FormWords,
            _ => BookingLookWords,
        };

    /// <summary>After "I've booked it" the airline's page is opened to look, and to book only when that look found nothing.</summary>
    private string? SaidOpenWords => SaidButNone ? BookWords : Booking is not { } step ? AirlineOut ? null : BookingLookWords
        : step.Works || step.At == BookingAt.NoRuntime || NoWindow(step) ? null : LookOpenWords(step);

    /// <summary>The same with an open press: the pilot's part in a look, "Try again" where the line names it, or the airline's page.</summary>
    private string? LookOpenWords(BookingStep step) => NoteStops(step) && PressNote == PressNote.CantRead ? BookingLookWords
        : NoteStops(step) ? MayRetry ? null : BookingLookWords : step.At switch
    {
        BookingAt.SignedOut => BookingSignInWords,
        BookingAt.RobotCheck => CheckWords,
        BookingAt.ChooseAirline => AirlineWords,
        BookingAt.Refused or BookingAt.ListUnread or BookingAt.PageChanged or BookingAt.NoAnswer or BookingAt.AlreadyBooked => BookingLookWords,
        _ => MayRetry ? null : BookingLookWords,
    };

    /// <summary>The one value that stopped it, both sides. Not while a booking may exist: then the pilot only looks.</summary>
    private AskDifference? BookingFormDifference => PressMayHaveBooked || Booking is not { At: BookingAt.Differs } step ? null : new(
        $"wayPoint did not book: {step.Label} is not the same.", $"Check the form, correct it and press {BookButton} there.",
        new("This flight", step.Flight), new($"The {_site.Name} form", step.Shown));

    /// <summary>The booking speaks first: with a window state its ask is the current one.</summary>
    private bool BookingSpeaks => IsOpen(AskId.MakePlan) && BookingWindowState is not null;

    private (string Title, string Line) BookingWords(bool open, string title, string line)
    {
        if (open && FoundBooking is not null)
            return _read == "checking" || NotThere ? (title, line) : PlannerOff ? ("Your booking is there", $"{NoPlanRead} Press I've booked it to go on.") : ("The plan of your booking", MakeOnPage);
        if (open && BookedByPilot) return (title, line);
        if (open && SaidBooked) return SaidWords();
        if (Booking is not { } step)
            return (title, open && BookingIdle
                ? $"Press {BookWords}: wayPoint fills in {_site.Name}'s form and presses {BookButton} once."
                : line);
        if (open && BookedNotThere) return (title, line);
        if (open && OnlyLooked) return LookWords(step);
        if (open && (step.At is BookingAt.Booked or BookingAt.NoPlanYet || BookedAlready)) 
            title = (step.At == BookingAt.Booked ? step.Flight : null) is { } route ? $"Booked {route}" : _start.To is null ? $"Booked in {_site.Name}" : $"Booked {_start.From} to {_start.To} in {_site.Name}";
        else if (open && step.Works) title = "Booking your flight";
        else if (open && !BooksInWindow) title = $"Book your flight in {_site.Name}";
        var open_ = $" Press {FlightWords} and open the one you want; wayPoint goes on from its form.";
        var choose = $" Press {AircraftWords}, then {BookButton} there.";
        var set = $" Press {FormWords}, set it, then press {BookButton} there.";
        var correct = $" Press {FormWords}, correct it, then press {BookButton} there.";
        var look = $" Press {FormWords} and book there.";
        var again = MayRetry ? "Press Try again: wayPoint looks for a booking first." : $"Press {BookingLookWords} to see it there.";
        var flight = $"{_start.From} to {_start.To}";
        line = step.At switch
        {
            BookingAt.Yours => $"Press {BookThereWords}. Pick your flight, set network {NetworkWord}{(PlannerOff ? "" : $" and {_planner.Planner} on")}, then press {BookButton} there. "
                + (PlannerOff ? $"Then press I've booked it to go on. {NoPlanRead}" : "wayPoint reads the plan after that. Booked already? Then press I've booked it."),
            BookingAt.Booked or BookingAt.NoPlanYet when PlannerOff => $"Booked. {NoPlanRead} Press I've booked it to go on.",
            BookingAt.Opening => Working("opening the route list"),
            BookingAt.Finding => Working("finding the flight"),
            BookingAt.FormOpening => Working("opening the form"),
            BookingAt.Aircraft => Working("choosing the aircraft"),
            BookingAt.Setting => Working("setting network and time"),
            BookingAt.Checking => Working("checking the form"),
            BookingAt.Pressed => BookPressedWords,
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
            BookingAt.PageChanged => $"wayPoint doesn't know the page {_site.Name} shows. Press {BookingLookWords} and book there.",
            BookingAt.NoAnswer => $"{_site.Name} has not answered in time. Press {BookingLookWords} to see why.",
            BookingAt.Closed => $"{_site.Name}'s page is closed. Press {BookingAgainWords} to go on" + (BooksInWindow ? "." : ", or I've booked it if the booking is made."),
            BookingAt.NoRuntime when step.NoPart => $"wayPoint can't book in {_site.Name} now, so your airline's site is in your browser. Press {BookButton} there, then come back and press I've booked it.",
            BookingAt.NoRuntime => $"wayPoint's own browser can't run on this PC, so your airline's site is in your browser. Press {BookButton} there, then come back and press I've booked it.",
            BookingAt.Limited => $"{step.Shown} Press {BookingAgainWords} then, or book in your browser and press I've booked it.",
            BookingAt.NotRecorded => $"wayPoint can't save right now, so it did not press. {again}",
            BookingAt.Moved => $"An engine ran or the aircraft moved, so wayPoint does not book it. Press {BookingLookWords} to see it there.",
            BookingAt.NotPressed when step.NoPart => $"wayPoint could not press {BookButton}. Press {FormWords} and press it there{(MayRetry ? ", or press Try again" : "")}.",
            BookingAt.NotPressed => $"The page changed, so wayPoint did not press. {again}",
            BookingAt.OtherAirline => $"{_site.Name} is open at another airline than the one you picked this flight from, so wayPoint did not press."
                + $" Press {BookingLookWords}, change the airline there, then press Try again.",
            BookingAt.CantTell => CantTellWords(step),
            _ => line,
        };
        return (title, line);

        static string Working(string what) => $"wayPoint is booking: {what}. Nothing to press.";
        static string Or(string? value) => string.IsNullOrEmpty(value) ? "empty" : value;
    }

    /// <summary>"I've booked it" stands, and no words of the plan's read do: after a restart, or once the pilot had wayPoint look.</summary>
    private (string Title, string Line) SaidWords()
    {
        if (Booking is { } step)
        {
            if (step.Works || step.Waits || step.At is BookingAt.AlreadyBooked or BookingAt.ListUnread or BookingAt.PageChanged or BookingAt.NoAnswer or BookingAt.OtherAirline)
                return LookWords(step);
            if (step.At == BookingAt.Limited) return Check($"{step.Shown} Press {BookingLookWords} then: wayPoint only looks for the booking.");
            if (SaidButNone) return Check($"{_site.Name} shows no booking. Press {BookWords}: wayPoint looks once more, then fills in the form and presses {BookButton} once.");
            if (step.Looked) return Check($"{_site.Name} shows no booking yet. Check its airline, then press {BookingLookWords} in a few minutes: wayPoint only looks.");
        }
        if (BookingUnseen) return Check(AirlineOut || Booking is { InBrowser: true } or { At: BookingAt.NoRuntime } ? $"wayPoint can't see whether you have a booking. Look in {_site.Name} in your browser, then press I've booked it."
            : $"wayPoint can't see whether you have a booking. Press {BookingLookWords}: wayPoint only looks.");
        return Check(AirlineOut || Booking is { InBrowser: true } or { At: BookingAt.NoRuntime } ? "You pressed I've booked it. Press it again to go on."
            : $"You pressed I've booked it. Press {BookingLookWords}: wayPoint only looks for the booking.");

        (string, string) Check(string line) => ($"Check your booking in {_site.Name}", line);
    }

    private static string Ended(string? said) => said is [.., '.' or '!' or '?'] ? said : said + ".";

    private string BookPressedWords => $"wayPoint pressed {BookButton} and waits for {_site.Name}. Nothing to press. If no booking shows within a minute, wayPoint says so here.";

    /// <summary>The note is what holds the booking back, whatever a look that is over said. The pilot's part in a look, and the sign of a booking, come first.</summary>
    private bool NoteStops(BookingStep step) => PressNote != PressNote.Read && step is { Works: false, Waits: false, At: not BookingAt.AlreadyBooked };

    private string NoteWords(BookingStep step)
    {
        var browser = NoWindow(step) ? $"Look in {_site.Name} in your browser." : null;
        return PressNote == PressNote.CantOpen
            ? $"wayPoint can't open its note of earlier presses right now, so it does not press. {browser ?? $"Press {(MayRetry ? "Try again" : BookingLookWords)}."}"
            : $"wayPoint can't read its note of earlier presses, so it does not press. {browser ?? $"Look in {_site.Name}."} Press {NoneWords} only if it shows no booking.";
    }

    /// <summary>The earlier flight's press by its route and time, short enough for a phone.</summary>
    private string EarlierWords(BookingPress press, BookingStep step)
    {
        var (route, at) = (press.RouteKnown ? $"{press.From} to {press.To}" : null, press.At.UtcDateTime.ToString("d MMM 'at' HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        return step.Looked
            ? $"Not in {_site.Name} yet: {route ?? "a booking"}, {at} UTC. Check its airline, then press {(MayRetry ? "Try again" : BookingLookWords)}: wayPoint only looks. {IfNoneComes}"
            : $"wayPoint may have booked {route ?? "a flight"} on {at} UTC. {(NoWindow(step) ? InBrowserWords : OnlyLooks)}";
    }

    private const string NoneWords = "No booking there", IfNoneComes = $"Press {NoneWords} only if none comes.";
    private string InBrowserWords => $"Look in {_site.Name} in your browser. Press {NoneWords} only if it shows none.";

    /// <summary>What the look is asked for with, by the button that is offered.</summary>
    private string OnlyLooks => $"Press {(MayRetry ? "Try again" : BookingLookWords)}: wayPoint only looks for the booking.";

    private string CantTellWords(BookingStep step) =>
        EarlierPress is { } earlier ? EarlierWords(earlier, step)
        : step.Looked ? $"{_site.Name} shows no booking yet. Check its airline, "
            + $"then press {(MayRetry ? "Try again" : BookingLookWords)} in a few minutes: wayPoint only looks. {IfNoneComes}"
        : $"wayPoint pressed {BookButton} once and can't tell if it was booked. "
            + (NoWindow(step) ? InBrowserWords : OnlyLooks);

    /// <summary>
    /// The words with an open press. The booking may exist, so none of them names the airline's button as something to press, and each
    /// names only a button that is there.
    /// </summary>
    private (string Title, string Line) LookWords(BookingStep step)
    {
        const string After = "wayPoint looks for the booking after that.";
        // Said only where a press stands that this ends.
        var none = OnlyLooked ? $" Press {NoneWords} only if it shows none." : "";
        // The form is still being pressed, or the airline's answer waited for: the job that books has this.
        if (step.At is BookingAt.FormOpening or BookingAt.Aircraft or BookingAt.Setting or BookingAt.Checking)
            return ("Booking your flight", "wayPoint is booking: checking the form. Nothing to press.");
        if (step.At == BookingAt.Pressed) return ("Booking your flight", BookPressedWords);
        if (NoteStops(step)) return ($"Check your booking in {_site.Name}", NoteWords(step));
        return (step.Works || step.Waits ? "Looking for your booking" : $"Check your booking in {_site.Name}", step.At switch
        {
            BookingAt.Opening or BookingAt.Finding => $"wayPoint looks for the booking in {_site.Name}. Nothing to press.",
            BookingAt.SignedOut => $"You are not signed in to {_site.Name}. Press {BookingSignInWords}: {After}",
            BookingAt.ChooseAirline => $"{_site.Name} asks which airline. Press {AirlineWords}: {After}",
            BookingAt.RobotCheck => $"{_site.Name} asks for a security check. Press {CheckWords}: {After}",
            BookingAt.AlreadyBooked => $"{_site.Name} has a booking open, so wayPoint did not book again. Press {BookingLookWords} to see it.",
            BookingAt.Refused => $"{_site.Name} says: {Ended(step.Shown)} wayPoint pressed {BookButton} once and does not press again. Press {BookingLookWords} to see it there. Press {NoneWords} only if {_site.Name} shows no booking.",
            BookingAt.ListUnread => $"wayPoint can't read the flight list, so it can't tell if the booking is there. Press {BookingLookWords} to see.{none}",
            BookingAt.PageChanged => $"wayPoint doesn't know the page {_site.Name} shows, so it can't tell if the booking is there. Press {BookingLookWords} to see.{none}",
            BookingAt.NoAnswer => $"{_site.Name} has not answered in time. Press {BookingLookWords} to see why.{(OnlyLooked && EarlierPress is null ? " wayPoint's one press for this flight is used." : "")}",
            BookingAt.OtherAirline => $"{_site.Name} was switched to another airline, so wayPoint can't look for the booking. Switch back there, then press {(MayRetry ? "Try again" : BookingLookWords)}.",
            _ => CantTellWords(step),
        });
    }
}
