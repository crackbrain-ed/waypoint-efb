using System.Collections.Concurrent;
using System.Reflection;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;

namespace WayPoint.Tests.Plugins;

/// <summary>A contract of the sim loop, as the values of a sample will be asked for. The program's own come with their tasks.</summary>
public interface IReadsSample : IContract
{
    Answer<double> Height(SimSample sample);
}

/// <summary>Every contract and every action there is, for a plugin that does one thing whatever it is asked.</summary>
public interface IEverything : IPlugin, IReadsSample, IGroundHandling, ILoadingStatus, ISimWeather, IForecast, ICharts, IFlyingNetwork, IAirline, IAirlinePages, IPlanSource, ISignInPage, IPlanningPage, IFilesPlans, IFilingPage, IBooksFlights, IJumpseats, ISwitchesAirlines, IBookingPage, IJumpseatPage, ISendsPlans, IMakesPlans, IClosingGuard, IFlightTracker, IStartsFlights, ICompletesFlights, ISubmitsReports, IFindsFlights, IKnowsRoutes,
    INetworkClient, IConnects, IDisconnects;

/// <summary>A plugin whose every member but the manifest and the start does <see cref="Do"/>.</summary>
public class Whatever : DispatchProxy
{
    private PluginManifest _manifest = null!;
    private Func<MethodInfo, object?> _do = null!;
    private readonly ConcurrentDictionary<Type, bool> _paired = [];

    public static IEverything Make(PluginManifest manifest, Func<MethodInfo, object?> does)
    {
        var made = Create<IEverything, Whatever>();
        ((Whatever)(object)made)._manifest = manifest.Keeps is null ? manifest with { Keeps = new(30) } : manifest;
        ((Whatever)(object)made)._do = does;
        return made;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
    {
        "get_Manifest" => _manifest,
        nameof(IPlugin.Start) => null,
        // Read once at the start: as a network it is flown with itself. Asked again, it does as with the others.
        "get_Facts" when method.ReturnType == typeof(NetworkClientFacts) && _paired.TryAdd(method.ReturnType, true) => new NetworkClientFacts(_manifest.Id),
        "get_Facts" when method.ReturnType == typeof(FlyingNetworkFacts) && _paired.TryAdd(method.ReturnType, true) => new FlyingNetworkFacts { Clients = [_manifest.Id] },
        "get_Facts" when method.ReturnType == typeof(PlanSourceFacts) && _paired.TryAdd(method.ReturnType, true) => new PlanSourceFacts(),
        "get_Facts" when method.ReturnType == typeof(AirlineFacts) && _paired.TryAdd(method.ReturnType, true) => new AirlineFacts(),
        _ => _do(method),
    };
}

/// <summary>A plugin that reads a sample and nothing else.</summary>
internal class TestPlugin(PluginManifest manifest, Func<SimSample, Answer<double>>? height = null, Action<IPluginHost>? start = null) : IPlugin, IReadsSample
{
    private int _asked;

    public PluginManifest Manifest => manifest;
    public int Asked => _asked;
    public void Start(IPluginHost host) => start?.Invoke(host);

    public Answer<double> Height(SimSample sample)
    {
        Interlocked.Increment(ref _asked);
        return height is null ? Answer.Of(1.0) : height(sample);
    }

    public static PluginManifest Manifested(string id, PluginKind kind = PluginKind.App, params string[] capabilities) =>
        new(id, $"Example {id}", kind, "1.0.0", PluginManifest.CurrentContract, "app", "teal", "An example.") { Capabilities = [.. capabilities] };

    /// <summary>A registry of these plugins, with what it logged.</summary>
    public static (PluginRegistry Registry, ConcurrentQueue<string> Log) Started(IEnumerable<IPlugin> plugins, PluginLimits? limits = null, TimeProvider? clock = null,
        Func<PluginManifest, Type, IHostService?>? services = null, WayPoint.Core.Setup.ScenarioTable? scenarios = null)
    {
        var log = new ConcurrentQueue<string>();
        return (Registries.Start(plugins.Select(p => (Func<IPlugin>)(() => p)), log.Enqueue, services, limits, clock, scenarios), log);
    }
}
