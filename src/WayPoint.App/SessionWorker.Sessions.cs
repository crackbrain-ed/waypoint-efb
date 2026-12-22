using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>Wires the session checks and the sign-in to the session's channel.</summary>
public sealed partial class SessionWorker
{
    /// <summary>The airline host the vAMSYS state belongs to. Used on the session's channel only.</summary>
    private string? _sessionHost;
    /// <summary>The VATSIM ID the myVATSIM state belongs to.</summary>
    private WayPoint.Core.Setup.MemberId? _sessionId;
    private string? _sessionPilot;
    private IReadOnlyList<WayPoint.Core.Plans.RawAirframe> _airframesKept = [];

    private void WireSessions()
    {
        if (_plans is not { Sessions: { } sessions } plans) return;
        // From the settings in memory: no window waits for the file, or finds none while it is being saved.
        if (plans.OwnPages is { } own) own.PilotsHost = () => plans.Setup.Settings.Airline?.Host;
        _sessionHost = plans.Setup.Settings.Airline?.Host;
        _sessionId = plans.Setup.Settings.Vatsim;
        _sessionPilot = plans.Setup.Settings.SimBrief?.Value;
        _airframesKept = plans.Airframes?.Load(_sessionPilot) ?? [];
        plans.Airframes?.Seen(_airframesKept);
        _session.AirframesSeen(_airframesKept);
        _session.AirlineAirportSeen(plans.AirlineAirport?.Load(plans.Setup.Settings.Airline));
        // The view is read on the channel, so an older one never follows a newer one.
        sessions.Changed = () => _work.Writer.TryWrite((s, _) =>
        {
            var view = sessions.View();
            if (view?.GetValueOrDefault(SignInSites.Airline) == "signedIn") plans.Events?.SignedIn();
            s.SessionsSeen(view);
        });
        if (plans.Airframes is { } airframes) airframes.Changed = () => _work.Writer.TryWrite((s, _) =>
        {
            s.AirframesSeen(airframes.Listed);
            if (!_airframesKept.SequenceEqual(airframes.Listed)) airframes.Save(_sessionPilot, _airframesKept = airframes.Listed);
        });
    }

    private bool SwitchedOn(string site)
    {
        var settings = _plans!.Setup.Settings;
        // Reading a list needs only what is saved, not the switch that lets wayPoint press.
        return site switch
        {
            // SimBrief is never opened in a window of wayPoint's: the plan is made in the pilot's browser.
            SignInSites.Plan => false,
            SignInSites.Airline => settings.Airline is not null && _plans.Booking is not null,
            SignInSites.Network => settings is { FileForMe: true, Vatsim: not null } && settings.Scenarios.Any(WayPoint.Core.Setup.Tools.Online),
            _ => false,
        };
    }

    private bool StepRunning(string site) => site switch
    {
        SignInSites.Plan => _plans?.HandOver?.Busy == true,
        SignInSites.Airline => _plans?.Booking?.Busy == true || _plans?.Lists?.Busy == true,
        SignInSites.Network => _plans?.Filing?.Busy == true,
        _ => false,
    };

    /// <summary>On the session's channel.</summary>
    /// <param name="only">The site whose switch was just turned on; null for both, at most once in 10 minutes each.</param>
    private void LookIntoSessions(FlightSession session, string? only)
    {
        if (_plans is not { Sessions: { } sessions }) return;
        foreach (var site in only is { } one ? [one] : new[] { SignInSites.Plan, SignInSites.Airline, SignInSites.Network })
            // vAMSYS is never looked into by itself: only the pilot's press opens a page of it.
            // A step's own looks say it while it runs.
            if (site != SignInSites.Airline && SwitchedOn(site) && !StepRunning(site)) sessions.Check(site, now: only is not null);
        session.SessionsSeen(sessions.View());
    }

    /// <summary>A switch was turned on: looked into at once, and nobody waits.</summary>
    public void CheckSessions(string only) => _work.Writer.TryWrite((s, _) => LookIntoSessions(s, only));

    public Task<(CommandResult Result, Snapshot Snapshot)> CheckSessionsAsync() => Command((s, _) =>
    {
        LookIntoSessions(s, null);
        return CommandResult.Ok;
    });

    public Task<(CommandResult Result, Snapshot Snapshot)> SignInAsync(string site) => Command((s, now) =>
    {
        if (_plans is not { Sessions: { } sessions } plans || !SwitchedOn(site)) return CommandResult.SwitchOff;
        if (site == SignInSites.Airline && Jumpseating)
            return _jumpseat?.At is JumpseatAt.SignedOut or JumpseatAt.ChooseAirline or JumpseatAt.RobotCheck && plans.Jumpseat!.Show() ? CommandResult.Ok : CommandResult.Jumpseating;
        // A step on that site has its own window: it is shown by the step's own rule, and no second one opens.
        if (site == SignInSites.Airline && _plans.Lists is { Busy: true } lists && _plans.Booking?.Busy != true)
        {
            // A reading that waits for the pilot has the window to sign in on; one at work is given up for it.
            if (lists.View.At != WayPoint.Core.Booking.Lists.ListsAt.Reading && lists.Show()) return CommandResult.Ok;
            lists.Stop();
        }
        if (StepRunning(site) && site == SignInSites.Network)
        {
            var told = new FilingTold(this, s.FlightId ?? "");
            if (s.FlightId is { } filing && s.OpenFilingWindow(filing, site: false, told).Job is { } job) File(plans.Filing!, told, job);
        }
        else if (StepRunning(site))
        {
            if (s.FlightId is { } id && s.OpenPlanPage(id) is { Address: { } address } && !MakePlan(s, id, asked: true)) Book(s, id, address, now);
        }
        else
        {
            if (site == SignInSites.Airline) LeaveJumpseat();
            sessions.SignIn(site);
            s.SessionsSeen(sessions.View());
        }
        return CommandResult.Ok;
    });

    /// <summary>On the session's channel, after the setup changed: a switch off or another airline says nothing any more.</summary>
    private void ForgetSessions()
    {
        if (_plans is not { Sessions: { } sessions } plans) return;
        var settings = plans.Setup.Settings;
        var host = settings.Airline?.Host;
        if (settings.SimBrief is null) sessions.Forget(SignInSites.Plan);
        // The airframes belong to the identifier they were read under.
        if (_sessionPilot is not null && settings.SimBrief?.Value != _sessionPilot)
        {
            plans.Airframes?.Forget();
            plans.Airframes?.Save(null, _airframesKept = []);
        }
        _sessionPilot = settings.SimBrief?.Value;
        var another = _sessionHost is not null && !string.Equals(host, _sessionHost, StringComparison.OrdinalIgnoreCase);
        if (another)
        {
            plans.Lists?.Forget();
            plans.Events?.Forget();
        }
        if ((host is null && _sessionHost is not null) || another)
        {
            _session.AirlineAirportSeen(null);
            plans.AirlineAirport?.Save(null, null);
        }
        // Switched off: a reading under way is not the pilot's wish any more.
        if (!WayPoint.Core.Booking.AirlinePages.Automatic(settings) && (plans.Lists?.Busy == true || plans.Events?.Busy == true || _eventsDue)) StopReading();
        ForgetJumpseat(another);
        if (host is null || another) sessions.Forget(SignInSites.Airline);
        _sessionHost = host;
        if (!settings.FileForMe || (_sessionId is not null && settings.Vatsim != _sessionId)) sessions.Forget(SignInSites.Network);
        _sessionId = settings.Vatsim;
    }
}
