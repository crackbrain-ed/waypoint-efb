using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking;

public enum BookingAt
{
    // At work.
    Opening, Finding, FormOpening, Aircraft, Setting, Checking, Pressed, Booked,
    // The pilot books in the window.
    Yours,
    // Before the form.
    SignedOut, ChooseAirline, RobotCheck, BookingOpen, AlreadyBooked, Elsewhere, NoFlight, SeveralFlights, ListUnread,
    // On the form.
    NoAircraft, SeveralAircraft, NoTimeZone, DayUnclear, Differs, Missing, NotReady, Refused, NoButton,
    PageChanged, NoAnswer, NotRecorded, NotPressed, OtherAirline, Moved, CantTell, Closed, NoRuntime, NoPlanYet,
    // wayPoint's own limit: Shown says when it may again.
    Limited,
    // The airline wants notices read before its site goes on: the pilot reads them in the window.
    NoticesFirst,
}

/// <param name="Label">The field concerned.</param>
/// <param name="Flight">What the flight has there.</param>
/// <param name="Shown">What the page showed. Held in memory only: never logged or stored.</param>
public sealed record BookingStep(BookingAt At, string? Label = null, string? Flight = null, string? Shown = null)
{
    /// <summary>With NotPressed: nothing was handed to the page, by the airline's plugin's doing. With NoRuntime: it has no part to book with now.</summary>
    public bool NoPart { get; init; }
    /// <summary>With CantTell: a look read the airline's list, and it shows no booking now. That is not "no booking".</summary>
    public bool Looked { get; init; }
    /// <summary>With CantTell: wayPoint has no window to look in, so the airline's site is in the pilot's browser.</summary>
    public bool InBrowser { get; init; }
    /// <summary>With NoticesFirst: how many the pilot has to read; null when that is not known.</summary>
    public int? Notices { get; init; }
    /// <summary>The press recorded with this time was not made, and that is certain. Only the job that was to make it says so: a look never does.</summary>
    public DateTimeOffset? NotMade { get; init; }
    /// <summary>The airline's site has a fault, which Shown says: the job waits, and goes on by itself at this time.</summary>
    public DateTimeOffset? Again { get; init; }
    /// <summary>With Limited: that wait is over, and nothing was booked.</summary>
    public bool GaveUp { get; init; }
    public bool Works => At <= BookingAt.Booked;
    /// <summary>The pilot has something to do on the page, after which wayPoint goes on by itself.</summary>
    public bool Waits => At is BookingAt.SignedOut or BookingAt.ChooseAirline or BookingAt.RobotCheck or BookingAt.NoticesFirst;
}

/// <summary>What is to be done after a look at the page.</summary>
public abstract record BookingNext
{
    public sealed record Nothing : BookingNext;
    public sealed record Act(string Command, int Document) : BookingNext;
    /// <param name="Look">What was judged.</param>
    public sealed record Press(BookingValues Values, BookingLook Look, string Command, int Document) : BookingNext;
    /// <summary>Open the start address again.</summary>
    public sealed record Reopen : BookingNext;
    public sealed record Finished(string Number) : BookingNext;
}

