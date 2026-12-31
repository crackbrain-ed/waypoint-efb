using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

public enum HungPress { Wait, Crashed }

/// <param name="Since">The last reading. It names the question: an answer to another silence is refused.</param>
public sealed record HungAskView(DateTimeOffset Since);

/// <summary>MSFS runs and nothing is read of it: the pilot is asked, and only the pilot's word interrupts the flight.</summary>
public sealed partial class FlightSession
{
    public static readonly TimeSpan HungAfter = TimeSpan.FromMinutes(2);
    /// <summary>The most one look adds to the silence, so a sleeping PC or a stalled loop is none.</summary>
    private static readonly TimeSpan HungPerLook = TimeSpan.FromSeconds(5);

    private TimeSpan _silentFor;
    private DateTimeOffset? _silenceLookedAt;
    /// <summary>The last reading before the silence the pilot waits through.</summary>
    private DateTimeOffset? _waitsSince;
    /// <summary>The pilot's word closed the sim, while its link is still there.</summary>
    private bool _calledCrashed;

    private void LookAtSilence(DateTimeOffset now)
    {
        var passed = now - (_silenceLookedAt ?? now);
        _silenceLookedAt = now;
        if (!Silent(now)) _silentFor = TimeSpan.Zero;
        else if (passed > TimeSpan.Zero) _silentFor += passed < HungPerLook ? passed : HungPerLook;
    }

    /// <summary>A pause, the menu and a load are none: nothing has to come from the sim then.</summary>
    private bool Silent(DateTimeOffset now) => StateAt(now) == SimState.NoData && _presence.Running != false
        && _sample is { } sample && _presence.IsUsable(sample);

    /// <summary>Only for a flight that a closing of the sim would interrupt.</summary>
    private HungAskView? HungAskNow(StoredFlight flight, DateTimeOffset now) =>
        flight is { Status: FlightStatus.Open, Active: true, State.Stopped: false } && !StaysOpen(flight) && !EmergencyOn
            && _lastSampleAt is { } last && last != _waitsSince && now - last >= HungAfter && _silentFor >= HungAfter - _rules.NoDataAfter && Silent(now) ? new(last) : null;

    /// <param name="since">Of the question that was seen.</param>
    public CommandResult PressHung(string id, HungPress press, DateTimeOffset? since, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id) return CommandResult.NoFlight;
        // The same press again, or from another device.
        if (press == HungPress.Wait && since is not null && since == _waitsSince && since == _lastSampleAt) return CommandResult.Ok;
        if (HungAskNow(flight, now) is not { } ask || ask.Since != since) return CommandResult.NotInterrupted;
        if (press == HungPress.Wait) _waitsSince = since;
        else
        {
            Handle(new SimClosed(now));
            _calledCrashed = true;
        }
        return CommandResult.Ok;
    }

    /// <summary>The sim the pilot called crashed is read again: from here it is a sim that connected anew.</summary>
    private void AnswersAgain(DateTimeOffset at)
    {
        if (_calledCrashed) Handle(new SimConnected(at, _simName!) { StartedAt = _simStartedAt });
    }
}
