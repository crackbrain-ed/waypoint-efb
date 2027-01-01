namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What is known of the client program through its companion.</summary>
public abstract record ClientState
{
    private ClientState() { }

    /// <summary>No companion is attached.</summary>
    public sealed record None : ClientState;
    /// <summary>A companion of another protocol: nothing is sent to it.</summary>
    public sealed record Old : ClientState;
    public sealed record Disconnected : ClientState;
    /// <param name="Type">Null for an observer connection, which counts as nobody's flight.</param>
    public sealed record Connected(string Callsign, string? Type) : ClientState;
}

public enum ClientAnswer { Taken, AlreadyConnected, SimNotReady, NotConnected, Failed, NoAnswer }

public enum MessageKind
{
    Private, Radio, Selcal,
    /// <summary>A private message of another pilot, or of anyone else who is no controller.</summary>
    Pilot,
}

/// <summary>What a station or another pilot sent the pilot. In memory only: its sender and text are in no log, file or exception.</summary>
/// <param name="From">The sender's name as it came. What kind of station it is, the flying network knows.</param>
/// <param name="Frequency">The part behind the 1, in kilohertz: 20805 for 120.805.</param>
/// <param name="Text">Null for a SELCAL.</param>
public sealed record AtcSaid(MessageKind Kind, string From, int? Frequency = null, string? Text = null)
{
    public override string ToString() => nameof(AtcSaid);
}

/// <summary>One line of the companion, understood.</summary>
public abstract record ClientHeard
{
    private ClientHeard() { }

    /// <summary>It says which protocol it speaks: its first line, and only that.</summary>
    /// <param name="Speaks">0 for one that can't be used, 1 for an older one that passes no messages on, 2 for one that does.</param>
    /// <param name="LongestLine">The longest line in bytes it may send from now on.</param>
    /// <param name="Reply">The one line that is sent back; null for none.</param>
    public sealed record Hello(int Speaks, int LongestLine, string? Reply) : ClientHeard;

    public sealed record Stands(ClientState State) : ClientHeard;

    public sealed record Answered(int Number, ClientAnswer Answer) : ClientHeard;

    public sealed record Said(AtcSaid Message) : ClientHeard
    {
        public override string ToString() => nameof(Said);
    }
}

/// <param name="Network">The plugin id of the flying network it serves. The network names the client too, or they are no pair.</param>
public sealed record NetworkClientFacts(string Network);

/// <summary>
/// The program that connects the pilot to a flying network. When it is asked to, how long is waited and what the pilot is
/// told are wayPoint's rules, the same for every client; the plugin knows the program's words and its companion's lines.
/// </summary>
public interface INetworkClient : IRole
{
    NetworkClientFacts Facts { get; }

    /// <summary>What a line of the companion says. One that can't be read is "can't tell", and the link is dropped.</summary>
    Answer<ClientHeard> Hear(string line);
}

/// <param name="Number">Its answer comes with this number.</param>
/// <param name="Selcal">Left out for a companion that can't pass it on.</param>
public sealed record ClientConnect(int Number, string Callsign, string Type, string? Selcal)
{
    public override string ToString() => $"{nameof(ClientConnect)} {Number}";
}

/// <summary><c>action.connect</c>. "Working" once the companion was sent it: what became of it comes as a line.</summary>
public interface IConnects : IAct
{
    Task<Answer<ActState>> ConnectAsync(ClientConnect connect, CancellationToken ct);
}

/// <summary><c>action.disconnect</c>, in the same way.</summary>
public interface IDisconnects : IAct
{
    Task<Answer<ActState>> DisconnectAsync(int number, CancellationToken ct);
}
