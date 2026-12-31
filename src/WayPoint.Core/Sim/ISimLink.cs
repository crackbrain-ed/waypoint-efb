namespace WayPoint.Core.Sim;

public abstract record SimLinkMessage;
public sealed record LinkOpened(string ApplicationName) : SimLinkMessage;
public sealed record LinkValue(SimField Field, double? Value) : SimLinkMessage;
public sealed record LinkText(SimField Field, string? Text) : SimLinkMessage;
public sealed record LinkRejected(SimField Field) : SimLinkMessage;
/// <param name="Key">Of a variable a plugin declared.</param>
public sealed record LinkDeclared(string Key, double? Value) : SimLinkMessage;
public sealed record LinkDeclaredRejected(string Key) : SimLinkMessage;
public sealed record LinkPause(uint Flags) : SimLinkMessage;
public sealed record LinkRunning(bool Running) : SimLinkMessage;
public sealed record LinkFlightLoaded(bool IsMainMenu, bool Initial) : SimLinkMessage;
public sealed record LinkQuit : SimLinkMessage;

/// <param name="Request">The number given with the question.</param>
public abstract record LinkAirport(uint? Request) : SimLinkMessage;
public sealed record AirportNear(string Ident, double Latitude, double Longitude);
/// <param name="Last">The sim may cut its list into several.</param>
public sealed record LinkAirports(uint? Request, IReadOnlyList<AirportNear> Near, bool Last) : LinkAirport(Request);
/// <param name="Row">A record of <see cref="AirportMap"/>, a taxi name as text, or the <see cref="AirportHead"/>.</param>
public sealed record LinkAirportRow(uint? Request, uint Index, object Row) : LinkAirport(Request);
public sealed record LinkAirportEnd(uint? Request) : LinkAirport(Request);
/// <param name="Request">Null when the sim refused a field, which every airport needs.</param>
public sealed record LinkAirportRefused(uint? Request) : LinkAirport(Request);
/// <summary>Where the airport is, and how many rows each of its lists has.</summary>
public sealed record AirportHead(double Latitude, double Longitude, int Runways, int Stands, int Points, int Paths, int Names);

public sealed class SimNotRunningException(string message = "The sim is not running.", Exception? inner = null) : Exception(message, inner);
public sealed class SimLinkLostException(string message = "The link to the sim broke.", Exception? inner = null) : Exception(message, inner);

/// <summary>One open connection. Every call comes from the one loop thread.</summary>
public interface ISimLink : IDisposable
{
    void Pump(TimeSpan wait, Action<SimLinkMessage> deliver);

    /// <summary>A harmless state request.</summary>
    void CheckAlive();

    /// <summary>Asks which airports are near. Answered by <see cref="LinkAirports"/>, or refused.</summary>
    void AskAirports(uint request);

    /// <summary>Asks for one part of an airport's map. Answered by its rows and one end, or refused.</summary>
    void AskAirport(uint request, AirportPart part, string ident);
}

public interface ISimLinkFactory
{
    /// <param name="variables">What the link asks for: nothing else, and it only reads.</param>
    ISimLink Open(SimReadList variables);
}
