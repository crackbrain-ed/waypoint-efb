using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Events;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Session;

namespace WayPoint.App;

public enum ListsResult { Ok, SetupNeeded, FlightOpen, ListsChanged, AirlinesChanged, NothingToShow, WindowOpen, TooEarly, Jumpseating, JumpseatOpen, NoAirport, Switching }

/// <summary>Wires the reading of the airline's lists to the session's channel. One window per site.</summary>
public sealed partial class SessionWorker
{
    /// <summary>The reading of the flights seen last, by when it was begun, and whether the events that belong to it are still to be read.</summary>
    private DateTimeOffset? _flightsRead;
    private bool _eventsDue;
    /// <summary>The pilot pressed for them, so what is held does not serve.</summary>
    private bool _eventsAgain;

    private void WireLists()
    {
        if (_plans is not { Lists: { } lists } plans) return;
        // The view is read on the channel, so an older one never follows a newer one.
        lists.Changed = () => _work.Writer.TryWrite((s, _) =>
        {
            var view = lists.View;
            JumpseatRead(s, view);
            s.ListsSeen(new(view.Version, view.At) { Airline = view.Airline });
            if (view is { At: ListsAt.Ready, ReadAt: { } at } && lists.Began != _flightsRead)
            {
                (_flightsRead, _eventsDue) = (lists.Began, true);
                if (view.From is { } icao && plans.Setup.Settings.Airline is { } airline) AirportSeen(s, icao, airline.Host, at);
            }
            ReadEvents(s);
        });
        var first = lists.View;
        _session.ListsSeen(new(first.Version, first.At) { Airline = first.Airline });
    }

    public AirlineListsView? ListsView => _plans?.Lists?.View;

    private BookingSite? AirlineToRead() => _plans!.Setup.Settings.Airline is { } airline ? BookingSite.For(airline) : null;

    /// <summary>Reading is refused with the switch off, while a flight or the vAMSYS window is open, and while wayPoint jumpseats.</summary>
    private ListsResult MayRead(FlightSession session, out BookingSite site)
    {
        site = null!;
        if (_plans is not { Lists: not null } plans || !AirlinePages.Automatic(plans.Setup.Settings) || AirlineToRead() is not { } airline) return ListsResult.SetupNeeded;
        site = airline;
        if (!session.CanStart) return ListsResult.FlightOpen;
        if (_plans.Booking?.Busy == true) return ListsResult.WindowOpen;
        return Jumpseating ? ListsResult.Jumpseating : ListsResult.Ok;
    }

    /// <summary>A check or a sign-in has its own window there: it goes only for a reading that opens one.</summary>
    private void TakeVamsysWindow()
    {
        _plans!.Sessions?.Stop(SignInSites.Airline);
        LeaveJumpseat();
        if (_plans.Events is not { Busy: true } events) return;
        // Read after this one instead.
        (_eventsDue, _eventsAgain) = (true, events.Stop());
    }

    /// <returns>Held: why they can't be read again now and from when they can. With none read yet the view says it.</returns>
    public Task<(ListsResult Result, OutsideHold? Held)> ReadListsAsync(bool again) => Command<(ListsResult, OutsideHold?)>((s, _) =>
    {
        var result = MayRead(s, out var site);
        // A jumpseat is done only once a reading says where it went: that one always may, and so may one its words ask the pilot for.
        var needed = _pressed is not null || _jumpseat?.At is JumpseatAt.Refused or JumpseatAt.Unknown or JumpseatAt.Several or JumpseatAt.BookingOpen
            or JumpseatAt.NoButton or JumpseatAt.UnknownPage or JumpseatAt.NoWindow;
        return result == ListsResult.Ok && _plans!.Lists!.Read(site, again, TakeVamsysWindow, needed: needed) is { } held
            ? (ListsResult.TooEarly, held) : (result, null);
    });

    public Task<ListsResult> ReadFleetAsync(RowKey flight, string? version) => Command((s, _) =>
    {
        if (_plans?.Lists is not { } lists) return ListsResult.SetupNeeded;
        if (lists.View.Version != version || lists.Find(flight) is null) return ListsResult.ListsChanged;
        var result = MayRead(s, out var site);
        if (result == ListsResult.Ok) lists.ReadAircraft(site, flight, TakeVamsysWindow);
        return result;
    });

    /// <summary>"Change airline": the window shows the choice page; the flights are read again after.</summary>
    public Task<ListsResult> ChooseAirlineAsync() => Command((s, _) =>
    {
        var result = MayRead(s, out var site);
        if (result != ListsResult.Ok) return result;
        LeaveAirline(s);
        _plans!.Lists!.Choose(site, TakeVamsysWindow);
        return result;
    });