public sealed record BookingLimits
{
    public TimeSpan Load { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan Settled { get; init; } = TimeSpan.FromSeconds(3);
    public TimeSpan Options { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan Trouble { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan AfterSignIn { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan Booked { get; init; } = TimeSpan.FromSeconds(60);
    /// <summary>A robot check that is still there after this is one for the pilot: some solve themselves.</summary>
    public TimeSpan Robot { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>The booking's steps in the window. Pure: it has no clock and no IO; each look comes with the time.</summary>
public sealed class BookingSteps
{
    private static readonly BookingNext Wait = new BookingNext.Nothing();

    private readonly AirlinePaths _paths;
    private readonly BookingValues _values;
    private readonly BookingLimits _limits;
    private readonly string? _pilot;
    /// <summary>This job's press is used: no act of any kind from then on.</summary>
    private bool _pressed;
    /// <summary>A press that may have booked is there already: this job looks for its booking, with no act and no press at all.</summary>
    private readonly bool _lookOnly;
    private DateTimeOffset? _pressedAt;

    private int _visit, _document;
    private double _origin;
    private string? _path;
    /// <summary>What was asked for in this visit, and when.</summary>
    private readonly Dictionary<string, DateTimeOffset> _acts = [];
    private string? _same;
    private DateTimeOffset _sameSince;
    private DateTimeOffset? _loadingSince, _robotSince;
    /// <summary>What was said before the robot check, for a form that is held by a stop.</summary>
    private BookingStep? _beforeRobot;
    /// <summary>The visit of a form a stop was said on: nothing is done or pressed there again.</summary>
    private int _held;
    /// <summary>The visit this flight's own form was last seen in, agreeing.</summary>
    private int _formVisit;
    private bool _formSeen, _openSeen, _openNow, _signedOut, _chose;
    private readonly NoticesWait _notices;
    private readonly HashSet<string> _oldNumbers = [];

    /// <summary>A second try: nothing is done until the route list shows that no booking is open.</summary>
    private bool _checkFirst;
    /// <summary>The rows shown when the next page was asked for: the new page counts once they changed.</summary>
    private string? _turnedFrom;
    private DateTimeOffset _turnedAt;

    /// <summary>The flight's own day, which a replay has apart from the PC's clock that times the looks.</summary>
    private readonly Func<DateTimeOffset>? _today;

    public BookingSteps(AirlinePaths paths, BookingValues values, bool lookOnly, BookingLimits? limits = null, Func<DateTimeOffset>? today = null,
        bool checkFirst = false, string? pilot = null)
    {
        _pilot = pilot;
        (_today, _checkFirst) = (today, checkFirst);
        (_paths, _values, _lookOnly, _limits) = (paths, values, lookOnly, limits ?? new BookingLimits());
        _notices = new(_limits);
        Step = new(BookingAt.Opening);
    }

    public BookingStep Step { get; private set; }

    public void Acted(bool? done, DateTimeOffset now)
    {
        if (done is null) Say(new(BookingAt.NoAnswer));
    }

    /// <param name="clicked">Null: no answer came, so it can't be told.</param>
    /// <param name="noPart">Not clicked, because the page was never asked to.</param>
    /// <param name="other">Not clicked, because the page is open at another airline.</param>
    /// <param name="recorded">The time the press was written down with.</param>
    /// <param name="notices">Not clicked, because notices came up before it.</param>
    public void PressMade(bool? clicked, DateTimeOffset now, DateTimeOffset recorded, bool other = false, bool noPart = false, bool notices = false)
    {
        if (clicked == false && notices)
        {
            // The pilot may book by hand while they read, so the list shows first that none is open.
            _checkFirst = true;
            Step = new(BookingAt.NoticesFirst) { NotMade = recorded };
            return;
        }
        _pressed = true;
        // Not clicked: nothing is to be waited for, and the pilot's own press still counts.
        _pressedAt = clicked == false ? null : now;
        _notices.Opened();
        Step = new(clicked switch { true => BookingAt.Pressed, false => other ? BookingAt.OtherAirline : BookingAt.NotPressed, null => BookingAt.CantTell })
        {
            NoPart = noPart, NotMade = clicked == false ? recorded : null,
        };
    }

    /// <summary>The press could not be recorded, or is not wanted.</summary>
    public void Refused(BookingAt why)
    {
        (_pressed, _held) = (true, _visit);
        Step = new(why);
    }

    /// <param name="unread">The page did answer, and the airline's plugin can't tell what: then it is not the site that is silent.</param>
    public BookingNext Look(BookingLook? look, Uri? address, int document, DateTimeOffset now, bool unread = false)
    {
        // The press was made and no booking came in time.
        if (_pressedAt is { } at && now - at >= _limits.Booked && Step.At == BookingAt.Pressed) Step = new(BookingAt.CantTell);
        // Another path than the window's address: the page changed between the look and the address, or the browser shows its
        // own page because the site can't be reached. Either way the page asked for is not there yet.
        if (look is null || !look.Ready || address is null || look.Path != address.AbsolutePath)
        {
            _loadingSince ??= now;
            (_same, _robotSince) = (null, null);
            // A notice the pilot opened may be no page that can be looked at.
            if (!_pressed && !Seen && (Step.At != BookingAt.NoticesFirst || _notices.Opening) && now - _loadingSince >= _limits.Load) Say(new(unread ? BookingAt.PageChanged : BookingAt.NoAnswer));
            return Wait;
        }
        _loadingSince = null;

        if (_path is null || document != _document || look.Origin != _origin || look.Path != _path)
        {
            _visit++;
            (_document, _origin, _path, _same) = (document, look.Origin, look.Path, null);
            _acts.Clear();
        }
        _notices.Seen(_visit, look.Robot);
        var seen = string.Join('\n', look.From, look.To, look.Aircraft, look.AircraftOptions, look.Callsign, look.Time, look.TimeKind,
            string.Join(',', look.Zones), look.Network,
            look.ReadyToDispatch, look.Buttons, look.ListRead, look.Matches, look.More, string.Join(',', look.Departures),
            string.Join('|', look.Messages), look.Robot, look.PageMark, look.PageSizeOffered, look.Notices);
        if (seen != _same) (_same, _sameSince) = (seen, now);

        var kind = _paths.Kind(address);
        if (_lookOnly) return OnlyLook(look, kind, address, now);
        if (Step.At == BookingAt.AlreadyBooked) return Wait;
        if (_checkFirst && !look.SignIn && !look.Robot)
        {
            if (kind == BookingPageKind.Booking && _paths.Number(address) is { } booked
                && look.From == _values.From && look.To == _values.To)
            {
                Step = new(BookingAt.Booked);
                return new BookingNext.Finished(booked);
            }
            if (look.AdditionalBooking || kind == BookingPageKind.Booking)
            {
                Step = new(BookingAt.AlreadyBooked);
                return Wait;
            }
        }
        if (kind == BookingPageKind.Booking && _paths.Number(address) is { } number)
        {
            if (IsOurs(look, number))
            {
                Step = new(BookingAt.Booked);
                return new BookingNext.Finished(number);
            }
            if (!_pressed && !_formSeen) _oldNumbers.Add(number);
        }
        if (kind == BookingPageKind.Dispatch && Agrees(look)) (_formSeen, _formVisit) = (true, _visit);

        if (_pressed)
        {
            // Still remembered: an older booking opened from here is not this flight's.
            if (look.AdditionalBooking) _openSeen = true;
            // A robot check in the way of the answer: said, waited out, and never a second press.
            if (Step.At is BookingAt.Pressed or BookingAt.RobotCheck)
            {
                if (look.Robot && !look.SignIn)
                {
                    if (Robot(now)) Step = new(BookingAt.RobotCheck);
                    return Wait;
                }
                _robotSince = null;
                if (Step.At == BookingAt.RobotCheck)
                {
                    (Step, _pressedAt) = (new(BookingAt.Pressed), now);
                    return Wait;
                }
            }
            // The press is used, so nothing is opened after them: its answer is waited for afresh.
            if (Step.At is BookingAt.Pressed or BookingAt.NoticesFirst && !look.SignIn && !look.Robot)
            {
                if (NoticesFirst(look, through: true, now) is { } notices) return notices;
                if (Step.At == BookingAt.NoticesFirst) (Step, _pressedAt) = (new(BookingAt.Pressed), now);
            }
            // Refused: the form is still there and says so.
            if (Step.At == BookingAt.Pressed && kind == BookingPageKind.Dispatch && look.Messages.Count > 0
                && now - _pressedAt >= _limits.Settled)
                Step = new(BookingAt.Refused, Shown: look.Messages[0]);
            return Wait;
        }

        if (look.SignIn)
        {
            _signedOut = true;
            Say(new(BookingAt.SignedOut));
            return Wait;
        }
        if (look.Robot)
        {
            if (Robot(now))
            {
                // Once it is gone, what follows is as after the airline choice.
                _chose = true;
                if (Step.At != BookingAt.RobotCheck) _beforeRobot = Step;
                Say(new(BookingAt.RobotCheck));
            }
            return Wait;
        }
        _robotSince = null;
        // A form held by a stop says that stop again: nothing is done there.
        if (Step.At == BookingAt.RobotCheck && _held == _visit && _beforeRobot is { } before) Step = before;
        // The airline was switched elsewhere: the flight may be another airline's now. Nothing more is done or pressed.
        if (look.Changed)
        {
            Refused(BookingAt.OtherAirline);
            return Wait;
        }
        if (kind == BookingPageKind.AirlineChoice)
        {
            _chose = true;
            Say(new(BookingAt.ChooseAirline));
            return Wait;
        }
        if (look.AdditionalBooking || kind == BookingPageKind.Booking)
        {
            (_openSeen, _openNow) = (true, true);
            Say(new(BookingAt.BookingOpen));
            return Wait;
        }
        if (NoticesFirst(look, kind == BookingPageKind.Routes || (kind == BookingPageKind.Dispatch && !_checkFirst), now) is { } first) return first;
        if (_openNow)
        {
            // Only a route list without an open booking clears it.
            if (kind != BookingPageKind.Routes || !look.ListRead || now - _sameSince < _limits.Settled) return Wait;
            _openNow = false;
        }

        if (_checkFirst)
        {
            // Only a route list that has settled and shows no booking clears the way. Until then nothing is done, also on
            // a form the pilot opened by hand.
            if (kind == BookingPageKind.Routes && look.ListRead && now - _sameSince >= _limits.Settled) _checkFirst = false;
            else if (kind == BookingPageKind.Routes)
            {
                if (now - _sameSince >= _limits.Trouble) Say(new(BookingAt.ListUnread));
                else Say(new(BookingAt.Finding));
                return Wait;
            }
            else if (!_signedOut && !_chose)
            {
                if (now - _sameSince >= _limits.Trouble) Say(new(BookingAt.PageChanged));
                return Wait;
            }
        }

        switch (kind)
        {
            case BookingPageKind.Routes:
                (_signedOut, _chose) = (false, false);
                return Routes(look, document, now);
            case BookingPageKind.Dispatch when !_checkFirst:
                (_signedOut, _chose) = (false, false);
                return Form(look, document, now);
        }
        // Signed in, or the airline chosen, and left somewhere else: the route list is opened once more. Never from a step
        // of the sign-in itself (a code, a forgotten password, a choice of account).
        if ((_signedOut || _chose) && (SignInPages.Is(look.Path) || look.SignIn)) return Wait;
        if ((_signedOut || _chose) && now - _sameSince >= _limits.AfterSignIn)
        {
            (_signedOut, _chose) = (false, false);
            Say(new(BookingAt.Opening));
            _notices.Opened();
            return new BookingNext.Reopen();
        }
        if (!_signedOut && !_chose && now - _sameSince >= _limits.Trouble) Say(new(BookingAt.PageChanged));
        return Wait;
    }

    /// <summary>A look-only job has read the airline's list: from then on a page the pilot opens there takes nothing back.</summary>
    private bool Seen => _lookOnly && Step is { At: BookingAt.AlreadyBooked } or { At: BookingAt.CantTell, Looked: true };

    /// <summary>
    /// The look of a job that never acts. It ends with the press's own booking alone: the sign of an open one does not say whose it is,
    /// and a list without the sign does not say that there is none.
    /// </summary>
    private BookingNext OnlyLook(BookingLook look, BookingPageKind kind, Uri address, DateTimeOffset now)
    {
        // What another airline's pages show from here on is not about this press.
        if (Step.At == BookingAt.OtherAirline) return Wait;
        if (look.SignIn)
        {
            _signedOut = true;
            if (Step.At != BookingAt.AlreadyBooked) Say(new(BookingAt.SignedOut));
            return Wait;
        }
        if (look.Robot)
        {
            if (!Robot(now)) return Wait;
            _chose = true;
            if (Step.At != BookingAt.AlreadyBooked) Say(new(BookingAt.RobotCheck));
            return Wait;
        }
        _robotSince = null;
        if (look.Changed)
        {
            Say(new(BookingAt.OtherAirline));
            return Wait;
        }
        if (kind == BookingPageKind.Booking && _paths.Number(address) is { } number
            && look.From is { Length: > 0 } from && look.To is { Length: > 0 } to && from == _values.From && to == _values.To)
        {
            Step = new(BookingAt.Booked);
            return new BookingNext.Finished(number);
        }
        // Said once, so the plan is read once for it.
        if (Step.At == BookingAt.AlreadyBooked) return Wait;
        if (kind == BookingPageKind.AirlineChoice)
        {
            _chose = true;
            Say(new(BookingAt.ChooseAirline));
            return Wait;
        }
        var still = now - _sameSince;
        if (look.AdditionalBooking || kind == BookingPageKind.Booking)
        {
            // A page still filling may yet show that it is this flight's.
            if (still >= _limits.Settled) Say(new(BookingAt.AlreadyBooked));
            return Wait;
        }
        if (!Seen && NoticesFirst(look, kind == BookingPageKind.Routes, now) is { } notices) return notices;
        if (kind == BookingPageKind.Routes)
        {
            (_signedOut, _chose) = (false, false);
            if (look.ListRead && still >= _limits.Settled) Say(new(BookingAt.CantTell) { Looked = true });
            else if (Seen) return Wait;
            else if (!look.ListRead && still >= _limits.Trouble) Say(new(BookingAt.ListUnread));
            else if (Step.Works || Step.Waits) Say(new(BookingAt.Finding));
            return Wait;
        }
        if (_signedOut || _chose)
        {
            // As a booking job: never away from a step of the sign-in itself.
            if (SignInPages.Is(look.Path) || still < _limits.AfterSignIn) return Wait;
            (_signedOut, _chose) = (false, false);
            Say(new(BookingAt.Opening));
            _notices.Opened();
            return new BookingNext.Reopen();
        }
        if (!Seen && still >= _limits.Trouble) Say(new(BookingAt.PageChanged));
        return Wait;
    }

    /// <returns>Null: none stand in the way of this page.</returns>
    private BookingNext? NoticesFirst(BookingLook look, bool through, DateTimeOffset now)
    {
        var waits = Step.At == BookingAt.NoticesFirst;
        switch (_notices.Look(look.Notices, waits, through, now - _sameSince))
        {
            case NoticesWait.Then.GoOn:
                return null;
            case NoticesWait.Then.Reopen:
                return new BookingNext.Reopen();
            case NoticesWait.Then.Say:
                // The list is begun anew after them.
                (_signedOut, _chose, _turnedFrom) = (false, false, null);
                if (!waits || look.Notices is not { Reading: true }) Say(new(BookingAt.NoticesFirst) { Notices = look.Notices!.Unread });
                break;
        }
        return Wait;
    }

    private bool Robot(DateTimeOffset now)
    {
        _robotSince ??= now;
        return now - _robotSince >= _limits.Robot;
    }

    /// <summary>What a look says about the pilot's session; null when it says nothing.</summary>
    public static SessionState? Session(BookingLook look, Uri address, AirlinePaths paths)
    {
        if (!look.Ready) return null;
        if (look.Robot || SignInPages.Is(address)) return SessionState.SignedOut;
        if (look.Path != address.AbsolutePath) return null;
        // The site shows the choice page only to a pilot who is signed in: whatever its look says, it never says signed out.
        if (paths.Kind(address) == BookingPageKind.AirlineChoice) return null;
        if (look.SignIn) return SessionState.SignedOut;
        var signedIn = look.Notices is not null || look.AdditionalBooking || paths.Kind(address) switch
        {
            BookingPageKind.Routes => look.ListRead,
            BookingPageKind.Dispatch => look.From is not null || look.Aircraft is not null,
            BookingPageKind.Booking => true,
            _ => false,
        };
        return signedIn ? SessionState.SignedIn : null;
    }

    private bool Agrees(BookingLook look) => look.From == _values.From && look.To == _values.To && Carries(look.Aircraft);

    /// <summary>Whether a booking page is this flight's booking.</summary>
    private bool IsOurs(BookingLook look, string number)
    {
        if ((look.From is { } f && f != _values.From) || (look.To is { } t && t != _values.To) || _oldNumbers.Contains(number)) return false;
        // It came straight from this flight's own form.
        if (_formVisit > 0 && _formVisit == _visit - 1 && !_openSeen) return true;
        return look.From == _values.From && look.To == _values.To && (_pressed || _formSeen);
    }

    private bool Carries(string? aircraft)
    {
        static string Key(string s) => s.ToUpperInvariant().Replace("-", "");
        return aircraft is not null
            && System.Text.RegularExpressions.Regex.Split(Key(aircraft), "[^A-Z0-9]+").Contains(Key(_values.Registration));
    }

    private BookingNext Routes(BookingLook look, int document, DateTimeOffset now)
    {
        if (!look.ListRead)
        {
            if (now - _sameSince >= _limits.Trouble) Say(new(BookingAt.ListUnread));
            else Say(new(BookingAt.Finding));
            return Wait;
        }
        // A list still filling decides nothing.
        if (now - _sameSince < _limits.Settled)
        {
            Say(new(BookingAt.Finding));
            return Wait;
        }
        if (_turnedFrom is not null)
        {
            if (look.PageMark == _turnedFrom)
            {
                if (now - _turnedAt >= _limits.Load) Say(new(BookingAt.ListUnread));
                return Wait;
            }
            _turnedFrom = null;
        }
        if (look.Departures is [var only] && only != _values.From) Say(new(BookingAt.Elsewhere, Shown: only));
        else if (look.Matches > 1) Say(new(BookingAt.SeveralFlights));
        // More rows a page, once: the flight is then more likely on the first one.
        else if (look.PageSizeOffered && !_acts.ContainsKey("pageSize") && !_acts.ContainsKey("dispatch"))
        {
            _acts["pageSize"] = now;
            _same = null;
            Say(new(BookingAt.Finding));
            return new BookingNext.Act(BookingCommand.Act("pageSize", _values, look), document);
        }
        // A chosen row is one row: the pages are turned until it shows.
        else if (look.More && _values.Row is not null && look.Matches == 0)
        {
            (_turnedFrom, _turnedAt, _same) = (look.PageMark, now, null);
            Say(new(BookingAt.Finding));
            return new BookingNext.Act(BookingCommand.Act("next", _values, look), document);
        }
        // With more pages, "none" and "exactly one" of a typed route can't be told.
        else if (look.More && _values.Row is null) Say(new(BookingAt.ListUnread));
        else if (look.Matches == 0) Say(new(BookingAt.NoFlight));
        else if (!_acts.TryGetValue("dispatch", out var asked))
        {
            _acts["dispatch"] = now;
            Say(new(BookingAt.FormOpening));
            return new BookingNext.Act(BookingCommand.Act("dispatch", _values, look), document);
        }
        else if (now - asked >= _limits.Load) Say(new(BookingAt.NoAnswer));
        return Wait;
    }

    private BookingNext Form(BookingLook look, int document, DateTimeOffset now)
    {
        if (_held == _visit) return Wait;
        var still = now - _sameSince;
        if (look.Messages.Count > 0)
            return still >= _limits.Settled ? Stop(new(BookingAt.Refused, Shown: look.Messages[0])) : Wait;
        // The form shows the airports' codes only once an aircraft is chosen: until then only another code stops it, and
        // both must agree before anything is set or pressed.
        var picked = Carries(look.Aircraft);
        if (look.From != _values.From && (picked || look.From is not null)) return Unlike("From", _values.From, look.From);
        if (look.To != _values.To && (picked || look.To is not null)) return Unlike("To", _values.To, look.To);
        if (look.Aircraft is null) return Unlike("Aircraft", _values.Registration, null);

        if (_acts.TryGetValue("aircraft", out var chosen))
        {
            if (!Carries(look.Aircraft))
                return now - chosen >= _limits.Trouble ? Stop(new(BookingAt.Differs, "Aircraft", _values.Registration, look.Aircraft)) : Wait;
        }
        // What wayPoint typed into a search field is not a choice.
        else if (_acts.ContainsKey("search") || !Carries(look.Aircraft))
        {
            Say(new(BookingAt.Aircraft));
            if (!_acts.TryGetValue("search", out var searched)) return Do("search");
            if (now - searched < _limits.Options || still < _limits.Options) return Wait;
            return look.AircraftOptions switch
            {
                1 => Do("aircraft"),
                // The list comes a moment after it is opened.
                0 when now - searched < _limits.Trouble => Wait,
                0 => Stop(new(BookingAt.NoAircraft, Flight: _values.Registration)),
                _ => Stop(new(BookingAt.SeveralAircraft, Flight: _values.Registration)),
            };
        }
        if (still < _limits.Settled) return Wait;

        // The network first: a form that fills itself again after it must not undo the time.
        if (look.Network is null) return Unlike("Network", _values.Network, null);
        if (!string.Equals(look.Network, _values.Network, StringComparison.OrdinalIgnoreCase))
        {
            var differs = new BookingStep(BookingAt.Differs, "Network", _values.Network, look.Network);
            if (_acts.ContainsKey("network") || !look.NetworkOffered) return Stop(differs);
            Say(new(BookingAt.Setting));
            return Do("network", _values.Network);
        }

        if (look.Time is null || look.TimeKind is null) return Unlike("Departure time", null, null);
        if (FormTime.Offset(look.Zones) is not { } offset) return Stop(new(BookingAt.NoTimeZone));
        // A text field that holds a day takes a day.
        var dated = look.TimeKind == "text" && look.Time.Contains('-');
        var today = _today?.Invoke() ?? now;
        var (departure, own) = (_values.Departure, false);
        if (_values.Soon)
        {
            // The form's own time is the one booked. Only an empty one, or one that can't be read, gets a time from here.
            var shows = FormTime.Own(look.Time, look.TimeKind, offset, today, out var unclear);
            if (unclear) return Stop(new(BookingAt.DayUnclear));
            (departure, own) = (shows ?? today + TimeSpan.FromMinutes(10), shows is not null);
        }
        if (!own && !FormTime.Same(look.Time, look.TimeKind, offset, departure, today))
        {
            var typed = FormTime.ToType(departure, dated ? "datetime-local" : look.TimeKind, offset, today);
            if (dated) typed = typed?.Replace('T', ' ');
            if (typed is null) return Stop(new(BookingAt.DayUnclear));
            if (_acts.ContainsKey("time")) return Stop(new(BookingAt.Differs, "Departure time", typed.Replace('T', ' '), look.Time.Replace('T', ' ')));
            Say(new(BookingAt.Setting));
            return Do("time", typed);
        }

        Say(new(BookingAt.Checking));
        if (_values.Callsign is { } callsign && !string.Equals(look.Callsign, callsign, StringComparison.OrdinalIgnoreCase))
            return look.Callsign is null ? Unlike("Callsign", callsign, null) : Stop(new(BookingAt.Differs, "Callsign", callsign, look.Callsign));
        if (!look.ReadyToDispatch) return still >= _limits.Trouble ? Stop(new(BookingAt.NotReady)) : Wait;
        if (look.Buttons != 1) return still >= _limits.Trouble ? Stop(new(BookingAt.NoButton)) : Wait;
        if (_acts.ContainsKey("press")) return Wait;
        _acts["press"] = now;
        return new BookingNext.Press(_values with { Departure = departure }, look, BookingCommand.Press(_values, look, _pilot), document);

        BookingNext Do(string what, string? value = null)
        {
            _acts[what] = now;
            // What was settled before the act says nothing about the form after it.
            _same = null;
            return new BookingNext.Act(BookingCommand.Act(what, _values, look, value), document);
        }

        // A field that is missing or another: judged only once the form has had time to fill itself.
        BookingNext Unlike(string label, string? flight, string? shown) => still < _limits.Trouble ? Wait
            : Stop(shown is null ? new(BookingAt.Missing, label) : new(BookingAt.Differs, label, flight, shown));
    }

    private BookingNext Stop(BookingStep step)
    {
        _held = _visit;
        Step = step;
        return Wait;
    }

    private void Say(BookingStep step)
    {
        if (Step != step) Step = step;
    }
}
