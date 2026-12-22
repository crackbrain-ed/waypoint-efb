using System.Collections.Concurrent;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

public enum RoleChoice
{
    Chosen,
    /// <summary>There is no such plugin, or it was left out: the role stays empty, and its steps ask the pilot.</summary>
    NoSuchPlugin,
    /// <summary>The plugin does not fill this role.</summary>
    NotItsRole,
    /// <summary>The flight has one for this role already.</summary>
    Taken,
    /// <summary>A client that serves another network than the flight's, or that the flight's network does not name.</summary>
    NotItsNetwork,
}

/// <summary>Which plugin fills each role on one flight: at most one each, also when two are chosen at once from different threads.</summary>
public sealed class FlightRoles(PluginRegistry plugins)
{
    private readonly ConcurrentDictionary<Type, PluginEntry> _chosen = [];

    public RoleChoice Choose<T>(string pluginId) where T : class, IRole
    {
        if (plugins.Find(pluginId) is not { Failed: null, Plugin: { } plugin } entry) return RoleChoice.NoSuchPlugin;
        if (plugin is not T) return RoleChoice.NotItsRole;
        if (typeof(T) == typeof(INetworkClient) && !(Of(typeof(IFlyingNetwork)) is { } network && plugins.Pairs.Any(p => p.Network.Plugin == network && p.Client.Plugin == entry)))
            return RoleChoice.NotItsNetwork;
        return _chosen.TryAdd(typeof(T), entry) ? RoleChoice.Chosen : RoleChoice.Taken;
    }

    /// <summary>Null when nobody fills the role on this flight.</summary>
    public Filled<T>? Of<T>() where T : class, IRole => Of(typeof(T)) is { } entry ? new(entry, (T)entry.Plugin!) : null;

    internal PluginEntry? Of(Type role) => _chosen.GetValueOrDefault(role);
}

/// <summary>
/// The one way an action of a plugin is called. The core decides whether, and on whom: the plugin the flight chose for the
/// role, never another that could do the same.
/// </summary>
/// <param name="allowed">Whether the pilot's switch for this action (one of <see cref="Capability.Actions"/>) is on and the standing rules allow it now.</param>
public sealed class PluginActions(Func<string, bool> allowed)
{
    /// <summary>Which action each contract is, and the role that does it. The actions of the other roles come with those roles.</summary>
    public static IReadOnlyDictionary<Type, (string Action, Type Role)> Known { get; } = new Dictionary<Type, (string, Type)>
    {
        [typeof(IBooksFlights)] = (Capability.Book, typeof(IAirline)), [typeof(IJumpseats)] = (Capability.Jumpseat, typeof(IAirline)),
        [typeof(ISwitchesAirlines)] = (Capability.SwitchAirline, typeof(IAirline)),
        [typeof(ISendsPlans)] = (Capability.File, typeof(IAirline)), [typeof(IFilesPlans)] = (Capability.File, typeof(IFlyingNetwork)),
        [typeof(IMakesPlans)] = (Capability.MakePlan, typeof(IPlanSource)),
        [typeof(IStartsFlights)] = (Capability.TrackerStart, typeof(IFlightTracker)), [typeof(ICompletesFlights)] = (Capability.TrackerComplete, typeof(IFlightTracker)),
        [typeof(ISubmitsReports)] = (Capability.TrackerSubmit, typeof(IFlightTracker)),
        [typeof(IConnects)] = (Capability.Connect, typeof(INetworkClient)), [typeof(IDisconnects)] = (Capability.Disconnect, typeof(INetworkClient)),
    };

    /// <summary>The action each step in a tracker's window is a part of, and its contract.</summary>
    public static (string Action, Type Contract) Of(TrackerStep step) => step switch
    {
        TrackerStep.Complete => (Capability.TrackerComplete, typeof(ICompletesFlights)),
        TrackerStep.Submit => (Capability.TrackerSubmit, typeof(ISubmitsReports)),
        _ => (Capability.TrackerStart, typeof(IStartsFlights)),
    };

    /// <summary>Calls it once. Without an answer the pilot is asked; it is never tried again by itself.</summary>
    /// <param name="onAPage">It presses on an open page: the time that page takes to answer is not the plugin's, and comes on top as an outside call's does.</param>
    public async Task<Answer<ActState>> DoAsync<T>(FlightRoles? flight, Func<T, CancellationToken, Task<Answer<ActState>>> call, CancellationToken ct, bool onAPage = false)
        where T : class, IAct
    {
        if (!Known.TryGetValue(typeof(T), out var known) || flight?.Of(known.Role) is not { Plugin: T part } entry
            || !entry.Manifest!.Capabilities.Contains(known.Action)) return Answer.NotGiven<ActState>();
        if (!allowed(known.Action)) return Answer.CantTell<ActState>("wayPoint does not do this for you now.");
        return await entry.Guard(typeof(T)).AskAsync(stop => call(part, stop), within: null, ct, outsideCalls: onAPage ? 1 : 0).ConfigureAwait(false);
    }
}
