namespace WayPoint.Core.RealWorld;

/// <summary>What the session asks for: one lookup of the real flight, tied to the flight and the state it was asked in.</summary>
public sealed record TwinTicket(string FlightId, int Generation, TwinAsk Ask);

/// <summary>The work the session wants done outside its own thread. The worker starts it; the answer comes back as a command.</summary>
public interface IRealWorldJobs
{
    void Look(TwinTicket ticket);

    /// <summary>The flight is on stand and its twin was found at Flightradar24: its full summary is due.</summary>
    void Full(string flightId);
}
