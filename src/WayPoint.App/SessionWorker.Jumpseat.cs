using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>
/// Wires the jumpseat to the session's channel. A press is written down before it is made, and stands until a reading of the
/// flights begun after it says where vAMSYS has the pilot: until then there is no second one.
/// </summary>
public sealed partial class SessionWorker
{
    /// <summary>Used on the session's channel only, as all of this.</summary>
    private JumpseatView? _jumpseat;
    private JumpseatPress? _pressed;
    /// <summary>What the page said to the press, in memory only.</summary>
    private bool _proven;
    private string? _refusal;
    /// <summary>The flights are read because vAMSYS had the pilot there already: that reading does not take the words away.</summary>
    private bool _keepWords;

    private bool Jumpseating => _plans?.Jumpseat?.Busy == true;

    private void WireJumpseat()
    {
        _pressed = _plans!.JumpseatPress?.Load();
        ForgetJumpseat(false);
        if (_pressed is { } press) Say(_session, new(JumpseatAt.Unknown, press.Icao));
    }

    private void Say(FlightSession session, JumpseatView? view) => session.JumpseatSeen(_jumpseat = view);

    /// <summary>The result is known, or the airline is another one.</summary>
    private void DropPress()
    {
        _pressed = null;
        _plans!.JumpseatPress?.Clear();
    }

    /// <summary>One window per site: the one left open for the pilot goes. One at work stays.</summary>
    private void LeaveJumpseat()
    {
        if (!Jumpseating) _plans?.Jumpseat?.Stop();
    }

    /// <summary>After the setup changed. A jumpseat that was pressed is left to end by itself.</summary>
    private void ForgetJumpseat(bool another)
    {
        var settings = _plans!.Setup.Settings;
        if (_pressed is { } press && settings.Airline is { } airline && !string.Equals(press.Host, airline.Host, StringComparison.OrdinalIgnoreCase))
        {
            DropPress();
            Say(_session, null);
        }
        else if (_pressed is null && (another || !AirlinePages.Automatic(settings)))
        {
            _plans.Jumpseat?.Stop();
            Say(_session, null);
        }
    }

    /// <param name="notThrough">The pilot looked at vAMSYS, which says no airport: the last one did nothing.</param>
    public Task<ListsResult> JumpseatAsync(string icao, bool notThrough) => Command((s, _) =>
    {
        var result = MayRead(s, out var site);
        if (result != ListsResult.Ok) return result;
        if (_plans is not { Jumpseat: { } window, Lists: { } lists } plans) return ListsResult.SetupNeeded;
        if (notThrough)
        {
            if (_pressed?.Icao != icao || _jumpseat is not { At: JumpseatAt.NoAirport }) return ListsResult.NothingToShow;
            DropPress();
            Say(s, null);
            return ListsResult.Ok;
        }
        if (_pressed is not null) return ListsResult.JumpseatOpen;
        if (lists.View.At != ListsAt.Ready || s.AirlineAirport is not { } at || at.Icao == icao) return ListsResult.NoAirport;
        if (plans.Outside?.Until(OutsideSite.VamsysJumpseat) is { } until)
            Say(s, Limited(icao, OutsideCalls.Words(OutsideSite.VamsysJumpseat, until), until));
        else if (window.Until(site) is { } limited) Say(s, Limited(icao, limited.Words, limited.At));
        else
        {
            StopReading();
            plans.Sessions?.Stop(WayPoint.Core.Pages.SessionSite.Vamsys);
            (_proven, _refusal, _keepWords) = (false, null, false);
            Say(s, new(JumpseatAt.Working, icao));
            window.Begin(site, icao, new JumpseatTold(this, icao, site.Start.Host));
        }
        return ListsResult.Ok;
    });

    private static JumpseatView Limited(string icao, string words, DateTimeOffset until) => new(JumpseatAt.Limited, icao) { Says = words, Until = until };

    /// <summary>Right before the click: still this airline, and the press written down.</summary>
    private bool MayJumpseat(FlightSession session, string icao, string host)
    {
        var plans = _plans!;
        JumpseatView? no = null;
        if (AirlinePages.Automatic(plans.Setup.Settings) && session.CanStart && _pressed is null && Jumpseating
            && string.Equals(plans.Setup.Settings.Airline!.Host, host, StringComparison.OrdinalIgnoreCase))
        {
            if (plans.Outside?.Until(OutsideSite.VamsysJumpseat) is { } until)
                no = Limited(icao, OutsideCalls.Words(OutsideSite.VamsysJumpseat, until), until);
            else
            {
                JumpseatPress press = new(host, icao, plans.Clock.GetUtcNow());
                if (plans.JumpseatPress?.Save(press) == true)
                {
                    _pressed = press;
                    plans.Outside?.Take(OutsideSite.VamsysJumpseat);
                    return true;
                }
                no = new(JumpseatAt.NotSaved, icao);
            }
        }
        plans.Jumpseat?.Stop();
        Say(session, no);
        return false;
    }

    private void JumpseatOver(FlightSession session, string icao, string host, JumpseatOver over)
    {
        if (!over.Pressed)
        {
            // The script said itself that it did not click.
            if (_pressed?.Icao == icao) DropPress();
            Say(session, over.At == JumpseatAt.Working ? null : new(over.At, icao));
            if (over.At != JumpseatAt.AlreadyThere || MayRead(session, out var there) != ListsResult.Ok) return;
            _keepWords = true;
            _plans!.Lists!.Read(there, again: true, TakeVamsysWindow);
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
        _plans!.Lists!.Read(site, again: true, TakeVamsysWindow);
    }

    /// <summary>What a reading of the flights says of the jumpseat. Only one begun after the press counts.</summary>
    private void JumpseatRead(FlightSession session, AirlineListsView view)
    {
        if (Jumpseating) return;
        if (_pressed is not { } press)
        {
            // Read anew: what was said of the last one is over.
            if (view is not { At: ListsAt.Ready, ReadAt: { } at } || at == _flightsRead || _jumpseat is null) return;
            if (!_keepWords) Say(session, null);
            _keepWords = false;
            return;
        }
        if (!string.Equals(_plans!.Setup.Settings.Airline?.Host, press.Host, StringComparison.OrdinalIgnoreCase)) return;
        if (view.At == ListsAt.Ready && _plans.Lists!.Began > press.At) Say(session, Result(session, press, view.From));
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
        if (from is null && !_proven) return new(JumpseatAt.NoAirport, press.Icao);
        DropPress();
        // No airport in the list, but the page itself named it twice after the press.
        if (from is null) AirportSeen(session, press.Icao, press.Host, _plans!.Clock.GetUtcNow());
        if (from is null || from == press.Icao) return new(JumpseatAt.Done, press.Icao);
        return _refusal is { } says ? new(JumpseatAt.Refused, press.Icao) { Says = says }
            : new(JumpseatAt.NotDone, press.Icao) { Until = _plans!.Outside?.Until(OutsideSite.VamsysJumpseat) };
    }

    private sealed class JumpseatTold(SessionWorker worker, string icao, string host) : IJumpseatTold
    {
        public void Step(JumpseatAt at) => worker._work.Writer.TryWrite((s, _) =>
        {
            if (worker.Jumpseating && worker._jumpseat?.Icao == icao) worker.Say(s, new(at, icao));
        });

        public async Task<bool> MayPressAsync()
        {
            try { return await worker.Command((s, _) => worker.MayJumpseat(s, icao, host)); }
            catch (OperationCanceledException) { return false; }
        }

        public void Over(JumpseatOver over) => worker._work.Writer.TryWrite((s, _) => worker.JumpseatOver(s, icao, host, over));
    }
}
