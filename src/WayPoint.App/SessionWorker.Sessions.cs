using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>Wires the session checks and the sign-in to the session's channel.</summary>
public sealed partial class SessionWorker
{
    /// <summary>Whose the state of each sign-in is, by its plugin: the pilot's account there. Used on the session's channel only.</summary>
    private readonly Dictionary<string, string?> _sessionOf = [];
    private IReadOnlyList<WayPoint.Core.Plans.RawAirframe> _airframesKept = [];

    private void WireSessions()
    {
        if (_plans is not { Sessions: { } sessions } plans) return;
        // From the settings in memory: no window waits for the file, or finds none while it is being saved.
        if (plans.OwnPages is { } own) own.PilotsHost = id => plans.Setup.Programs.Fills<IAirline>(id) ? SiteOf(id)?.Host : null;
        foreach (var (plugin, _) in SignIns) _sessionOf[plugin] = AccountAt(plugin);
        _airframesKept = plans.Airframes?.Load(PilotsPlannerName) ?? [];
        plans.Airframes?.Seen(_airframesKept);
        _session.AirframesSeen(_airframesKept);
        if (plans.AirlineAirport?.Load(SiteOf(PilotsAirline)) is var (airport, moved))
        {
            _session.AirlineAirportSeen(airport);
            _session.MovedBefore(moved);
        }
        // The view is read on the channel, so an older one never follows a newer one.
        sessions.Changed = () => _work.Writer.TryWrite((s, _) =>
        {
            var view = sessions.View();
            var airline = SignInOf(PilotsAirline) is { } at ? view?.GetValueOrDefault(at) : null;
            if (airline == "signedIn") plans.Events?.SignedIn();
            // One that reads saw it itself, and waits for the pilot there.
            if (airline == "signedOut" && plans.Lists is { Busy: false }) Visit();
            if (airline == "signedOut") DropKept();
            s.SessionsSeen(view);
        });
        if (plans.Airframes is { } airframes) airframes.Changed = () => _work.Writer.TryWrite((s, _) =>
        {
            s.AirframesSeen(airframes.Listed);
            if (!_airframesKept.SequenceEqual(airframes.Listed)) airframes.Save(PilotsPlannerName, _airframesKept = airframes.Listed);
        });
    }

    /// <summary>The plugins with a sign-in, each with its key.</summary>
    private IEnumerable<(string Plugin, string Site)> SignIns =>
        _plans is { } plans ? plans.Setup.Programs.Plugins.Where(p => p.Manifest?.SignIn is not null).Select(p => (p.Id, p.Manifest!.SignIn!.Site)) : [];

    private string? SignInOf(string? plugin) => _plans?.Setup.Programs.SignInOf(plugin);

    /// <summary>One window per site: a check or a sign-in there gives way.</summary>
    private void StopSignIn(string? plugin)
    {
        if (SignInOf(plugin) is { } site) _plans!.Sessions?.Stop(site);
    }

    /// <summary>A check or a sign-in has the window of the pilot's airline.</summary>
    private bool SignInOpen => SignInOf(PilotsAirline) is { } site && _plans!.Sessions?.Busy(site) == true;

    private string? PilotsPlannerName => _plans!.Setup.Of(_plans.Setup.Pilots.Planner).Account;

    private bool Is<T>(string plugin) where T : class, IRole => _plans!.Setup.Programs.Fills<T>(plugin);

    private string? AccountAt(string plugin) => Is<IAirline>(plugin) ? SiteOf(plugin)?.Host : _plans!.Setup.Of(plugin).Account;

    // Reading a list needs only what is saved, not the switch that lets wayPoint press. A planner is never opened by itself: the plan
    // is made in its own window or the pilot's browser.
    private bool SwitchedOn(string plugin) => KeptOut(plugin) ? false : Is<IAirline>(plugin) ? SiteOf(plugin) is not null && _plans!.Booking is not null
        : Is<IFlyingNetwork>(plugin) && _plans!.Setup.Of(plugin) is var saved && saved.On(SettingUse.File) && saved.Member is not null
            && _plans.Setup.Settings.Scenarios.Any(s => _plans.Setup.Programs.Scenarios.Of(s).Network == plugin);

    private bool StepRunning(string plugin) => Is<IAirline>(plugin) ? _plans?.Booking?.Busy == true || _plans?.Lists?.Busy == true
        : Is<IFlyingNetwork>(plugin) ? _plans?.Filing?.Busy == true : Is<IPlanSource>(plugin) && _plans?.HandOver?.Busy == true;

