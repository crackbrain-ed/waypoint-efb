using WayPoint.Core.Plugins.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Events;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Session;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

public enum ListsResult { Ok, SetupNeeded, FlightOpen, ListsChanged, AirlinesChanged, NothingToShow, WindowOpen, TooEarly, Jumpseating, JumpseatOpen, NoAirport, Switching, NotInUse, OtherHasHand, HeldByEmergency }

/// <summary>Wires the reading of the airline's lists to the session's channel. One window per site.</summary>
public sealed partial class SessionWorker
{
    /// <summary>The reading of the flights seen last, by when it was begun, and whether the events that belong to it are still to be read.</summary>
    private DateTimeOffset? _flightsRead;
    private bool _eventsDue;
    /// <summary>The pilot pressed for them, so what is held does not serve.</summary>
    private bool _eventsAgain;

    private string? _here;
    /// <summary>Fly was opened since the last flight, so a kept list that changes under it is looked behind.</summary>
    private bool _flyAsked;

    /// <summary>The flights kept for where the pilot is, until the airline is read. Never while a flight is open or looked for.</summary>
    private void ShowKept(FlightSession s, AirlineListWindow lists)
    {
        if (!s.CanStart) _flyAsked = false;
        if (lists.File is not { } file || !s.CanStart || s.Looks || _standing is not null || lists.Switching || !ReadsAirline || AirlineOff is not null || SiteOf(PilotsAirline) is not { } airline
            || s.StandsAt(_source.Clock.GetUtcNow()) is not { } here || here == _here) return;
        _here = here;
        var kept = file.Load(airline.Host, here);
        if (lists.ShowKept(kept, kept is not null && !s.HappenedSince(kept.ReadAt)) && _flyAsked && _hub.Watched) _readDue = true;
    }

    /// <summary>Signed out, or another airline: nobody knows whose the kept flights are.</summary>
    private void DropKept()
    {
        _plans?.Lists?.File?.Drop();
        _plans?.Lists?.LeaveKept();
    }

    private void WireLists()
    {
        if (_plans is not { Lists: { } lists }) return;
        lists.Another = () => _work.Writer.TryWrite((_, _) => DropKept());
        // The view is read on the channel, so an older one never follows a newer one.
        lists.Changed = () => _work.Writer.TryWrite((s, now) =>
        {
            StandingJobs(s, now);
            var (view, site) = (lists.View, SiteOf(PilotsAirline));
            var anew = view is { At: ListsAt.Ready, ReadAt: not null } && _standing is null && lists.Began != _flightsRead && ReadsAirline;
            // Before the jumpseat: the reading that settles one is no later word than it.
            if (anew && view.From is { } icao && site is not null) AirportSeen(s, icao, site.Host, view.ReadAt!.Value);
            JumpseatRead(s, view);
            s.ListsSeen(new(view.Version, view.At) { Airline = view.Airline });
            if (anew)
            {
                (_flightsRead, _eventsDue) = (lists.Began, true);
                var keep = lists.ToKeep;
                if (site is not null) lists.File?.Keep(site.Host, keep is null ? view.Airline?.Name : keep.Value.Airline, keep?.List);
            }
            ReadEvents(s);
        });
        _stood = (_session.CanStart, _session.ReportOpen);
        ShowKept(_session, lists);
        var first = lists.View;
        _session.ListsSeen(new(first.Version, first.At) { Airline = first.Airline });
    }

    /// <summary>How the flight and its report stood after the last work item.</summary>
    private (bool Starts, bool Report) _stood;
    /// <summary>The pilot is at the airline, or was: the list is old once no window of theirs stands there, for a reading would close it.</summary>
    private bool _visits;
    /// <summary>Fly asked for the flights while such a window stood there.</summary>
    private bool _readDue;

    /// <summary>The pilot has a window open at the airline, to sign in or left by a jumpseat.</summary>
    private bool PilotThere => SignInOf(PilotsAirline) is { } site && _plans!.Sessions?.Signing(site) == true || _plans?.Jumpseat?.Left == true;

    private bool ListOld => _visits || _plans?.Lists?.Old == true;

    private void Visit()
    {
        _visits = true;
        AfterVisit();
    }

