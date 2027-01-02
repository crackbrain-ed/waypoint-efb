using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>
/// Wires the jumpseat to the session's channel. A press is written down before it is made, and stands until a reading of the
/// flights begun after it says where the airline has the pilot: until then there is no second one.
/// </summary>
public sealed partial class SessionWorker
{
    /// <summary>Used on the session's channel only, as all of this.</summary>
    private JumpseatView? _jumpseat;
    private JumpseatPress? _pressed;
    /// <summary>The airline a press was allowed at, until the page has it or the window is gone.</summary>
    private string? _jumpseatYes;
    /// <summary>The pilot's username where it was pressed. In memory only, and never said: after a restart it is not known.</summary>
    private string? _pressedAs;
    /// <summary>The reading held when it was pressed, by when it began: no reading runs during a jumpseat, so any other began after it.</summary>
    private DateTimeOffset? _readBefore;
    /// <summary>What the page said to the press, in memory only.</summary>
    private bool _proven;
    private string? _refusal;
    /// <summary>The flights are read because of what is said: that reading does not take the words away.</summary>
    private bool _keepWords;

    private bool Jumpseating => _plans?.Jumpseat?.Busy == true;

    private void WireJumpseat()
    {
        // An empty piece of work: what waits for that window is looked at after each.
        if (_plans!.Jumpseat is { } window) window.Gone = () => _work.Writer.TryWrite((_, _) => { });
        _pressed = _plans.JumpseatPress?.Load();
        ForgetJumpseat(false);
        if (_pressed is { } press) Say(_session, new(JumpseatAt.Unknown, press.Icao));
    }

    private void Say(FlightSession session, JumpseatView? view, DateTimeOffset? pressed = null)
    {
        var before = session.LastMoved;
        session.JumpseatSeen(_jumpseat = view, pressed ?? _pressed?.At);
        if (session.LastMoved != before && session.AirlineAirport is { } airport && SiteOf(PilotsAirline) is { } airline) _plans!.AirlineAirport?.Save(airline, airport, session.LastMoved);
    }

    /// <summary>The result is known, or the airline is another one.</summary>
    private void DropPress()
    {
        (_pressed, _pressedAs) = (null, null);
        _plans!.JumpseatPress?.Clear();
    }

    /// <summary>One window per site: the one left open for the pilot goes. One at work stays.</summary>
    private void LeaveJumpseat() => _plans?.Jumpseat?.Leave();

    /// <summary>The pilot opens the site at another airline: its readings say nothing of a jumpseat at the last one.</summary>
    private void LeaveAirline(FlightSession session)
    {
        if (_pressed is null) return;
        DropPress();
        Say(session, null);
    }

    /// <summary>A flight starts: what the last jumpseat did is over, unless it is still not known.</summary>
    private void FlightAfterJumpseat(FlightSession session)
    {
        if (_pressed is null) Say(session, null);
    }

    /// <summary>
    /// After the setup changed. A jumpseat that was pressed is left to end by itself; one that was only allowed its press, and
    /// written down for it, is taken back with what was written.
    /// </summary>
    private void ForgetJumpseat(bool another)
    {
        if (_pressed is not null && (another || !ReadsAirline) && _plans?.Jumpseat?.StopUnpressed() == true)
        {
            GiveJumpseatTurnBack();
            DropPress();
            Say(_session, null);
            return;
        }
        if (_pressed is { } press && SiteOf(PilotsAirline) is { } airline && !string.Equals(press.Host, airline.Host, StringComparison.OrdinalIgnoreCase))
        {
            DropPress();
            Say(_session, null);
        }
        else if (_pressed is null && (another || !ReadsAirline))
        {
            _plans?.Jumpseat?.Stop();
            Say(_session, null);
        }
    }

