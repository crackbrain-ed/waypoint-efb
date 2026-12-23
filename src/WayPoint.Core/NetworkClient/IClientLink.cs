using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.NetworkClient;

/// <param name="Connect">False to disconnect.</param>
/// <param name="Selcal">Left out where the companion is too old to pass it on.</param>
public sealed record ClientCommand(bool Connect, string? Callsign = null, string? Type = null, string? Selcal = null);

public interface IClientLink
{
    ClientState State { get; }
    /// <summary>Told when <see cref="State"/> may have changed.</summary>
    Action Changed { get; set; }
    /// <summary>1 for a companion that passes no messages on, 2 for one that does. 0 without one wayPoint can use.</summary>
    int Speaks { get; }
    /// <summary>Told of each message for the pilot. Never with a companion that <see cref="Speaks"/> 1.</summary>
    Action<AtcSaid> Said { get; set; }
    /// <summary>Whether the pilot's switch for this action (one of <see cref="Capability.Actions"/>) is on.</summary>
    Func<string, bool> Allowed { get; set; }
    /// <summary>Whether a companion may attach: only while the switch is on.</summary>
    void Listen(bool on);
    /// <summary>Returns once the companion answered, or the token ended. It never throws.</summary>
    /// <param name="flight">Whom the flight chose: its client is asked and no other.</param>
    /// <param name="goesOut">Asked once, right before the command goes out: false when it was taken back, and then it does not.</param>
    Task<ClientAnswer> SendAsync(ClientCommand command, FlightRoles? flight, Func<bool> goesOut, CancellationToken ct);
}
