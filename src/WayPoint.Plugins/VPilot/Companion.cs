using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.VPilot;

/// <summary>What wayPoint's own plugin inside vPilot says, and what it is asked.</summary>
public sealed partial class VPilotPlugin : INetworkClient, IConnects, IDisconnects
{
    private IPluginHost? _host;

    public NetworkClientFacts Facts { get; } = new("vatsim");

    public void Start(IPluginHost host) => _host = host;

    public Answer<ClientHeard> Hear(string line) => VPilotProtocol.FromPlugin(line) is not { } m ? Answer.CantTell<ClientHeard>("not a line of its companion")
        : Answer.Of<ClientHeard>(m.Kind switch
        {
            "hello" => Hello(m.Number),
            "connected" => new ClientHeard.Stands(new ClientState.Connected(m.Callsign!, m.Type)),
            "disconnected" => new ClientHeard.Stands(new ClientState.Disconnected()),
            "pm" => new ClientHeard.Said(new(MessageKind.Private, m.Callsign!, null, m.Text)),
            "pilot" => new ClientHeard.Said(new(MessageKind.Pilot, m.Callsign!, null, m.Text)),
            "radio" => new ClientHeard.Said(new(MessageKind.Radio, m.Callsign!, m.Frequency, m.Text)),
            "selcal" => new ClientHeard.Said(new(MessageKind.Selcal, m.Callsign!, m.Frequency)),
            _ => new ClientHeard.Answered(m.Number, m.Why switch
            {
                null => ClientAnswer.Taken,
                "alreadyConnected" => ClientAnswer.AlreadyConnected,
                "simNotReady" => ClientAnswer.SimNotReady,
                "notConnected" => ClientAnswer.NotConnected,
                _ => ClientAnswer.Failed,
            }),
        });

    private static ClientHeard.Hello Hello(int version)
    {
        var speaks = version is >= VPilotProtocol.Oldest and <= VPilotProtocol.Version ? version : 0;
        // Only a plugin of version 2 knows the line: one of version 1 would drop the link.
        return speaks >= 2 ? new(speaks, VPilotProtocol.LongestMessage, VPilotProtocol.Listen()) : new(speaks, FirstLine, null);
    }

    public Task<Answer<ActState>> ConnectAsync(ClientConnect connect, CancellationToken ct) =>
        SendAsync(VPilotProtocol.Connect(connect.Number, connect.Callsign, connect.Type, connect.Selcal), ct);

    public Task<Answer<ActState>> DisconnectAsync(int number, CancellationToken ct) => SendAsync(VPilotProtocol.Disconnect(number), ct);

    private async Task<Answer<ActState>> SendAsync(string line, CancellationToken ct)
    {
        var sent = await _host!.Get<ICompanionPipe>().SendAsync(line, ct);
        return sent.Is(out _) ? Answer.Of(ActState.Working) : Answer.CantTell<ActState>(sent.CantTell ?? "not sent");
    }
}