    /// <param name="notThrough">The pilot looked at the site, which says no airport: the last one did nothing.</param>
    public Task<ListsResult> JumpseatAsync(string icao, bool notThrough) => Command((s, _) =>
    {
        // The pilot's own answer opens no page, so the window they looked in may still be there.
        if (notThrough)
        {
            if (_pressed?.Icao != icao || _jumpseat is not { At: JumpseatAt.NoAirport }) return ListsResult.NothingToShow;
            DropPress();
            Say(s, null);
            return ListsResult.Ok;
        }
        if (!Acts) return _hasHand ? ListsResult.HeldByEmergency : ListsResult.OtherHasHand;
        var result = MayRead(s, out var site);
        if (result != ListsResult.Ok) return result;
        if (_plans is not { Jumpseat: { } window, Lists: { } lists } plans || s.Site.JumpseatSite is not { } moves) return ListsResult.SetupNeeded;
        if (_pressed is not null) return ListsResult.JumpseatOpen;
        if (lists.View is not { At: ListsAt.Ready, From: { } from } || from == icao) return ListsResult.NoAirport;
        if ((plans.Outside?.Until(moves) ?? window.Until(site)) is { } limited) Say(s, Limited(icao, limited));
        else
        {
            StopReading();
            StopSignIn(PilotsAirline);
            (_proven, _refusal, _keepWords) = (false, null, false);
            Say(s, new(JumpseatAt.Working, icao));
            JumpseatAsk ask = new(icao, from, lists.Pilot);
            window.Begin(site, ask, new JumpseatTold(this, ask, site.Start.Host));
        }
        return ListsResult.Ok;
    });

    /// <summary>
    /// After each work item: a jumpseat that was allowed its press and has not made it is judged once more. Taken back, it was never
    /// made, and what was written down for it goes.
    /// </summary>
    private void EndJumpseat()
    {
        if (_jumpseatYes is not { } host || _plans is not { Jumpseat: { } window }) return;
        if (Jumpseating && ReadsAirline && _session.CanStart
            && string.Equals(SiteOf(PilotsAirline)!.Host, host, StringComparison.OrdinalIgnoreCase)) return;
        _jumpseatYes = null;
        if (_pressed is null || !window.StopUnpressed()) return;
        GiveJumpseatTurnBack();
        DropPress();
        Say(_session, null);
    }

    /// <summary>Its press was allowed and never went to the page.</summary>
    private void GiveJumpseatTurnBack()
    {
        if (_session.Site.JumpseatSite is { } moves) _plans?.Outside?.GiveBack(moves);
    }

    private static JumpseatView Limited(string icao, OutsideHold held) => new(JumpseatAt.Limited, icao) { Says = held.Words, Until = held.At };

    /// <summary>Right before the click: still this airline, and the press written down.</summary>
    private bool MayJumpseat(FlightSession session, JumpseatAsk ask, string host)
    {
        var icao = ask.Icao;
        var plans = _plans!;
        // Its window went while this was asked: how it ended comes next and says why.
        if (plans.Jumpseat?.Ending == true) return false;
        JumpseatView? no = null;
        if (ReadsAirline && session.CanStart && _pressed is null && Jumpseating && session.Site.JumpseatSite is { } moves
            && string.Equals(SiteOf(PilotsAirline)!.Host, host, StringComparison.OrdinalIgnoreCase))
        {
            if (plans.Outside?.Until(moves) is { } held) no = Limited(icao, held);
            else
            {
                JumpseatPress press = new(host, icao, plans.Clock.GetUtcNow());
                if (plans.JumpseatPress?.Save(press) == true)
                {
                    (_pressed, _pressedAs, _readBefore) = (press, ask.Pilot, plans.Lists?.Began);
                    plans.Outside?.Take(moves);
                    _jumpseatYes = host;
                    return true;
                }
                no = new(JumpseatAt.NotSaved, icao);
            }
        }
        plans.Jumpseat?.Stop();
        Say(session, no);
        return false;
    }

    private void JumpseatOver(FlightSession session, JumpseatAsk ask, string host, JumpseatOver over)
    {
        // First: the reading that follows is refused while it counts as busy.
        _plans?.Jumpseat?.Took(ask);
        Visit();
        var icao = ask.Icao;
        if (!over.Pressed)
        {
            if (over.At == JumpseatAt.NotPressed) GiveJumpseatTurnBack();
            // The script said itself that it did not click, or never got the press.
            if (_pressed?.Icao == icao) DropPress();
            Say(session, over.At == JumpseatAt.Working ? null : over.At == JumpseatAt.Limited && MayRead(session, out var its) == ListsResult.Ok && _plans?.Jumpseat?.Until(its) is { } held ? Limited(icao, held) : new(over.At, icao)
            {
                Says = over.Found is { } found ? $"{AirlineName} has you at {found}, not {ask.From}, so wayPoint pressed nothing." : null,
            });
            if (over.At is not (JumpseatAt.AlreadyThere or JumpseatAt.Elsewhere or JumpseatAt.OtherAirline or JumpseatAt.OpenedAnew) || MayRead(session, out var there) != ListsResult.Ok) return;
            _keepWords = true;
            _plans!.Lists!.Read(there, again: true, TakeAirlineWindow, needed: true);
            return;
        }
        // Another airline meanwhile: nothing of it is said.
        if (_pressed is not { } press || press.Icao != icao || press.Host != host) return;
        (_proven, _refusal) = (over.Proof, over.Message);
        if (MayRead(session, out var site) != ListsResult.Ok)
        {
            Say(session, new(JumpseatAt.Unknown, icao));
            return;
        }
        Say(session, new(over.At, icao));
        _plans!.Lists!.Read(site, again: true, TakeAirlineWindow, needed: true);
    }

