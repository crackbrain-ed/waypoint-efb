namespace WayPoint.Core.VPilot;

/// <summary>The plugin's partner in memory, for the fake source and tests: it connects when it is asked to.</summary>
public sealed class ScriptedVPilot(TimeSpan? after = null) : IVPilotLink
{
    private readonly TimeSpan _after = after ?? TimeSpan.FromSeconds(1);
    private readonly object _gate = new();
    private readonly List<VPilotCommand> _sent = [];
    private VPilotState _state = new VPilotState.None();
    private bool _listening;

    public Action Changed { get; set; } = () => { };

    /// <summary>What the next command is answered with.</summary>
    public VPilotAnswer Answer = VPilotAnswer.Taken;
    /// <summary>Taken, and no event follows.</summary>
    public bool Silent;

    public VPilotState State { get { lock (_gate) return _listening ? _state : new VPilotState.None(); } }
    public IReadOnlyList<VPilotCommand> Sent { get { lock (_gate) return _sent.ToList(); } }
    public bool Listening { get { lock (_gate) return _listening; } }

    public void Listen(bool on)
    {
        lock (_gate)
        {
            if (_listening == on) return;
            _listening = on;
            if (on && _state is VPilotState.None) _state = new VPilotState.Disconnected();
        }
        Changed();
    }

    /// <summary>What the pilot did in vPilot, or a test.</summary>
    public void Say(VPilotState state)
    {
        lock (_gate) _state = state;
        Changed();
    }

    public Task<VPilotAnswer> SendAsync(VPilotCommand command, CancellationToken ct)
    {
        lock (_gate) _sent.Add(command);
        if (Answer == VPilotAnswer.Taken && !Silent)
            _ = Task.Delay(_after, CancellationToken.None).ContinueWith(_ => Say(command.Connect
                ? new VPilotState.Connected(command.Callsign!, command.Type) : new VPilotState.Disconnected()), TaskScheduler.Default);
        return Task.FromResult(Answer);
    }
}
