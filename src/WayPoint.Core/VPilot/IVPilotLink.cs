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
/// <param name="Selcal">Left out where the plugin is too old to pass it on.</param>
public sealed record VPilotCommand(bool Connect, string? Callsign = null, string? Type = null, string? Selcal = null);

public enum MessageKind { Private, Radio, Selcal }

/// <summary>What a controller sent the pilot. In memory only: its sender and text are in no log, file or exception.</summary>
/// <param name="Frequency">As vPilot gives it, 20805 for 120.805.</param>
/// <param name="Text">Null for a SELCAL.</param>
public sealed record AtcSaid(MessageKind Kind, string From, int? Frequency = null, string? Text = null)
{
    public override string ToString() => nameof(AtcSaid);
}

public enum VPilotAnswer { Taken, AlreadyConnected, SimNotReady, NotConnected, Failed, NoAnswer }

public interface IVPilotLink
{
    VPilotState State { get; }
    /// <summary>Told when <see cref="State"/> may have changed.</summary>
    Action Changed { get; set; }
    /// <summary>The protocol of the plugin attached, 1 or 2. 0 without one wayPoint can use.</summary>
    int Speaks { get; }
    /// <summary>Told of each message for the pilot. Never with a plugin of version 1.</summary>
    Action<AtcSaid> Said { get; set; }
    /// <summary>Whether a plugin may attach: only while the switch is on.</summary>
    void Listen(bool on);
    /// <summary>Returns once the plugin answered, or the token ended. It never throws.</summary>
    Task<VPilotAnswer> SendAsync(VPilotCommand command, CancellationToken ct);
}
