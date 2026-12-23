using System.Text.Json.Serialization;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// The plugin of a flight for each role, by its id; null for a role the flight does not have. The id stays when its plugin is
/// refused, has failed or is gone: the flight then lacks it, and no other steps in.
/// </summary>
public sealed record FlightPlugins
{
    /// <summary>For a flight without a scenario.</summary>
    public static FlightPlugins None { get; } = new();

    public string? Airline { get; init; }
    public string? Planner { get; init; }
    public string? Network { get; init; }
    public string? Client { get; init; }
    public string? Tracker { get; init; }
    public string? Handling { get; init; }
    public string? Loading { get; init; }
    public string? Weather { get; init; }
    public string? Forecast { get; init; }
    public string? Charts { get; init; }

    /// <summary>The flight is made from a plan.</summary>
    [JsonIgnore] public bool HasPlan => Planner is not null;

    /// <summary>It is flown on a network.</summary>
    [JsonIgnore] public bool Online => Network is not null;

    /// <summary>It is booked and planned through the pilot's airline.</summary>
    [JsonIgnore] public bool Booked => Airline is not null;
}

/// <summary>A way to fly, by the id the pilot's settings and flights keep, and who does what on it.</summary>
/// <param name="Lasting">These plugins are what the id means, now and later. The flights of any other keep their plugins themselves.</param>
public sealed record Scenario(string Id, FlightPlugins Plugins, bool Lasting = false);