    private void AfterVisit()
    {
        if (!_visits || PilotThere) return;
        _visits = false;
        _plans?.Lists?.Happened();
    }

    /// <summary>After each work item: a flight that is over, or its report, changes what the airline lists, and midnight which of it flies today.</summary>
    private void SeeLists(FlightSession s)
    {
        if (_plans?.Lists is not { } lists) return;
        lists.File?.DropOwed();
        var (was, now) = (_stood, _stood = (s.CanStart, s.ReportOpen));
        if ((now.Starts && !was.Starts) || (was.Report && !now.Report)) lists.Happened();
        AfterVisit();
        ShowKept(s, lists);
        if (_readDue && !PilotThere)
        {
            _readDue = false;
            if (MayRead(s, out var site) == ListsResult.Ok) lists.Read(site, again: false, TakeAirlineWindow, quiet: true);
        }
        var view = lists.View;
        s.ListsSeen(new(view.Version, view.At) { Airline = view.Airline });
    }

    public AirlineListsView? ListsView => _plans?.Lists?.View.With(AirlineOff);

    /// <summary>The airline whose lists, events and jumpseat the pilot has: also while a flight of another is open.</summary>
    private string? PilotsAirline => _plans?.Setup.Pilots.Airline;

    /// <summary>What the pilot's airline is called where they read it.</summary>
    internal string AirlineName => _plans?.Setup.Programs.Plugins.FirstOrDefault(p => p.Id == PilotsAirline)?.Called ?? "your airline";

    /// <summary>The sentence of Settings, Plugins while the plugin of the pilot's airline can't be read; null while it can, and without an airline.</summary>
    internal string? AirlineOff => _plans?.Setup is not { } setup || setup.Pilots.Airline is not { } airline ? null
        : setup.Programs.Plugins.FirstOrDefault(p => p.Id == airline) is { } plugin ? plugin.TroubleOf(typeof(IAirline), typeof(IAirlinePages)) ?? plugin.Off : "Your airline's plugin is missing.";

    /// <summary>Where an airline of the pilot's is.</summary>
    private WayPoint.Core.Setup.AirlineSite? SiteOf(string? airline) => _plans?.Setup.Of(airline).Site;

    /// <summary>The one gate for reading it: the pilot's switch for the airline.</summary>
    private bool ReadsAirline => _plans is { } plans && AirlinePages.Automatic(plans.Setup.Of(PilotsAirline));

    private BookingSite? AirlineToRead() => SiteOf(PilotsAirline) is { } airline ? BookingSite.For(airline, PilotsAirline) : null;

    /// <param name="forLook">The look a press on Dispatch began: the one reading that needs no switch.</param>
    /// <param name="standing">One of the two looks at the booking while its flight is open: only the one that is due passes.</param>
    /// <summary>Reading is refused with the switch off, while a flight or the airline's window is open, and while wayPoint jumpseats.</summary>
    private ListsResult MayRead(FlightSession session, out BookingSite site, bool forLook = false, bool standing = false)
    {
        site = null!;
        if (AirlineOff is not null) return ListsResult.NotInUse;
        if (_plans is not { Lists: not null } || !(ReadsAirline || forLook) || AirlineToRead() is not { } airline) return ListsResult.SetupNeeded;
        site = airline;
        if (!session.CanStart && !(standing && session.StandingDue() is not null)) return ListsResult.FlightOpen;
        if (_plans.Booking?.Busy == true) return ListsResult.WindowOpen;
        return Jumpseating ? ListsResult.Jumpseating : ListsResult.Ok;
    }

    /// <summary>A check or a sign-in has its own window there: it goes only for a reading that opens one.</summary>
    private void TakeAirlineWindow()
    {
        StopSignIn(PilotsAirline);
        LeaveJumpseat();
        AfterVisit();
        if (_plans!.Events is not { HasWindow: true } events) return;
        // Read after this one instead.
        (_eventsDue, _eventsAgain) = (true, events.Stop());
    }