    /// <summary>
    /// Switches vAMSYS to another of the pilot's airlines, as Account or Fly listed it. Refused as any reading is, while a switch
    /// runs or the pilot looks at the window of a reading, and when the airline is not held as it was shown. The window itself
    /// refuses with a booking open.
    /// </summary>
    public Task<ListsResult> SwitchAirlineAsync(string id, string name) => Command((s, _) =>
    {
        var result = MayRead(s, out var site);
        if (result != ListsResult.Ok) return result;
        if (_plans!.Lists is not { } lists) return ListsResult.SetupNeeded;
        // One switch at a time, and never one that cuts short a window the pilot is looking at.
        if (lists.Switching) return ListsResult.Switching;
        if (lists.Shown) return ListsResult.WindowOpen;
        if (!lists.Holds(id, name)) return ListsResult.AirlinesChanged;
        var host = site.Start.Host;
        // The window frees vAMSYS's one window; what is said of a jumpseat goes only once a press was made.
        lists.Switch(site, id, TakeVamsysWindow, at => _work.Writer.TryWrite((session, _) => Switched(session, host, at)));
        return result;
    });

    /// <summary>
    /// After a press: a jumpseat pressed at the old airline is no more this one's, the airport the old airline had the pilot at
    /// is not this one's, and its events are read again. A switch refused before the press leaves all of it as it was.
    /// </summary>
    private void Switched(FlightSession session, string host, AirlineSwitchAt at)
    {
        if (at is not (AirlineSwitchAt.Done or AirlineSwitchAt.NotConfirmed) || _plans is not { } plans) return;
        LeaveAirline(session);
        if (plans.Setup.Settings.Airline is { } airline && string.Equals(airline.Host, host, StringComparison.OrdinalIgnoreCase))
        {
            session.AirlineAirportSeen(null);
            plans.AirlineAirport?.Save(airline, null);
        }
        _eventsDue = true;
    }

    /// <summary>Waiting for the flights to be read first is part of the reading, and so is what they wait for.</summary>
    public WayPoint.Core.Events.AirlineEventsView? EventsView => _plans?.Events?.View is not { } view ? null
        : _eventsDue && _plans.Lists is { Busy: true } lists ? view with { At = Said(lists.Told), Limit = null, LimitSeconds = null } : view;

    private static EventsAt Said(ListsAt at) => at switch
    {
        ListsAt.SignedOut => EventsAt.SignedOut,
        ListsAt.ChooseAirline => EventsAt.ChooseAirline,
        ListsAt.RobotCheck => EventsAt.RobotCheck,
        ListsAt.Unreadable => EventsAt.Unreadable,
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
        if (plans.Sessions?.Busy(SignInSites.Airline) == true) return (ListsResult.WindowOpen, null);
        if (again && lists is { Busy: true, Told: ListsAt.Unreadable })
        {
            if (lists.Shown) return (ListsResult.WindowOpen, null);
            // The pilot put the page away that the flights stopped at: nothing more comes of it.
            lists.Stop();
        }
        if (!lists.Busy) return events.Read(site, again) is { } held ? (ListsResult.TooEarly, held) : (ListsResult.Ok, null);
        // After the flights, in the one window vAMSYS has; what they wait for is what the view says.
        if (again || !events.Fresh) (_eventsDue, _eventsAgain) = (true, _eventsAgain || again);
        return (ListsResult.Ok, null);
    });

    /// <summary>
    /// The airline's events are also read once after each reading of its flights, while nothing else works on vAMSYS. A
    /// sign-in is never asked for here.
    /// </summary>
    private void ReadEvents(FlightSession session)
    {
        if (!_eventsDue || _plans is not { Events: { } events, Lists: { Busy: false } lists }) return;
        var again = _eventsAgain;
        // Now or not at all: nothing is read by itself later.
        (_eventsDue, _eventsAgain) = (false, false);
        if (MayRead(session, out var site) != ListsResult.Ok || _plans.Sessions?.Busy(SignInSites.Airline) == true || lists.Ended == ListsAt.None) return;
        if (lists.Ended == ListsAt.Ready) events.Read(site, again);
        else events.NotRead(Said(lists.Ended), lists.Held);
    }

    public Task<ListsResult> ShowListsAsync() => Command((_, _) =>
        (Jumpseating ? _plans!.Jumpseat!.Show() : _plans?.Lists?.Show() == true) ? ListsResult.Ok : ListsResult.NothingToShow);
}
