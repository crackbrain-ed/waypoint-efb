using WayPoint.Core.Insights;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>The one flight Fly may fill in next. Everything is worked out of what is read already: nothing is asked for.</summary>
public sealed partial class FlightSession
{
    /// <summary>A snapshot reads no more flights than this by itself: the sim's samples wait behind it.</summary>
    private const int ReadForSuggestion = 5;
    /// <summary>Counts each time the logbook or what stands beside it changed.</summary>
    private int _logbookVersion;
    private ((int Book, int Logbook, int Airports) At, OwnFlights Own, string? Booking)? _ownFlights;
    private (OwnFlights Own, PlacesFlown Places, (double, double)? Sim, FlyNextView View)? _flyNext;

    /// <summary>Null while a flight is open or its debrief still stands.</summary>
    private SuggestionView? SuggestionNow(DateTimeOffset now)
    {
        if (!CanStart || OpenToChange is not null) return null;
        var (own, booking) = OwnFlightsNow();
        return Suggestion.Of(new(FlyNextNow(own, now), own, _airlineSeen, OpenIsFlown(own, booking), Looks || UnflownPlan(own.Rows) is not null, MovedNow), Places);
    }

    private Moved? MovedNow => _moving is { } since ? new(null, since) : _moved;

    /// <summary>The airport the next flight leaves from, for the flights kept for it. Null: not known, or a flight is open.</summary>
    public string? StandsAt(DateTimeOffset now)
    {
        if (!CanStart) return null;
        var (own, _) = OwnFlightsNow();
        var next = FlyNextNow(own, now);
        if (Suggestion.Here(new(next, own, null, false, false, MovedNow)) is { } here) return here;
        if (MovedNow is not null) return null;
        // Where the last flight ended is known before the whole logbook is read. With no flight the airline's word is all there is.
        return next.Stand.Reason switch { "reading" => _arrival, "noFlight" => _airlineAirport?.Icao, _ => null };
    }

    /// <summary>A flight ended or was cancelled after it, or the pilot took a jumpseat.</summary>
    public bool HappenedSince(DateTimeOffset at)
    {
        if (MovedNow?.At > at) return true;
        try { return _recorder.Store.LoadNewest(_source, 5).Any(f => (f.EndedAt ?? f.StartedAt) > at) || _recorder.Store.LoadCancelled().Any(c => c.At > at); }
        catch (StoreException) { return true; }
    }

    private (int Book, int Logbook, int Airports) OwnFlightsAt => (_bookVersion, _logbookVersion, _airportsRead);
    private static readonly OwnFlights OwnUnread = new([], 0, 1, [], []);

    private (OwnFlights Own, string? Booking) OwnFlightsNow()
    {
        ReadLogbook();
        if (_ownFlights is { } held && held.At == OwnFlightsAt) return (held.Own, held.Booking);
        var (own, booking) = (OwnUnread, (string?)null);
        try
        {
            var store = _recorder.Store;
            // A larger book is read beside the session, and comes whole.
            if (!_bookWhole && store.LoadCompleted(_source).Count > ReadForSuggestion) own = new([], 1, 0, [], []);
            else
            {
                // No day of it is told, so the zone is of no matter.
                var (rows, completed, unread) = WholeBook(TimeZoneInfo.Utc, ScoreDraft.Current);
                own = new(BookRow.Counted(rows), unread, completed - rows.Count - unread, store.LoadCutOff(_source), ImportedHistory.Counted(store.LoadImported(_source), rows, TimeZoneInfo.Utc));
                if (own.Rows.Count > 0) booking = store.Load(own.Rows[^1].Flight.Id)?.State.Booking?.Number;
            }
        }
        catch (StoreException) { (own, booking) = (OwnUnread, null); }
        _ownFlights = (OwnFlightsAt, own, booking);
        return (own, booking);
    }

    private FlyNextView FlyNextNow(OwnFlights own, DateTimeOffset now)
    {
        // A sim that fell silent or closed left the aircraft where it was last seen.
        var tells = SimTells(StateAt(now));
        var sim = tells ? _standing : _nearSim is not null ? _nearScan?.At : null;
        if (tells && sim is null) return new(new(null, true, "simUnsure", null), [], own.ToCome);
        // To about 100 m: the sim's place trembles at the stand.
        (double, double)? about = sim is { } at ? (Math.Round(at.Lat, 3), Math.Round(at.Lon, 3)) : null;
        if (_flyNext is { } held && ReferenceEquals(held.Own, own) && ReferenceEquals(held.Places, Places) && held.Sim == about) return held.View;
        if (sim is { } here) Places.At(here.Lat, here.Lon, NearSim(here));
        var view = FlyNext.Of(own, Places, sim);
        _flyNext = (own, Places, about, view);
        return view;
    }

    /// <summary>The booking of the flight flown last stays open at the airline until its report is in. Where a number is not known, its route tells it.</summary>
    private bool OpenIsFlown(OwnFlights own, string? booking)
    {
        if (Open is not { } open) return false;
        if (FlownBooking() is not null) return true;
        if (own.Rows.Count == 0 || own.Rows[^1].Flight is not { On.Booked: true } last) return false;
        return booking is not null && _airlineSeen?.Mark?.Number is { } number ? number == booking
            : open is { From: { } from, To: { } to } && (from, to) == (last.Departure, last.Destination);
    }
}
