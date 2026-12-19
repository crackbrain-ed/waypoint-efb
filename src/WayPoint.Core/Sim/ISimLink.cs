namespace WayPoint.Core.Sim;

public abstract record SimLinkMessage;
public sealed record LinkOpened(string ApplicationName) : SimLinkMessage;
public sealed record LinkValue(SimField Field, double? Value) : SimLinkMessage;
public sealed record LinkText(SimField Field, string? Text) : SimLinkMessage;
public sealed record LinkRejected(SimField Field) : SimLinkMessage;
public sealed record LinkPause(uint Flags) : SimLinkMessage;
public sealed record LinkRunning(bool Running) : SimLinkMessage;
public sealed record LinkFlightLoaded(bool IsMainMenu, bool Initial) : SimLinkMessage;
public sealed record LinkQuit : SimLinkMessage;

public sealed class SimNotRunningException(string message = "The sim is not running.", Exception? inner = null) : Exception(message, inner);
public sealed class SimLinkLostException(string message = "The link to the sim broke.", Exception? inner = null) : Exception(message, inner);

/// <summary>One open connection. Every call comes from the one loop thread.</summary>
public interface ISimLink : IDisposable
{
    void Pump(TimeSpan wait, Action<SimLinkMessage> deliver);

    /// <summary>A harmless state request.</summary>
    void CheckAlive();
}

public interface ISimLinkFactory
{
    ISimLink Open();
}
