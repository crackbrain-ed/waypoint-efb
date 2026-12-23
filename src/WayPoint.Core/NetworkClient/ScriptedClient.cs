using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.NetworkClient;

/// <summary>The plugin's partner in memory, for the fake source and tests: it connects when it is asked to.</summary>
public sealed class ScriptedClient(TimeSpan? after = null) : IClientLink
{
    private readonly TimeSpan _after = after ?? TimeSpan.FromSeconds(1);
    private readonly object _gate = new();
    private readonly List<ClientCommand> _sent = [];
    private ClientState _state = new ClientState.None();
    private bool _listening;

    public Action Changed { get; set; } = () => { };
    public Action<AtcSaid> Said { get; set; } = _ => { };
    public Func<string, bool> Allowed { get; set; } = _ => true;
    /// <summary>The plugin's version while one is attached.</summary>
    public int Version = 2;
    public int Speaks => State is ClientState.None or ClientState.Old ? 0 : Version;

    /// <summary>What the next command is answered with.</summary>
    public ClientAnswer Answer = ClientAnswer.Taken;
    /// <summary>Taken, and no event follows.</summary>
    public bool Silent;

    public ClientState State { get { lock (_gate) return _listening ? _state : new ClientState.None(); } }
    public IReadOnlyList<ClientCommand> Sent { get { lock (_gate) return _sent.ToList(); } }
    public bool Listening { get { lock (_gate) return _listening; } }

    public void Listen(bool on)
    {
        lock (_gate)
        {
            if (_listening == on) return;
            _listening = on;
            if (on && _state is ClientState.None) _state = new ClientState.Disconnected();
        }
        Changed();
    }

    /// <summary>What the pilot did in the client, or a test.</summary>
    public void Say(ClientState state)
    {
        lock (_gate) _state = state;
        Changed();
    }

    /// <summary>A message from a controller, as the plugin would pass it on.</summary>
    public void Say(AtcSaid message)
    {
        if (Speaks >= 2) Said(message);
    }

    public Task<ClientAnswer> SendAsync(ClientCommand command, FlightRoles? flight, Func<bool> goesOut, CancellationToken ct)
    {
        if (!Allowed(command.Connect ? Capability.Connect : Capability.Disconnect) || !goesOut()) return Task.FromResult(ClientAnswer.NoAnswer);
        lock (_gate) _sent.Add(command);
        if (Answer == ClientAnswer.Taken && !Silent)
            _ = Task.Delay(_after, CancellationToken.None).ContinueWith(_ => Say(command.Connect
                ? new ClientState.Connected(command.Callsign!, command.Type) : new ClientState.Disconnected()), TaskScheduler.Default);
        return Task.FromResult(Answer);
    }
}