    /// <returns>Held: why they can't be read again now and from when they can. With none read yet the view says it.</returns>
    public Task<(ListsResult Result, OutsideHold? Held)> ReadListsAsync(bool again) => Command<(ListsResult, OutsideHold?)>((s, _) =>
    {
        AfterVisit();
        var result = MayRead(s, out var site);
        _flyAsked |= !again && result == ListsResult.Ok;
        // A reading would close their window, and only the pilot's press may do that.
        if (result == ListsResult.Ok && !again && PilotThere)
        {
            _readDue = true;
            return (result, null);
        }
        // A jumpseat is done only once a reading says where it went: that one always may, and so may one its words ask the pilot for.
        var needed = _pressed is not null || _jumpseat?.At is JumpseatAt.Refused or JumpseatAt.Unknown or JumpseatAt.Several or JumpseatAt.BookingOpen
            or JumpseatAt.NoButton or JumpseatAt.UnknownPage or JumpseatAt.NoWindow;
        return result == ListsResult.Ok && _plans!.Lists!.Read(site, again, TakeAirlineWindow, needed: needed) is { } held
            ? (ListsResult.TooEarly, held) : (result, null);
    });

    public Task<ListsResult> ReadFleetAsync(RowKey flight, string? version) => Command((s, _) =>
    {
        if (_plans?.Lists is not { } lists) return ListsResult.SetupNeeded;
        if (lists.View.Version != version || lists.Find(flight) is null) return ListsResult.ListsChanged;
        var result = MayRead(s, out var site);
        if (result == ListsResult.Ok) lists.ReadAircraft(site, flight, TakeAirlineWindow);
        return result;
    });

    /// <summary>After each work item: what a fault of the airline's site kept from being read is read again, as long as somebody sees wayPoint and no flight is open.</summary>
    private void ReadAfterFault(FlightSession s)
    {
        if (_plans?.Lists is not { } lists || !lists.FaultOver(out var flight) || _standing is not null || SignInOpen || PilotThere || !_hub.Watched
            || MayRead(s, out var site, forLook: s.Looks) != ListsResult.Ok) return;
        if (flight is null) s.LookHeld(lists.Read(site, again: true, TakeAirlineWindow, quiet: true)?.At);
        else lists.ReadAircraft(site, flight, TakeAirlineWindow);
    }

    /// <summary>"Change airline": the window shows the choice page; the flights are read again after.</summary>
    public Task<ListsResult> ChooseAirlineAsync() => Command((s, _) =>
    {
        if (!Acts) return _hasHand ? ListsResult.HeldByEmergency : ListsResult.OtherHasHand;
        var result = MayRead(s, out var site);
        if (result != ListsResult.Ok) return result;
        LeaveAirline(s);
        _plans!.Lists!.Happened();
        DropKept();
        _plans.Lists.Choose(site, TakeAirlineWindow);
        return result;
    });

    /// <summary>"Open the NOTAMs": the window for the pilot to read them in. wayPoint opens, marks and confirms none.</summary>
    public Task<ListsResult> ShowNoticesAsync() => Command((s, _) =>
    {
        if (_jumpseat?.At == JumpseatAt.NoticesFirst && _plans?.Jumpseat?.Show() == true) return ListsResult.Ok;
        var result = MayRead(s, out var site, forLook: s.Looks);
        if (result != ListsResult.Ok) return result;
        if (_plans!.Lists!.Switching) return ListsResult.Switching;
        _plans.Lists.ShowNotices(site, TakeAirlineWindow);
        return result;
    });

    /// <summary>
    /// Switches the site to another of the pilot's airlines, as Account or Fly listed it. Refused as any reading is, while a switch
    /// runs or the pilot looks at the window of a reading, and when the airline is not held as it was shown. The window itself
    /// refuses with a booking open.
    /// </summary>
    public Task<ListsResult> SwitchAirlineAsync(string id, string name) => Command((s, _) =>
    {
        if (!Acts) return _hasHand ? ListsResult.HeldByEmergency : ListsResult.OtherHasHand;
        var result = MayRead(s, out var site);
        if (result != ListsResult.Ok) return result;
        if (_plans!.Lists is not { } lists) return ListsResult.SetupNeeded;
        // One switch at a time, and never one that cuts short a window the pilot is looking at.
        if (lists.Switching) return ListsResult.Switching;
        if (lists.Shown) return ListsResult.WindowOpen;
        if (!lists.Holds(id, name)) return ListsResult.AirlinesChanged;
        var host = site.Start.Host;
        // The window frees the site's one window; what is said of a jumpseat goes only once a press was made.
        lists.Switch(site, id, TakeAirlineWindow, at => _work.Writer.TryWrite((session, _) => Switched(session, host, at)), () => MaySwitchAsync(host),
            () => ReadsAirline);
        return result;
    });