    /// <summary>On the session's channel.</summary>
    /// <param name="only">The plugin whose switch was just turned on; null for all, at most once in 10 minutes each.</param>
    private void LookIntoSessions(FlightSession session, string? only)
    {
        if (_plans is not { Sessions: { } sessions }) return;
        foreach (var (plugin, site) in SignIns.Where(s => only is null || s.Plugin == only))
            // An airline is never looked into by itself: only the pilot's press opens a page of it.
            // A step's own looks say it while it runs.
            if (!Is<IAirline>(plugin) && SwitchedOn(plugin) && !StepRunning(plugin)) sessions.Check(site, now: only is not null);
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
        if (_plans is not { Sessions: { } sessions } plans || SignIns.FirstOrDefault(p => p.Site == site).Plugin is not { } plugin) return CommandResult.SwitchOff;
        if (KeptOut(plugin)) return CommandResult.PluginOff;
        // With the ID saved nothing is missing in the accounts: the filing itself is off, and its switch stands in Flows.
        if (!SwitchedOn(plugin)) return Is<IFlyingNetwork>(plugin) && plans.Setup.Of(plugin).Member is not null ? CommandResult.FilingOff : CommandResult.SwitchOff;
        var airline = Is<IAirline>(plugin);
        if (airline && Jumpseating)
            return _jumpseat?.At is JumpseatAt.SignedOut or JumpseatAt.ChooseAirline or JumpseatAt.RobotCheck or JumpseatAt.NoticesFirst && plans.Jumpseat!.Show() ? CommandResult.Ok : CommandResult.Jumpseating;
        // A step on that site has its own window: it is shown by the step's own rule, and no second one opens.
        if (airline && _plans.Lists is { Busy: true } lists && _plans.Booking?.Busy != true)
        {
            // A reading that waits for the pilot has the window to sign in on; one at work is given up for it.
            if (lists.View.At != WayPoint.Core.Booking.Lists.ListsAt.Reading && lists.Show()) return CommandResult.Ok;
            lists.Stop();
        }
        if (StepRunning(plugin) && Is<IFlyingNetwork>(plugin))
        {
            var told = new FilingTold(this, s.FlightId ?? "");
            if (s.FlightId is { } filing && s.OpenFilingWindow(filing, site: false, told).Job is { } job) File(plans.Filing!, told, job);
        }
        else if (StepRunning(plugin))
        {
            if (s.FlightId is { } id && s.OpenPlanPage(id) is { Address: { } address } && !MakePlan(s, id, asked: true)) Book(s, id, address, now);
        }
        else
        {
            if (airline)
            {
                LeaveJumpseat();
                _visits = true;
            }
            sessions.SignIn(site);
            s.SessionsSeen(sessions.View());
        }
        return CommandResult.Ok;
    });

    /// <summary>On the session's channel, after the setup changed: a switch off or another airline says nothing any more.</summary>
    private void ForgetSessions()
    {
        if (_plans is not { Sessions: { } sessions } plans) return;
        // What was signed in for another account there says nothing of this one.
        var (another, gone) = (false, false);
        foreach (var (plugin, site) in SignIns)
        {
            var (was, now) = (_sessionOf.GetValueOrDefault(plugin), AccountAt(plugin));
            _sessionOf[plugin] = now;
            var other = was is not null && !string.Equals(now, was, Is<IAirline>(plugin) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            // The whole plugin switched off closes a window of wayPoint's own there. How the pilot stands with the site is not forgotten.
            if (KeptOut(plugin)) sessions.Stop(site);
            if (Is<IFlyingNetwork>(plugin) ? other || !plans.Setup.Settings.Of(plans.Setup.Programs.Declared(plugin)).On(SettingUse.File) : Is<IPlanSource>(plugin) ? now is null : now is null || other) sessions.Forget(site);
            if (plugin == PilotsAirline) (another, gone) = (other, was is not null && now is null);
            // The airframes belong to the identifier they were read under.
            if (plugin != plans.Setup.Pilots.Planner || !other) continue;
            plans.Airframes?.Forget();
            plans.Airframes?.Save(null, _airframesKept = []);
            _session.AirframesSeen(_airframesKept);
        }
        if (another)
        {
            plans.Lists?.Forget();
            plans.Events?.Forget();
        }
        if (gone || another)
        {
            _session.AirlineAirportSeen(null);
            plans.AirlineAirport?.Save(null, null);
            DropKept();
        }
        // Switched off: a reading under way is not the pilot's wish any more.
        if (!ReadsAirline && ((plans.Lists?.Busy == true && !_session.Looks) || plans.Events?.Busy == true || _eventsDue)) StopReading();
        ForgetJumpseat(another);
    }
}
