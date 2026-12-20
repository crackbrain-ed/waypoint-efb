namespace WayPoint.Core.RealWorld;

/// <summary>One flight of the real world as Flightradar24 reports it. A full summary fills the last four.</summary>
public sealed record RealFlightSummary(
    string Fr24Id, string? Flight, string? Callsign, string? Type, string? Registration, string Origin, string Destination,
    DateTimeOffset? TakeOff, DateTimeOffset? Landed, string? RunwayTakeOff, string? RunwayLanded,
    double? DistanceKm, double? FlightTimeSeconds);

public sealed record RealTrackPoint(DateTimeOffset At, double Lat, double Lon, int? AltitudeFt, int? GroundSpeedKt);

/// <summary>A callsign's route, ICAO codes, from the free source.</summary>
public sealed record RealRoute(string Callsign, string? Origin, string? Destination);

public sealed record Fr24Usage(int? CreditsLast30Days, DateTimeOffset ReadAt);

public enum RealReason { BadKey, NoCredits, RateLimited, Timeout, Unreachable, BadAnswer, NoKey, Ceiling, DailyLimit, StoreUnavailable, SettingsUnread }

/// <summary>An aircraft seen live by callsign: its hex and type.</summary>
public sealed record AdsbLive(string Hex, string? Callsign, string? Type);

public abstract record RealRead<T>
{
    private RealRead() { }

    public sealed record Got(T Value, DateTimeOffset ReceivedAt) : RealRead<T>;

    /// <param name="Held">With RateLimited: whose limit it is, and from when the source is asked again.</param>
    public sealed record NoAnswer(RealReason Why, TimeSpan? RetryAfter = null, Outside.OutsideHold? Held = null) : RealRead<T>;
}

/// <summary>One line of words about how the flight differed from the real one.</summary>
/// <param name="Topic">airTime, distance, runway, climb or descent.</param>
public sealed record ComparisonLine(string Topic, string Words);

/// <summary>The words only. No time of day, registration, runway field, id or position is in it.</summary>
public sealed record RealComparisonRecord(IReadOnlyList<ComparisonLine> Lines, DateTimeOffset MadeAt);