    /// <summary>What a reading of the flights says of the jumpseat. Only one made after the press counts.</summary>
    private void JumpseatRead(FlightSession session, AirlineListsView view)
    {
        if (Jumpseating) return;
        if (_pressed is not { } press)
        {
            // Read anew: what was said of the last one is over.
            if (view.At != ListsAt.Ready || _plans!.Lists!.Began == _flightsRead || _jumpseat is null) return;
            if (!_keepWords) Say(session, null);
            _keepWords = false;
            return;
        }
        if (!string.Equals(SiteOf(PilotsAirline)?.Host, press.Host, StringComparison.OrdinalIgnoreCase)) return;
        if (view.At == ListsAt.Ready && _plans!.Lists!.Began != _readBefore) Say(session, Result(session, press, view.From), press.At);
        else if (view.At == ListsAt.Reading) Say(session, _jumpseat is { At: JumpseatAt.NoAnswer } said ? said : new(JumpseatAt.Reading, press.Icao));
        else Say(session, new(view.At switch
        {
            // The window of the reading waits for the pilot.
            ListsAt.SignedOut => JumpseatAt.SignedOut,
            ListsAt.ChooseAirline => JumpseatAt.ChooseAirline,
            ListsAt.RobotCheck => JumpseatAt.RobotCheck,
            _ => JumpseatAt.Unknown,
        }, press.Icao) { Says = view.Limit });
    }

    private JumpseatView Result(FlightSession session, JumpseatPress press, string? from)
    {
        var plans = _plans!;
        // Another airline's list says nothing of it, nor one that does not say whose it is.
        if (_pressedAs is { } pilot && plans.Lists!.Pilot != pilot)
            return new(JumpseatAt.Unknown, press.Icao) { Says = $"{AirlineName} is open at another airline, or wayPoint doesn't know which." };
        var restarted = _pressedAs is null;
        if (from is null && !_proven) return new(JumpseatAt.NoAirport, press.Icao);
        DropPress();
        // No airport in the list, but the page itself named it twice after the press.
        if (from is null) AirportSeen(session, press.Icao, press.Host, plans.Clock.GetUtcNow());
        // After a restart nobody knows whose reading it is: only where it has the pilot is said.
        if (restarted) return new(JumpseatAt.Elsewhere, press.Icao) { Says = $"{AirlineName} has you at {from}{(from == press.Icao ? "" : $", not {press.Icao}")}." };
        if (from is null || from == press.Icao) return new(JumpseatAt.Done, press.Icao);
        var until = session.Site.JumpseatSite is { } moves ? plans.Outside?.Until(moves)?.At : null;
        return _refusal is { } says ? new(JumpseatAt.Refused, press.Icao) { Says = says, Until = until } : new(JumpseatAt.NotDone, press.Icao) { Until = until };
    }

    private sealed class JumpseatTold(SessionWorker worker, JumpseatAsk ask, string host) : IJumpseatTold
    {
        public void Step(JumpseatAt at) => Stands(new(at, ask.Icao));

        public void Notices(int? unread) => Stands(new(JumpseatAt.NoticesFirst, ask.Icao) { Notices = unread });

        private void Stands(JumpseatView view) => worker._work.Writer.TryWrite((s, _) =>
        {
            if (worker.Jumpseating && worker._jumpseat?.Icao == ask.Icao) worker.Say(s, view);
        });

        public async Task<bool> MayPressAsync()
        {
            try { return await worker.Command((s, _) => worker.MayJumpseat(s, ask, host)); }
            catch (OperationCanceledException) { return false; }
        }

        public bool SwitchedOn => worker.ReadsAirline;

        public void Over(JumpseatOver over) => worker._work.Writer.TryWrite((s, _) => worker.JumpseatOver(s, ask, host, over));
    }
}
