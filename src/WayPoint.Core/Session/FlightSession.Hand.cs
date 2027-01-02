namespace WayPoint.Core.Session;

/// <summary>Which wayPoint of this PC acts, as far as the flight and the pages must know.</summary>
public sealed partial class FlightSession
{
    public const string OtherHand = "other";
    private string? _hand;

    public void HandSeen(string? hand) => _hand = hand;

    /// <summary>When the hand came from another wayPoint: what that one pressed last may not show yet.</summary>
    internal DateTimeOffset? HandCameAt { get; private set; }

    public void HandCame(DateTimeOffset now) => HandCameAt = now;

    /// <summary>The flight held came from a Dispatch, not from the sim alone.</summary>
    public bool DispatchedHere => _flight is { Start: not null } flight && (EndGoesOn || !PageOnly(flight));

    public bool OwnFlight => DispatchedHere && FlightUnderWay;
}
