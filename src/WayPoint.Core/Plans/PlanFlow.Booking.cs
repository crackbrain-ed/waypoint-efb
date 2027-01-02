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

    /// <summary>A return to wayPoint looks for the booking, or is at it.</summary>
    public BackView? Back { get; set; }

    /// <summary>What a read of the plan said comes before how to book.</summary>
    private bool SaysHow => Back is { Looks: false, ByHand: true } && !NotThere && _read != "checking";

    /// <summary>The open booking this flight was started with; null on any other flight.</summary>
    public BookedFlight? FoundBooking { get; init; }

    private const string OpenBookingWords = "Open the booking";
    /// <summary>The pilot's own word takes it on, by the button that stands beside the sentence.</summary>
    private const string OnceSaid = "once you say it is booked", OnceMade = "once you say it is generated";
    private string SaidOn => $"wayPoint {(PlannerOff ? "goes on" : "reads the plan")} {OnceSaid}.";
    private string MakeOnPage => AirlineOut ? $"Generate the plan on the booking's page in your browser. wayPoint reads it {OnceSaid}."
        : "Generate the plan on the booking's page. wayPoint reads it when you come back.";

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
        _readSinceBooked = false;
        if (IsOpen(AskId.Jumpseat)) Close(events, AskId.Jumpseat, "seen", $"Your flight from {_start.From} is booked.", now);
        return new(events);
    }

    private bool _booksAgain;
    /// <summary>The flight is booked once more: its ask is open again, and the plan that is there does not close it.</summary>
    public bool BooksAgain
    {
        set
        {
            if ((_booksAgain = value) && _asks[AskId.MakePlan] is { Done: true, Close: "seen" } ask) (ask.Done, ask.ClosedAt, ask.Fact) = (false, null, null);
        }
    }

    /// <summary>That is over, with a booking or without: the plan that is there closes the ask.</summary>
    public PlanEffects BookedAgain(DateTimeOffset now)
    {
        List<PlanEvent> events = [];
        Advance(now, events);
        return new(events);
    }

    /// <summary>working, stopped or booked; null when the window has nothing to say.</summary>
    private string? BookingWindowState => Back is { Looks: true } ? "working" : Booking is not { } step ? null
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
    private bool MayRetry => BooksInWindow && Back is not { Looks: true } && !BookedAlready && !BookedByPilot && (!SaidBooked || Booking is { At: BookingAt.AlreadyBooked or BookingAt.OtherAirline }) && Booking is { Works: false, Waits: false, At: not BookingAt.Yours, InBrowser: false } step
        && step.At is not (BookingAt.NoRuntime or BookingAt.NoPlanYet or BookingAt.Limited);

    /// <summary>A look for the booking waits for a site with a fault, and goes on by itself then.</summary>
    private DateTimeOffset? LooksAgainAt => Booking is { At: BookingAt.CantTell } step ? step.Again : null;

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
    private string? BookingOpenWords => Back is { Looks: true } ? null : SaysHow ? $"Open {_site.Name}" : FoundBooking is not null ? AirlineOut ? null : OpenBookingWords : BookedByPilot ? null : SaidBooked ? SaidOpenWords : Booking is not { } step ? BookingIdle ? BookWords : null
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
            BookingAt.NoticesFirst => Core.Words.OpenNotices,
            BookingAt.Yours => BookThereWords,
            BookingAt.Limited when step.Again is not null => "Check again",
            BookingAt.Closed or BookingAt.Limited => BookingAgainWords,
            BookingAt.NoFlight or BookingAt.SeveralFlights or BookingAt.ListUnread => FlightWords,
            BookingAt.NoAircraft or BookingAt.SeveralAircraft => AircraftWords,
            BookingAt.NoTimeZone or BookingAt.DayUnclear or BookingAt.Differs or BookingAt.Missing or BookingAt.NotReady or BookingAt.NoButton => FormWords,
            _ => BookingLookWords,
        };

    /// <summary>After "I've booked it" the airline's page is opened to look, and to book only when that look found nothing.</summary>
    private string? SaidOpenWords => SaidButNone ? BookWords : Booking is not { } step ? AirlineOut ? null : BookingLookWords
        : step.Works || step.At == BookingAt.NoRuntime || NoWindow(step) ? null : LookOpenWords(step);

    /// <summary>The same with an open press: the pilot's part in a look, or the airline's page where "Try again" isn't offered or that page has something to see.</summary>
    private string? LookOpenWords(BookingStep step) => NoteStops(step) && PressNote == PressNote.CantRead ? BookingLookWords
        : NoteStops(step) ? MayRetry ? null : BookingLookWords : step.At switch
    {
        BookingAt.SignedOut => BookingSignInWords,
        BookingAt.RobotCheck => CheckWords,
        BookingAt.ChooseAirline => AirlineWords,
        BookingAt.NoticesFirst => Core.Words.OpenNotices,
        BookingAt.Refused or BookingAt.ListUnread or BookingAt.PageChanged or BookingAt.NoAnswer or BookingAt.AlreadyBooked => BookingLookWords,
        _ => MayRetry ? null : BookingLookWords,
    };

    /// <summary>The one value that stopped it, both sides. Not while a booking may exist: then the pilot only looks.</summary>
    private AskDifference? BookingFormDifference => PressMayHaveBooked || Booking is not { At: BookingAt.Differs } step ? null : new(
        $"wayPoint did not book: {step.Label} is not the same.", $"Correct it on the form, then press {BookButton} there.",
        new("This flight", step.Flight), new($"The {_site.Name} form", step.Shown));

    /// <summary>The booking speaks first: with a window state its ask is the current one.</summary>
    private bool BookingSpeaks => IsOpen(AskId.MakePlan) && BookingWindowState is not null;

    private (string Title, string Line) BookingWords(bool open, string title, string line)
    {
        if (open && FoundBooking is not null)
            return _read == "checking" || NotThere ? (title, line) : PlannerOff ? ("Your booking is there", $"{NoPlanRead} wayPoint goes on {OnceSaid}.") : ("The plan of your booking", MakeOnPage);
        if (open && Back is { Looks: true }) return ("Looking for your booking", $"Looking in {_site.Name}.");
        if (open && SaysHow) return ($"Book your flight in {_site.Name}",
            $"Set network {NetworkWord}{(PlannerOff ? "" : $" and {_planner.Planner} on")}, then press {BookButton}. When you come back, wayPoint looks for your booking.");
        if (open && BookedByPilot) return (title, line);
        if (open && SaidBooked) return SaidWords();
        if (Booking is not { } step)
            return (title, open && BookingIdle
                ? $"wayPoint will fill in {_site.Name}'s form and press {BookButton} once."
                : line);
        if (open && BookedNotThere) return (title, line);
        if (open && OnlyLooked) return LookWords(step);
        if (open && (step.At is BookingAt.Booked or BookingAt.NoPlanYet || BookedAlready)) 
            title = (step.At == BookingAt.Booked ? step.Flight : null) is { } route ? $"Booked {route}" : _start.To is null ? $"Booked in {_site.Name}" : $"Booked {_start.From} to {_start.To} in {_site.Name}";
        else if (open && step.Works) title = "Booking your flight";
        else if (open && !BooksInWindow) title = $"Book your flight in {_site.Name}";
        const string GoesOn = "wayPoint goes on from its form.", ByHand = "Book it there.", Finish = "Finish the booking there.";
        var (choose, set) = ($"Choose one, then press {BookButton} there.", $"Set it, then press {BookButton} there.");
        // Named only where it is offered.
        var (again, thenAgain) = MayRetry ? (" Trying again looks for a booking first.", ", then press Try again") : ("", "");
        var flight = $"{_start.From} to {_start.To}";
        line = step.At switch
        {
            BookingAt.Yours => $"Choose your flight in {_site.Name}, set network {NetworkWord}{(PlannerOff ? "" : $" and {_planner.Planner} on")}, then press {BookButton}. "
                + (PlannerOff ? NoPlanRead : "wayPoint reads the plan after that."),
            BookingAt.Booked or BookingAt.NoPlanYet when PlannerOff => $"Booked. {NoPlanRead} wayPoint goes on {OnceSaid}.",
            BookingAt.Opening => "Opening the route list.",
            BookingAt.Finding => "Finding the flight.",
            BookingAt.FormOpening => "Opening the form.",
            BookingAt.Aircraft => "Choosing the aircraft.",
            BookingAt.Setting => "Setting network and time.",
            BookingAt.Checking => "Checking the form.",
            BookingAt.Pressed => BookPressedWords,
            BookingAt.Booked => "Booked. wayPoint reads the plan.",
            BookingAt.NoPlanYet when _read == "failed" => _message!,
            BookingAt.NoPlanYet when !_readSinceBooked => $"The plan is not read yet. Generate it in {_planner.Planner} if it is missing.",
            BookingAt.NoPlanYet => $"Your booking's plan isn't in {_planner.Planner} yet. Generate it on the booking's page in {_site.Name}.",
            BookingAt.SignedOut => Core.Words.SignedOut(_site.Name),
            BookingAt.ChooseAirline => WhichAirline("goes on by itself"),
            BookingAt.RobotCheck => Core.Words.SecurityCheck(_site.Name),
            BookingAt.BookingOpen => $"{_site.Name} already has a booking open. wayPoint never changes or cancels one.",
            BookingAt.AlreadyBooked => HasBooking,
            BookingAt.Elsewhere => $"{_site.Name} has you at {step.Shown}. Jumpseat to {_start.From} in {_site.Name}{thenAgain}.",
            BookingAt.NoFlight => $"{_site.Name} lists no flight {flight}. Open the flight you want: {GoesOn}",
            BookingAt.SeveralFlights => $"{_site.Name} lists more than one flight {flight}. Open the one you want: {GoesOn}",
            BookingAt.ListUnread => $"The flight list was not read. Open the flight you want: {GoesOn}",
            BookingAt.NoAircraft => $"{_site.Name} offers no aircraft {step.Flight}. {choose}",
            BookingAt.SeveralAircraft => $"{_site.Name} offers more than one {step.Flight}. {choose}",
            BookingAt.NoTimeZone => $"wayPoint doesn't know the time zone of {_site.Name}'s departure time. {set}",
            BookingAt.DayUnclear => $"wayPoint doesn't know the day of {_site.Name}'s departure time. {set}",
            BookingAt.Differs => $"{step.Label} is {Or(step.Shown)} on {_site.Name}'s page, and the flight has {Or(step.Flight)}. Correct it, then press {BookButton} there.",
            BookingAt.Missing => $"wayPoint can't find {step.Label} on {_site.Name}'s form. {ByHand}",
            BookingAt.NotReady => $"{_site.Name}'s form doesn't say Ready to dispatch. {Finish}",
            BookingAt.NoButton => $"wayPoint can't find {BookButton} on {_site.Name}'s form. {Finish}",
            BookingAt.Refused => $"{_site.Name} says: {Ended(step.Shown)}",
            BookingAt.PageChanged => $"wayPoint doesn't know the page {_site.Name} shows. {ByHand}",
            BookingAt.NoticesFirst => Core.Words.NoticesFirst(_site.Name, step.Notices),
            BookingAt.NoAnswer => $"{_site.Name} didn't answer.",
            BookingAt.Closed => $"{_site.Name}'s page is closed.",
            BookingAt.NoRuntime when step.NoPart => $"wayPoint can't book in {_site.Name} now. {BookInBrowser}",
            BookingAt.NoRuntime => $"{Core.Words.NoWindow} {BookInBrowser}",
            BookingAt.Limited when step.Again is not null => step.Shown!,
            BookingAt.Limited when step.GaveUp => $"{step.Shown} You can also book in your browser.",
            BookingAt.Limited => $"{step.Shown} Until then you can book in your browser.",
            BookingAt.NotRecorded => $"wayPoint can't save the flight, so it did not press.{again}",
            BookingAt.Moved => "An engine ran or the aircraft moved, so wayPoint does not book this flight.",
            BookingAt.NotPressed when step.NoPart => $"wayPoint did not press {BookButton}. Press it on the form{(MayRetry ? ", or press Try again" : "")}.",
            BookingAt.NotPressed => $"The page changed, so wayPoint did not press.{again}",
            BookingAt.OtherAirline => $"{_site.Name} is open at another airline, so wayPoint did not press. Change to this flight's airline there{thenAgain}.",
            BookingAt.CantTell => CantTellWords(step),
            _ => line,
        };
        return (title, line);

        static string Or(string? value) => string.IsNullOrEmpty(value) ? "empty" : value;
    }

    /// <summary>"I've booked it" stands, and no words of the plan's read do: after a restart, or once the pilot had wayPoint look.</summary>
    private (string Title, string Line) SaidWords()
    {
        if (Booking is { } step)
        {
            if (step.Works || step.Waits || step.Again is not null || step.At is BookingAt.AlreadyBooked or BookingAt.ListUnread or BookingAt.PageChanged or BookingAt.NoAnswer or BookingAt.OtherAirline)
                return LookWords(step);
            if (step.At == BookingAt.Limited) return Check($"{step.Shown} {BooksNothing}");
            if (SaidButNone) return Check($"{_site.Name} shows no booking. Once you press, wayPoint looks again and books once, if none is there.");
            if (step.Looked) return Check($"{NoneYet} {(NoWindow(step) ? $"Look in {_site.Name} in your browser. {SaidOn}" : LookLater)}");
        }
        if (BookingUnseen) return Check(AirlineOut || Booking is { InBrowser: true } or { At: BookingAt.NoRuntime } ? $"wayPoint doesn't know if your flight is booked. Look in {_site.Name} in your browser. {SaidOn}"
            : "wayPoint doesn't know if your flight is booked, so it books nothing.");
        return Check(AirlineOut || Booking is { InBrowser: true } or { At: BookingAt.NoRuntime } ? "You said it is booked. wayPoint goes on once you say it again."
            : $"You said it is booked. {BooksNothing}");

        (string, string) Check(string line) => ($"Check your booking in {_site.Name}", line);
    }

    private string HasBooking => $"{_site.Name} has a booking open, so wayPoint did not book again.";
    private string BookInBrowser => $"It opened {_site.Name} in your browser. Press {BookButton} there. {SaidOn}";
    private string WhichAirline(string then) => $"{_site.Name} asks which airline. Once it is chosen, wayPoint {then}.";

    private static string Ended(string? said) => said is [.., '.' or '!' or '?'] ? said : said + ".";

    private string BookPressedWords => $"wayPoint pressed {BookButton}. Waiting for {_site.Name} to show your booking. If none shows within a minute, wayPoint says so here.";

    /// <summary>The note is what holds the booking back, whatever a look that is over said. The pilot's part in a look, and the sign of a booking, come first.</summary>
    private bool NoteStops(BookingStep step) => PressNote != PressNote.Read && step is { Works: false, Waits: false, At: not BookingAt.AlreadyBooked };

    private string NoteWords(BookingStep step)
    {
        var unknown = $"wayPoint doesn't know if it pressed {BookButton} before, so it does not press";
        var browser = NoWindow(step) ? $" Look in {_site.Name} in your browser." : "";
        return PressNote == PressNote.CantOpen ? $"{unknown} now.{browser}{(browser == "" ? "" : $" {SaidOn}")}" : $"{unknown}.{browser} Press {NoneWords} only if {_site.Name} shows none.";
    }

    /// <summary>The earlier flight's press by its route and time, short enough for a phone.</summary>
    private string EarlierWords(BookingPress press, BookingStep step)
    {
        var (route, at) = (press.RouteKnown ? $"{press.From} to {press.To}" : null, press.At.UtcDateTime.ToString("d MMM, HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture));
        var tried = $"wayPoint tried to book {route ?? "a flight"} on {at}";
        return NoWindow(step) ? $"{tried}, so it may already be booked. {InBrowserWords}"
            : step.Looked ? $"{route ?? "A flight"} may already be booked. {_site.Name} shows none yet, so wayPoint books nothing. {IfNoneComes}"
            : $"{tried}. It may already be booked. {BooksNothing}";
    }

    private const string BooksNothing = "wayPoint books nothing.";
    private const string NoneWords = "No booking there", IfNoneComes = $"Press {NoneWords} only if none comes.";
    private string InBrowserWords => $"Look in {_site.Name} in your browser. Press {NoneWords} only if it shows none.";
    private const string LookLater = "Look again in a few minutes.";
    private string NoneYet => $"{_site.Name} shows no booking yet, so wayPoint books nothing.";

    private string CantTellWords(BookingStep step) =>
        EarlierPress is { } earlier ? EarlierWords(earlier, step)
        : step.Looked ? $"{NoneYet} {(NoWindow(step) ? InBrowserWords : $"{LookLater} {IfNoneComes}")}"
        : $"wayPoint pressed {BookButton} once, so your flight may already be booked. {(NoWindow(step) ? InBrowserWords : "wayPoint books nothing now.")}";

    /// <summary>
    /// The words with an open press. The booking may exist, so none of them names the airline's button as something to press, and each
    /// names only a button that is there.
    /// </summary>
    private (string Title, string Line) LookWords(BookingStep step)
    {
        const string Then = "looks for the booking";
        // Said only where a press stands that this ends.
        var none = OnlyLooked ? $" Press {NoneWords} only if {_site.Name} shows none." : "";
        // The form is still being pressed, or the airline's answer waited for: the job that books has this.
        if (step.At is BookingAt.FormOpening or BookingAt.Aircraft or BookingAt.Setting or BookingAt.Checking)
            return ("Booking your flight", "Checking the form.");
        if (step.At == BookingAt.Pressed) return ("Booking your flight", BookPressedWords);
        if (NoteStops(step)) return ($"Check your booking in {_site.Name}", NoteWords(step));
        return (step.Works || step.Waits ? "Looking for your booking" : $"Check your booking in {_site.Name}", step.At switch
        {
            BookingAt.Opening or BookingAt.Finding => $"Looking in {_site.Name}.",
            BookingAt.SignedOut => Core.Words.SignedOut(_site.Name, Then),
            BookingAt.ChooseAirline => WhichAirline(Then),
            BookingAt.RobotCheck => Core.Words.SecurityCheck(_site.Name, Then),
            BookingAt.AlreadyBooked => HasBooking,
            BookingAt.Refused => $"{_site.Name} says: {Ended(step.Shown)} wayPoint pressed {BookButton} once and does not press again.{none}",
            BookingAt.ListUnread => $"The flight list was not read, so wayPoint doesn't know if you are booked.{none}",
            BookingAt.PageChanged => $"wayPoint can't read {_site.Name}'s page, so it doesn't know if you are booked.{none}",
            BookingAt.NoticesFirst => Core.Words.NoticesFirst(_site.Name, step.Notices, Then),
            BookingAt.NoAnswer => $"{_site.Name} didn't answer.{(OnlyLooked && EarlierPress is null ? $" wayPoint pressed {BookButton} once and does not press again." : "")}{none}",
            BookingAt.OtherAirline => $"{_site.Name} is at another airline, so wayPoint can't look and books nothing. Switch to this flight's airline there.{none}",
            _ when step.Again is not null => $"{step.Shown} {(OnlyLooked && EarlierPress is null ? $"wayPoint pressed {BookButton} once and does not press again." : BooksNothing)}",
            _ => CantTellWords(step),
        });
    }
}
