using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>One flight of the real world as a source reports it. A whole summary fills the last four.</summary>
/// <param name="Id">The source's own name of the flight, to ask for its summary and track by.</param>
public sealed record RealFlightSummary(
    string Id, string? Flight, string? Callsign, string? Type, string? Registration, string Origin, string Destination,
    DateTimeOffset? TakeOff, DateTimeOffset? Landed, string? RunwayTakeOff, string? RunwayLanded,
    double? DistanceKm, double? FlightTimeSeconds);

public sealed record RealTrackPoint(DateTimeOffset At, double Lat, double Lon, int? AltitudeFt, int? GroundSpeedKt);

/// <summary>A callsign's route, ICAO codes. Without airports the source knows no such flight.</summary>
public sealed record RealRoute(string Callsign, string? Origin, string? Destination);

/// <summary>An aircraft seen live by callsign: its hex, by which its track is asked for, and its type.</summary>
public sealed record RealLive(string Hex, string? Callsign, string? Type);

/// <summary>The source's own count of the pilot's credits; null when it doesn't tell.</summary>
public sealed record RealUsage(int? CreditsLast30Days);

/// <summary>
/// One question to the plugin's own service. wayPoint asks it, on the first host of the site the plugin declared and in the
/// site's turn. No redirect is followed.
/// </summary>
/// <param name="Path">From the first slash, with the query. The host is not the plugin's to say.</param>
public sealed record OutsideQuestion(string Path)
{
    /// <summary>JSON to post; null asks with a GET.</summary>
    public string? Posted { get; init; }

    /// <summary>For <see cref="Capability.Secret"/>: with the pilot's key. wayPoint puts it on the request, and the plugin never sees it.</summary>
    public bool WithKey { get; init; }

    public string? Accept { get; init; }
    public string? AcceptVersion { get; init; }

    /// <summary>Where a fake run finds the answer: a file in the folder with the plugin's id, such as "live/EXAMPLE1".</summary>
    public string? Saved { get; init; }
}

/// <summary>How long wayPoint may keep what a source of real flights answered.</summary>
/// <param name="Days">From when an answer was first received. Then its raw rows go.</param>
public sealed record AnswersKept(int Days)
{
    /// <summary>What a look-up keeps of the flight and is the source's answer, so it goes with the raw rows: "number", "type" and "day", or nothing.</summary>
    public ImmutableList<string> Cleared { get; init; } = [];

    /// <summary>Shown wherever its data is; null when it asks for none.</summary>
    public string? Credit { get; init; }
}

/// <summary>
/// Who knows the flights of the real world. A source says what to ask and reads what came; the calls, the pilot's key, the
/// budget and what is kept are wayPoint's. It fills one of the two contracts below: the one with a key goes first, the other
/// answers while there is no key. It declares <see cref="PluginManifest.Keeps"/>.
/// </summary>
public interface IRealFlights : IRole
{
    /// <param name="id">Of the flight, or the hex of the aircraft, that was found.</param>
    Answer<OutsideQuestion> AskTrack(string id);
    Answer<ImmutableList<RealTrackPoint>> ReadTrack(string answer);
}

/// <summary>Finds a flight by its route and day, with the pilot's own key and credits.</summary>
public interface IFindsFlights : IRealFlights
{
    Answer<OutsideQuestion> AskUsage();
    Answer<RealUsage> ReadUsage(string answer);

    /// <param name="most">Flights in one answer.</param>
    Answer<OutsideQuestion> AskFlights(string origin, string destination, DateTimeOffset from, DateTimeOffset to, int most);
    Answer<ImmutableList<RealFlightSummary>> ReadFlights(string answer);

    Answer<OutsideQuestion> AskSummary(string id);
    /// <summary>The first is taken; none is an answer too.</summary>
    Answer<ImmutableList<RealFlightSummary>> ReadSummary(string answer);
}

/// <summary>Knows the route of a callsign and who flies it now, without a key.</summary>
public interface IKnowsRoutes : IRealFlights
{
    /// <param name="lat">Where the flight begins, if that is known.</param>
    Answer<OutsideQuestion> AskRoute(string callsign, double? lat, double? lng);
    Answer<RealRoute> ReadRoute(string answer, string callsign);

    Answer<OutsideQuestion> AskLive(string callsign);
    /// <summary>The first is taken; none is not seen now.</summary>
    Answer<ImmutableList<RealLive>> ReadLive(string answer);
}
