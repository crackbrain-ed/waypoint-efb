using System.Text.Json.Serialization;

namespace WayPoint.Core.NetworkClient;

/// <summary>What the pages are told of the disconnect after parking: that it comes, or that it was made.</summary>
/// <param name="FlightId">What "Stay connected" and "Disconnect now" are sent with.</param>
public sealed record ParkedDisconnectView(string FlightId, string Client, string Callsign)
{
    /// <summary>Parked with the engines off since; set with <see cref="At"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? Since { get; init; }
    /// <summary>The warning stands: wayPoint disconnects then.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? At { get; init; }
    /// <summary>wayPoint disconnected it then, and it has not connected since.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? DoneAt { get; init; }
}

/// <summary>The time parked, counted look by look, and the warning at its end. Whether it may count is the session's to say.</summary>
public sealed class ParkedDisconnect
{
    public static readonly TimeSpan Warning = TimeSpan.FromMinutes(2);
    /// <summary>What one look adds at most: a stall, a sleeping PC or a changed clock is no parked time.</summary>
    private static readonly TimeSpan LongestLook = TimeSpan.FromSeconds(2);
    /// <summary>The time told moves only when the count has fallen this far behind the clock.</summary>
    private static readonly TimeSpan Behind = TimeSpan.FromSeconds(5);

    private TimeSpan _parked, _warned, _lookedAt;

    /// <summary>The flight whose time runs; null while none does.</summary>
    public string? FlightId { get; private set; }
    /// <summary>When it disconnects, while the warning stands.</summary>
    public DateTimeOffset? At { get; private set; }

    public void Reset() => (FlightId, At, _parked, _warned) = (null, null, default, default);

    /// <summary>One look.</summary>
    /// <param name="flightId">Null: nothing may count now.</param>
    /// <param name="waits">What is counted stays. The warning goes, and stands in full again after it.</param>
    /// <returns>True once, after a whole warning: disconnect now.</returns>
    public bool Step(string? flightId, TimeSpan after, bool waits, TimeSpan at, DateTimeOffset now)
    {
        if (flightId is null || flightId != FlightId)
        {
            Reset();
            (FlightId, _lookedAt) = (flightId, at);
            if (flightId is null) return false;
        }
        var step = at - _lookedAt;
        _lookedAt = at;
        if (!waits) _parked += step = step < TimeSpan.Zero ? TimeSpan.Zero : step > LongestLook ? LongestLook : step;
        if (waits || _parked < after - Warning)
        {
            (At, _warned) = (null, default);
            return false;
        }
        if (At is not null) _warned += step;
        if (_warned >= Warning)
        {
            Reset();
            return true;
        }
        var ends = now + (Warning - _warned);
        if (At is not { } told || (ends - told).Duration() > Behind) At = ends;
        return false;
    }
}
