using WayPoint.App;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

/// <summary>The real pipe with the program's own plugins behind it, under a test's own name, and a flight on their network.</summary>
internal sealed class VPilotPipe : IDisposable
{
    private readonly ClientPipe _pipe;

    public VPilotPipe(Action<string> log, string name, IEnumerable<Func<IPlugin>>? plugins = null, PluginLimits? limits = null)
    {
        PluginRegistry started = null!;
        _pipe = new(() => started, log, name) { Allowed = _ => true };
        started = Registries.Start(plugins ?? WayPoint.Plugins.BuiltIn.All, log,
            (plugin, service) => service == typeof(ICompanionPipe) ? _pipe.For(plugin) : null, limits);
        Flight = FlightNetwork.Of(started, Roles.Of("simbriefVatsim")).Roles;
        Plugins = started;
    }

    public PluginRegistry Plugins { get; }
    /// <summary>For a whole program on it.</summary>
    public IClientLink Link => _pipe;
    public FlightRoles? Flight { get; set; }
    public Func<string, bool> Allowed { set => _pipe.Allowed = value; }
    public Action Changed { set => _pipe.Changed = value; }
    public Action<AtcSaid> Said { set => _pipe.Said = value; }
    public ClientState State => _pipe.State;
    public int Speaks => _pipe.Speaks;
    public void Listen(bool on) => _pipe.Listen(on);
    public ICompanionPipe? For(PluginManifest plugin) => _pipe.For(plugin);
    public Task<ClientAnswer> SendAsync(ClientCommand command, CancellationToken ct) => _pipe.SendAsync(command, Flight, () => true, ct);
    public void Dispose() => _pipe.Dispose();
}
