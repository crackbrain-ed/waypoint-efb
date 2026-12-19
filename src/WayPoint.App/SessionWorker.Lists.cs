using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Pages;
using WayPoint.Core.Session;

namespace WayPoint.App;

public enum ListsResult { Ok, SetupNeeded, FlightOpen, ListsChanged, NothingToShow }

/// <summary>Wires the reading of the airline's lists to the session's channel. One window per site.</summary>
public sealed partial class SessionWorker
{
    /// <summary>The reading of the flights seen last, and whether the events that belong to it are still to be read.</summary>
    private DateTimeOffset? _flightsRead;
    private bool _eventsDue;

    private void WireLists()
    {
        if (_plans is not { Lists: { } lists } plans) return;
        // The view is read on the channel, so an older one never follows a newer one.
        lists.Changed = () => _work.Writer.TryWrite((s, _) =>
        {
            var view = lists.View;
            s.ListsSeen(new(view.Version, view.At) { Airline = view.Airline });
            if (view.At != ListsAt.Ready || view.ReadAt is not { } at) return;
            if (view.ReadAt != _flightsRead)
            {
                (_flightsRead, _eventsDue) = (at, true);
                if (view.From is { } icao && plans.Setup.Settings.Airline is { } airline) AirportSeen(s, icao, airline.Host, at);
            }
            ReadEvents(s);
        });
        var first = lists.View;
        _session.ListsSeen(new(first.Version, first.At) { Airline = first.Airline });
    }

    public AirlineListsView? ListsView => _plans?.Lists?.View;

    private BookingSite? AirlineToRead() => _plans!.Setup.Settings.Airline is { } airline ? BookingSite.For(airline) : null;

    /// <summary>Reading is refused with the switch off, while a flight is open and while the booking window is.</summary>
    private ListsResult MayRead(FlightSession session, out BookingSite site)
    {
        site = null!;
        if (_plans is not { Lists: not null } plans || !AirlinePages.Automatic(plans.Setup.Settings) || AirlineToRead() is not { } airline) return ListsResult.SetupNeeded;
        site = airline;
        if (!session.CanStart || _plans.Booking?.Busy == true) return ListsResult.FlightOpen;
        return ListsResult.Ok;
    }

    /// <summary>A check or a sign-in has its own window there: it goes only for a reading that opens one.</summary>
    private void TakeVamsysWindow()
    {
        _plans!.Sessions?.Stop(SessionSite.Vamsys);
        if (_plans.Events is not { Busy: true } events) return;
        // Read after this one instead.
        _eventsDue = true;
        events.Stop();
    }

    public Task<ListsResult> ReadListsAsync(bool again) => Command((s, _) =>
    {
        var result = MayRead(s, out var site);
        if (result == ListsResult.Ok) _plans!.Lists!.Read(site, again, TakeVamsysWindow);
        return result;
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
        if (result == ListsResult.Ok) _plans!.Lists!.Choose(site, TakeVamsysWindow);
        return result;
    });

    public WayPoint.Core.Events.AirlineEventsView? EventsView => _plans?.Events?.View;

    /// <summary>
    /// The airline's events belong to a reading of its flights, which the pilot's press or choice made: they are read once
    /// after it, while nothing else works on vAMSYS. A sign-in is never asked for here.
    /// </summary>
    private void ReadEvents(FlightSession session)
    {
        if (!_eventsDue || _plans is not { Events: { } events, Lists: { Busy: false } } || MayRead(session, out var site) != ListsResult.Ok) return;
        _eventsDue = false;
        events.Read(site);
    }

    public Task<ListsResult> ShowListsAsync() => Command((_, _) =>
        _plans?.Lists?.Show() == true ? ListsResult.Ok : ListsResult.NothingToShow);
}
