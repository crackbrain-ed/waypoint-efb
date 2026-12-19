namespace WayPoint.Core.VPilot;

/// <summary>What is known of vPilot through wayPoint's plugin.</summary>
public abstract record VPilotState
{
    /// <summary>No plugin is attached.</summary>
    public sealed record None : VPilotState;
    /// <summary>A plugin of another protocol: nothing is sent to it.</summary>
    public sealed record Old : VPilotState;
    public sealed record Disconnected : VPilotState;
    /// <param name="Type">Null for an observer connection, which counts as nobody's flight.</param>
    public sealed record Connected(string Callsign, string? Type) : VPilotState;
}

/// <param name="Connect">False to disconnect.</param>
public sealed record VPilotCommand(bool Connect, string? Callsign = null, string? Type = null);

public enum VPilotAnswer { Taken, AlreadyConnected, SimNotReady, NotConnected, Failed, NoAnswer }

public interface IVPilotLink
{
    VPilotState State { get; }
    /// <summary>Told when <see cref="State"/> may have changed.</summary>
    Action Changed { get; set; }
    /// <summary>Whether a plugin may attach: only while the switch is on.</summary>
    void Listen(bool on);
    /// <summary>Returns once the plugin answered, or the token ended. It never throws.</summary>
    Task<VPilotAnswer> SendAsync(VPilotCommand command, CancellationToken ct);
}