    /// <summary>The airline's address a switch was allowed its press at, until the page has it or the switch is over.</summary>
    private string? _switchYes;

    /// <summary>What the pilot's press was judged by, right before the one press on the airline's card and after each work item until it is made.</summary>
    private bool StillSwitches(FlightSession session, string host) => MayRead(session, out var site) == ListsResult.Ok
        && _plans!.Lists!.Switching && string.Equals(site.Start.Host, host, StringComparison.OrdinalIgnoreCase);

    private async Task<bool> MaySwitchAsync(string host)
    {
        try
        {
            return await Command((s, _) =>
            {
                if (!StillSwitches(s, host)) return false;
                _switchYes = host;
                return true;
            });
        }
        catch (OperationCanceledException) { return false; }
    }

    private void EndSwitch()
    {
        if (_switchYes is not { } host || StillSwitches(_session, host)) return;
        _switchYes = null;
        _plans?.Lists?.TakeBackSwitch();
    }

    /// <summary>
    /// After a press: a jumpseat pressed at the old airline is no more this one's, the airport the old airline had the pilot at
    /// is not this one's, and its events are read again. A switch refused before the press leaves all of it as it was.
    /// </summary>
    private void Switched(FlightSession session, string host, AirlineSwitchAt at)
    {
        if (at is not (AirlineSwitchAt.Done or AirlineSwitchAt.NotConfirmed) || _plans is not { } plans) return;
        LeaveAirline(session);
        if (SiteOf(PilotsAirline) is { } airline && string.Equals(airline.Host, host, StringComparison.OrdinalIgnoreCase))
        {
            session.AirlineAirportSeen(null);
            plans.AirlineAirport?.Save(airline, null);
            DropKept();
        }
        _eventsDue = true;
    }

    /// <summary>Waiting for the flights to be read first is part of the reading, and so is what they wait for.</summary>
    public WayPoint.Core.Events.AirlineEventsView? EventsView => _plans?.Events?.View is not { } view ? null
        : (_eventsDue && _plans.Lists is { Busy: true } lists ? view with { At = Said(lists.Told), Limit = null, LimitSeconds = null } : view).With(AirlineOff);

    private static EventsAt Said(ListsAt at) => at switch
    {
        ListsAt.SignedOut => EventsAt.SignedOut,
        ListsAt.ChooseAirline => EventsAt.ChooseAirline,
        ListsAt.RobotCheck => EventsAt.RobotCheck,
        ListsAt.Unreadable => EventsAt.Unreadable,
        ListsAt.NoticesFirst => EventsAt.NoticesFirst,
        ListsAt.NoAnswer => EventsAt.NoAnswer,
        ListsAt.NoWindow => EventsAt.NoWindow,
        ListsAt.Limited => EventsAt.Limited,
        _ => EventsAt.Reading,
    };

    /// <summary>
    /// The airline's events, when the pilot opens the panel, or with <paramref name="again"/> presses. No window of the pilot's
    /// or of the booking is closed for them, and no sign-in is opened.
    /// </summary>
    public Task<(ListsResult Result, OutsideHold? Held)> ReadEventsAsync(bool again) => Command<(ListsResult, OutsideHold?)>((s, _) =>
    {
        var result = MayRead(s, out var site);
        if (result == ListsResult.Ok && _plans!.Jumpseat?.Left == true) return (ListsResult.WindowOpen, null);
        if (result != ListsResult.Ok) return (result, null);
        if (_plans is not { Events: { } events, Lists: { } lists } plans) return (ListsResult.SetupNeeded, null);
        if (SignInOpen) return (ListsResult.WindowOpen, null);
        if (again && lists is { Busy: true, Told: ListsAt.Unreadable })
        {
            if (lists.Shown) return (ListsResult.WindowOpen, null);
            // The pilot put the page away that the flights stopped at: nothing more comes of it.
            lists.Stop();
        }
        if (!lists.Busy) return events.Read(site, again) is { } held ? (ListsResult.TooEarly, held) : (ListsResult.Ok, null);
        // After the flights, in the one window the site has; what they wait for is what the view says.
        if (again || !events.Fresh) (_eventsDue, _eventsAgain) = (true, _eventsAgain || again);
        return (ListsResult.Ok, null);
    });

