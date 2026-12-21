using WayPoint.Core.Network;
using WayPoint.Core.VPilot;

namespace WayPoint.Core.Plans;

/// <summary>What "Connect vPilot for me" shows on the connect and disconnect asks.</summary>
/// <param name="Held">"Connect anyway" would start the countdown.</param>
/// <param name="Again">"Try again" would ask vPilot once more.</param>
public sealed record VPilotShown(VPilotCountdown? Counting, VPilotWords Words, bool HoldsDisconnect, bool Held = false, bool Again = false);

public sealed partial class PlanFlow
{
    /// <summary>Set by the session before the asks are read; null while wayPoint connects nothing.</summary>
    public VPilotShown? VPilot { get; set; }

    /// <summary>The callsign, while another pilot is online with it. Set by the session before the asks are read.</summary>
    public string? Taken { get; set; }

    /// <summary>The asks raised for a countdown or a stop, before their usual time.</summary>
    private bool _connectEarly, _disconnectEarly;

    private AskId? CountingAsk => VPilot?.Counting is { } c ? c.Connect ? AskId.Connect : AskId.Disconnect : null;

    /// <summary>Raises the ask when there is none. It never says loading is done: the briefing waits for that.</summary>
    public void RaiseVPilot(bool connect, DateTimeOffset now)
    {
        var id = connect ? AskId.Connect : AskId.Disconnect;
        if (_asks.ContainsKey(id)) return;
        _asks[id] = new() { RaisedAt = now };
        if (connect) _connectEarly = true;
        else _disconnectEarly = true;
    }

    /// <summary>A countdown was withdrawn with nothing used: an ask raised only for it goes again.</summary>
    public void WithdrawVPilot(bool connect, bool disconnect)
    {
        if (connect && _connectEarly && _connectDue is null && IsOpen(AskId.Connect))
            (_, _connectEarly) = (_asks.Remove(AskId.Connect), false);
        if (disconnect && _disconnectEarly && IsOpen(AskId.Disconnect))
            (_, _disconnectEarly) = (_asks.Remove(AskId.Disconnect), false);
    }

    /// <summary>vPilot said it disconnected, as wayPoint asked.</summary>
    public PlanEffects VPilotDisconnected(DateTimeOffset now)
    {
        if (!IsOpen(AskId.Disconnect)) return PlanEffects.None;
        List<PlanEvent> events = [];
        Close(events, AskId.Disconnect, "seen", "Off VATSIM", now);
        return new(events);
    }

    private AskView VPilotAsk(AskId id, AskView view)
    {
        if (id == AskId.Connect && view.ClosedAt is null && Taken is { } callsign && VPilot?.Counting is null)
        {
            var held = VPilot?.Held == true;
            return view with
            {
                Title = NetworkFlow.TakenWords(callsign), Anyway = held,
                Line = held ? "wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway." : "wayPoint keeps looking. Nothing to press.",
            };
        }
        if (VPilot is not { } shown || id is not (AskId.Connect or AskId.Disconnect)) return view;
        var connect = id == AskId.Connect;
        if (view.ClosedAt is not null) return view;
        if ((connect ? shown.Words.Connect : shown.Words.Disconnect) is { } line) view = view with { Line = line, Said = true };
        if (connect) view = view with
        {
            Title = shown.Words.ConnectTitle ?? view.Title, CanRetry = shown.Again, Window = shown.Words.ConnectWorks ? "working" : null,
        };
        if (shown.Counting is not { } c || c.Connect != connect) return view;
        return view with
        {
            Title = connect ? $"Connecting as {c.Callsign}" : $"Disconnecting {c.Callsign}",
            Countdown = new(c.Round, c.SecondsLeft),
        };
    }
}
