namespace WayPoint.Core.Session;

/// <summary>Which wayPoint of this PC acts, as far as the flight and the pages must know.</summary>
public sealed partial class FlightSession
{
    private string? _hand;

    public void HandSeen(string? hand) => _hand = hand;

    /// <summary>The flight held came from a Dispatch, not from the sim alone.</summary>
    public bool DispatchedHere => _flight?.Start is not null;

    public bool OwnFlight => DispatchedHere && FlightUnderWay;
}