    /// <summary>
    /// The airline's events are also read once after each reading of its flights, while nothing else works on the site. A
    /// sign-in is never asked for here.
    /// </summary>
    private void ReadEvents(FlightSession session)
    {
        if (!_eventsDue || _plans is not { Events: { } events, Lists: { Busy: false } lists }) return;
        var again = _eventsAgain;
        // Now or not at all: nothing is read by itself later.
        (_eventsDue, _eventsAgain) = (false, false);
        if (MayRead(session, out var site) != ListsResult.Ok || SignInOpen || lists.Ended == ListsAt.None) return;
        // How the flights stand decides: the aircraft of one of them may have been read last, and their failure is not the events'.
        var at = lists.View.At;
        if (at == ListsAt.Ready) events.Read(site, again);
        else events.NotRead(Said(at), lists.Held);
    }

    public Task<ListsResult> ShowListsAsync() => Command((_, _) =>
        (Jumpseating ? _plans!.Jumpseat!.Show() : _plans?.Lists?.Show() == true) ? ListsResult.Ok : ListsResult.NothingToShow);
}

/// <summary>
/// What a press is answered with. A sentence about the planner or the network names the one of the flight, or without a flight the
/// pilot's; it is asked for once the answer is written, as the many places that refuse a press don't know it.
/// </summary>
internal static class CommandAnswers
{
    /// <summary>202: the reading goes on after the answer. The view says where it stands.</summary>
    internal static IResult ListsAnswer(ListsResult result, SessionWorker worker) => result switch
    {
        ListsResult.Ok => Results.Json(worker.ListsView, Snapshot.Json, statusCode: 202),
        ListsResult.SetupNeeded => Refusal(CommandResult.SetupNeeded),
        ListsResult.FlightOpen => Refusal(CommandResult.FlightOpen),
        ListsResult.ListsChanged => Failure(409, "lists-changed", "The list was read again. Choose the flight once more."),
        ListsResult.AirlinesChanged => Failure(409, "lists-changed", "Your airlines were read again. Choose the airline once more."),
        ListsResult.WindowOpen => Failure(409, "window-open", $"The {worker.AirlineName} window is open. Close it, then press again."),
        ListsResult.Switching => Failure(409, "switch-busy", "wayPoint is still switching the airline. Nothing was changed."),
        ListsResult.NotInUse => Failure(409, "not-in-use", worker.AirlineOff ?? PluginRoutes.NotInUse),
        ListsResult.HeldByEmergency => Refusal(CommandResult.HeldByEmergency),
        ListsResult.OtherHasHand => Refusal(CommandResult.OtherHasHand),
        ListsResult.Jumpseating => Refusal(CommandResult.Jumpseating),
        ListsResult.JumpseatOpen => Failure(409, "jumpseat-open", $"wayPoint does not know yet what the last jumpseat did. Press Check {worker.AirlineName} again first."),
        ListsResult.NoAirport => Failure(409, "no-airport", $"wayPoint must know where {worker.AirlineName} has you first. Press Check {worker.AirlineName} again."),
        _ => Failure(409, "nothing-to-show", "There is nothing to show."),
    };

    /// <summary>The press that reads again. After the flight the page reads by itself.</summary>
    internal static IResult ReadAnswer(ListsResult result, WayPoint.Core.Outside.OutsideHold? held, SessionWorker worker) =>
        held is not null ? TooEarly(held)
        // Nothing is read, and the view says why.
        : result == ListsResult.NotInUse ? Results.Json(worker.ListsView, Snapshot.Json, statusCode: 202)
        : result == ListsResult.FlightOpen ? Failure(409, "flight-open", $"{worker.AirlineName} is read again after this flight.") : ListsAnswer(result, worker);

