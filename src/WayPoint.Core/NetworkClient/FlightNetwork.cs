using WayPoint.Core.Network;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.NetworkClient;

/// <summary>What sentences call the client program and the network it connects to.</summary>
public sealed record ClientNames(string Client, string Network)
{
    /// <summary>For a flight without them.</summary>
    public static ClientNames Unknown { get; } = new("your client", "your network");

    /// <summary>A network's name where a sentence begins with it. A real name stays as it is written.</summary>
    public static string First(string network) => network == Unknown.Network ? "Your network" : network;

    /// <summary>What the flight's file keeps of a connection that ended; null when the network can't be named.</summary>
    public string? OffFact => Network == Unknown.Network ? null : $"Off {Network}";

    public string NoEventLine => $"{Client} did not say it connected: look in {Client}.";

    /// <summary>The connect is the pilot's again, and the client was not asked.</summary>
    public string StoppedLine => $"Stopped. Connect in {Client} with this callsign and type.";

    /// <summary>Why a connect did not happen, by the client's answer.</summary>
    public string AnswerLine(ClientAnswer answer) => answer switch
    {
        ClientAnswer.AlreadyConnected => $"{Client} says it is already connected: look in {Client}.",
        ClientAnswer.SimNotReady => $"{Client} says the sim isn't ready: connect in {Client}.",
        ClientAnswer.NoAnswer => $"{Client} did not answer: look in {Client}.",
        _ => $"{Client} could not connect: connect in {Client}.",
    };

    /// <summary>Why nothing can be asked of the client; null while a plugin is there.</summary>
    public string? LinkLine(ClientState link) => link switch
    {
        ClientState.None => $"wayPoint's plugin isn't in {Client}: connect in {Client}, and see Connections.",
        ClientState.Old => $"{Client} has an older wayPoint plugin: connect in {Client}, then start it again.",
        _ => null,
    };
}

/// <summary>
/// The flying network of a flight and the client it is flown with. A client that serves another network, or that the network
/// does not name, is none: then nothing is connected, and the pilot is asked.
/// </summary>
public sealed class FlightNetwork
{
    public static FlightNetwork None { get; } = new();

    public ClientNames Names { get; private init; } = ClientNames.Unknown;

    /// <summary>Whom the actions of the flight's client go to; null when it has no client that may be asked.</summary>
    public FlightRoles? Roles { get; private init; }

    private Filled<IFlyingNetwork>? Network { get; init; }

    /// <summary>How a plan is filed there; null when it can't be, and the pilot is asked. It needs no client.</summary>
    public NetworkFiling? Filing { get; private init; }

    /// <summary>The network says that a pilot may leave it in a flight and come back.</summary>
    public bool MayStepAway { get; private init; }

    /// <summary>The network and the client of a scenario. They are looked up; nothing is asked of a plugin.</summary>
    public static FlightNetwork Of(PluginRegistry? plugins, string scenario)
    {
        if (plugins is null || Tools.NetworkOf(scenario) is not { } id || plugins.Find(id) is not { } network) return None;
        var pair = plugins.Pairs.FirstOrDefault(p => p.Network.Plugin == network && p.Client.Plugin.Failed is null)?.Client.Plugin;
        // Without a pair the pilot is still told which program to look in.
        var client = pair ?? plugins.Filling<INetworkClient>().Select(c => c.Plugin).FirstOrDefault(c => Tools.InFlow(scenario, c.Id));
        var roles = new FlightRoles(plugins);
        var paired = roles.Choose<IFlyingNetwork>(id) == RoleChoice.Chosen && pair is not null && roles.Choose<INetworkClient>(pair.Id) == RoleChoice.Chosen;
        return new()
        {
            Network = roles.Of<IFlyingNetwork>(), Names = new(client?.Name ?? ClientNames.Unknown.Client, network.Name), Roles = paired ? roles : null,
            MayStepAway = plugins.FactsOf(network)?.StepAway == true, Filing = NetworkFiling.Of(plugins, id),
        };
    }

    /// <summary>What the flight's own rows are kept under, also when the network's plugin is not in use.</summary>
    public static FlownNetwork Flown(PluginRegistry? plugins, string scenario)
    {
        var id = Tools.NetworkOf(scenario) ?? throw new ArgumentException("not flown on a network", nameof(scenario));
        var network = plugins?.Find(id);
        return new(id, network?.Name ?? ClientNames.Unknown.Network, NetworkPace.Of(network?.Manifest));
    }

    /// <summary>The network has a map, on which the pilot's own flight can be shown.</summary>
    public bool HasMap => Network?.Plugin.Manifest?.MapStart is not null;

    /// <summary>The pilot's own flight on the network's map; null when it has none, or the id is not one of its own.</summary>
    public Uri? MapLink(MemberId id) => Core.Network.MapLink.Of(Network?.Plugin.Manifest, id);

    /// <summary>A form every client takes; what else it refuses, it says itself.</summary>
    public static bool IsCallsign(string? text) => text is { Length: >= 2 and <= 20 } && text.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-');

    public static bool IsType(string? text) => text is { Length: >= 2 and <= 4 } && text.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9');

    /// <summary>
    /// Whether this station may call the pilot: a controller or a supervisor, as the network knows it by its name. When the
    /// network can't tell, it may not.
    /// </summary>
    public bool Calls(string station) => Network?.Ask(n => n.KindOf(station)).Is(out var kind) == true
        && kind is not (NetworkStationKind.Atis or NetworkStationKind.Other) && Enum.IsDefined(kind);
}
