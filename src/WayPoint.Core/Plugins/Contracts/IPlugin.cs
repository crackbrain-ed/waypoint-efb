using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// One product wayPoint works with. It fills a contract by implementing its interface. The core calls the plugin; the plugin
/// calls nothing but the host services it was handed.
/// </summary>
public interface IPlugin
{
    PluginManifest Manifest { get; }

    /// <summary>Called once, before anything else is asked of the plugin.</summary>
    void Start(IPluginHost host) { }
}

/// <summary>All a plugin sees of the core.</summary>
public interface IPluginHost
{
    /// <summary>The host service of a capability the manifest names. Asking for any other throws, and the plugin counts as failed.</summary>
    T Get<T>() where T : class, IHostService;
}

public sealed class ServiceRefusedException() : Exception("The plugin did not declare the capability of this host service.");

/// <summary>What a plugin can fill, asked through the guard.</summary>
public interface IContract;

/// <summary>A contract that at most one plugin fills on a flight.</summary>
public interface IRole : IContract;

/// <summary>Something a plugin does outside: called through <c>PluginActions</c> and in no other way.</summary>
public interface IAct;

/// <summary>How a service lets something be done.</summary>
public enum DoneBy
{
    /// <summary>Not at all: the pilot is asked to do it.</summary>
    None,
    /// <summary>A link with the values, which the pilot submits.</summary>
    Link,
    /// <summary>wayPoint fills the service's own page.</summary>
    Page,
}

/// <summary>How an action stood when its call came back.</summary>
public enum ActState { Working, Done, NeedsPilot }

/// <summary>Something a service announces.</summary>
/// <param name="Network">The flying network it is on, in the service's own words. The core compares it with the names that network goes by.</param>
public sealed record ServiceEvent(string Name, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, ImmutableList<string> Airports)
{
    public string? Network { get; init; }
    /// <summary>Text from outside, https. It opens only when the pilot clicks it.</summary>
    public string? Link { get; init; }
    /// <summary>The service's own number for it.</summary>
    public int? Id { get; init; }
    /// <summary>What kind it is, in the service's own words.</summary>
    public string? Type { get; init; }
    /// <summary>Plain text: what was markup is taken out.</summary>
    public string? Description { get; init; }
    public ImmutableList<ServiceRoute> Routes { get; init; } = [];
}

public sealed record ServiceRoute(string From, string To);