    /// <param name="tracker">What the flight's tracker is called, where the answer may be about it.</param>
    internal static IResult Told((CommandResult Result, Snapshot Snapshot) answer, string? tracker) =>
        answer.Result == CommandResult.Ok ? Answer(answer) : Refusal(answer.Result, tracker);

    private sealed class Named(int status, string code, Func<(string Airline, string Planner, string Network), string> words) : IResult
    {
        public Task ExecuteAsync(HttpContext context)
        {
            var worker = context.RequestServices.GetRequiredService<SessionWorker>();
            var (planner, network) = worker.RoleNames;
            return Failure(status, code, words((worker.AirlineName, planner, network))).ExecuteAsync(context);
        }
    }

    internal static IResult Refusal(CommandResult result, string? tracker = null) => result switch
    {
        CommandResult.BadCode => Failure(400, "bad-code", "Type a four-letter airport code."),
        CommandResult.SameAirports => new Named(400, "same-airports", on => $"From and To are the same airport. {on.Planner} needs two."),
        CommandResult.BadRegistration => Failure(400, "bad-registration", "Type the registration: letters, digits and a hyphen."),
        CommandResult.BadType => new Named(400, "bad-type", on => $"Choose this aircraft's {on.Planner} type, or type it: 2 to 4 letters or digits."),
        CommandResult.BadCallsign => Failure(400, "bad-callsign", "Type the callsign as 2 to 7 letters and digits, or leave it empty."),
        CommandResult.BadDeparture => Failure(400, "bad-departure", "Type the off-blocks time as hours and minutes, like 10:40."),
        CommandResult.UnknownScenario => Failure(400, "unknown-scenario", "wayPoint can't fly that scenario yet."),
        CommandResult.FlightOpen => Failure(409, "flight-open", "A flight is still open. Finish it, or end it on Fly, under More."),
        CommandResult.OpenedJustNow => Failure(429, "open-too-soon", "wayPoint opened a page on the PC a moment ago. Try again in a few seconds."),
        CommandResult.OtherHasHand => Failure(409, "other-has-hand", "Another wayPoint is at work on this PC. Take over here first."),
        CommandResult.HeldByEmergency => Failure(409, "held-by-emergency", "The emergency is still on. End it first, under More."),
        CommandResult.NoEmergency => Failure(409, "no-emergency", "The aircraft is not under way. Nothing was changed."),
        CommandResult.HandBusy => Failure(409, "hand-busy", "The other wayPoint is pressing, sending or in an emergency. Take over when that is over."),
        CommandResult.HandSilent => Failure(409, "hand-silent", "The other wayPoint doesn't answer. Close it, and this one takes over."),
        CommandResult.BookingBusy => Failure(409, "booking-busy", "wayPoint is still booking. Nothing was changed."),
        CommandResult.FilingBusy => Failure(409, "filing-busy", "wayPoint is still filing your plan. Nothing was changed."),
        CommandResult.Jumpseating => new Named(409, "jumpseating", on => $"wayPoint is jumpseating in {on.Airline}. It takes about a minute."),
        CommandResult.NoFlight => Failure(404, "no-flight", "wayPoint has no such flight."),
        CommandResult.ToolNotFound => Failure(409, "tool-not-found", $"wayPoint can't find {tracker ?? "your tracker"} on this PC. Start it yourself."),
        CommandResult.ToolNotStarted => Failure(409, "tool-not-started", $"{tracker ?? "Your tracker"} didn't start. Start it yourself."),
        CommandResult.ToolHidden => Failure(409, "tool-hidden", $"{tracker ?? "Your tracker"}'s window is hidden: open it from its tray icon."),
        CommandResult.NotCompleted => Failure(409, "not-completed", "The flight is not finished."),
        CommandResult.SetupNeeded => Failure(409, "setup-needed", "Finish setup for this scenario in Settings, Accounts."),
        CommandResult.NoAsk => Failure(404, "no-ask", "wayPoint has no such ask."),
        CommandResult.EndAsked => Failure(409, "end-asked", "One thing first: your last flight is still open. Answer its question on Fly, then press Dispatch again."),
        CommandResult.AnswerFirst => Failure(409, "answer-first", "Answer the question about this flight first. Nothing was changed."),
        CommandResult.AskClosed => Failure(409, "ask-closed", "That ask is already closed."),
        CommandResult.ReadRefused => new Named(409, "read-refused", on => $"wayPoint reads {on.Planner} only when you ask."),
        CommandResult.NotPlanFlight => new Named(409, "not-plan-flight", on => $"This flight has no {on.Planner} plan to work with."),
        CommandResult.NoFilingLink => new Named(409, "no-filing-link", on => $"The plan has no {on.Network} filing link."),
        CommandResult.NotOnlineFlight => new Named(409, "not-online-flight", on => $"The flight plan is checked only before the flight moves, and only on {on.Network}."),
        CommandResult.NotCancellable => Failure(409, "not-cancellable",
            "This flight can't be cancelled: it has left its stand, or wayPoint doesn't know if it has. End it instead."),
        CommandResult.NotOpen => Failure(409, "not-open", "This flight is no longer open. Nothing was changed."),
        CommandResult.BadGoal => Failure(400, "bad-goal", "Choose one or two goals from the list. Nothing was changed."),
        CommandResult.GoalsNotYet => Failure(409, "goals-not-yet", "Goals start after 10 flights on one type, or 20 in all."),
        CommandResult.CoachingChanged => Failure(409, "coaching-changed",
            "Your goals have changed since this page showed them. Nothing was saved: check them and try again."),
        CommandResult.BadTopic => Failure(400, "bad-topic", "wayPoint doesn't know that note. Nothing was changed."),
        CommandResult.UnknownAnswer => Failure(404, "unknown-answer", "wayPoint doesn't know that question."),
        CommandResult.AnswerNotYet => Failure(409, "answer-not-yet", "That question has no answer yet. Nothing was changed."),
        CommandResult.UnknownType => Failure(400, "unknown-type", "None of your flights is on that aircraft type."),
        CommandResult.UnknownSet => Failure(400, "unknown-set", "wayPoint can't show these flights."),
        CommandResult.UnknownChoice => Failure(400, "unknown-choice", "wayPoint can't answer that question this way."),
        CommandResult.UnknownCount => Failure(400, "unknown-count", "wayPoint shows 10, 20 or 50 approaches."),
        CommandResult.ClosingOver => Failure(409, "closing-over", "That wait is over. Nothing was changed."),
        CommandResult.ReportOpen => Failure(409, "report-open", $"The {tracker ?? "flight"} report was not seen as sent. Nothing was changed."),
        CommandResult.ReportYours => Failure(409, "report-yours", $"wayPoint can't press it now. Send it in {tracker ?? "your tracker"}."),
        CommandResult.ReportGoes => Failure(409, "report-goes", $"wayPoint is sending the report in {tracker ?? "your tracker"}. Nothing was changed."),
        CommandResult.TrackerOver => Failure(409, WayPoint.Plugins.ProgramNames.CountdownOver, $"That wait is over. Look in {tracker ?? "your tracker"}."),
        CommandResult.AwayOver => Failure(409, "away-over", "That no longer applies. Look at the flight page."),
        CommandResult.GoingOver => Failure(409, "going-over", "That no longer applies. Look at the flight page."),
        CommandResult.NotOnline => new Named(409, "not-online", on => $"{on.Network} doesn't show you online now."),
        CommandResult.NothingHeld => Failure(409, "nothing-held", "No app is waiting for that any more. Nothing was started."),
        CommandResult.NoticeOver => Failure(409, "notice-over", "That question is over. Nothing was started."),
        CommandResult.UnknownSite => Failure(400, "unknown-site", "wayPoint doesn't know that site."),
        CommandResult.PluginOff => Failure(409, "plugin-off", "Switch it on in Settings, Plugins first."),
        CommandResult.FilingOff => Failure(409, "filing-off", "Switch filing on in Flows first."),
        CommandResult.SwitchOff => Failure(409, "switch-off", "Add it in Settings, Accounts first."),
        CommandResult.NotInterrupted => Failure(409, "not-interrupted", "This flight is no longer waiting for an answer."),
        CommandResult.QuestionChanged => Failure(409, "question-changed",
            "What this answer does has changed. Nothing was done: read it again."),
        _ => Failure(503, "store-unavailable", "wayPoint can't save the flight. Nothing was changed."),
    };
}
