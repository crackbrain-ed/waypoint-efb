using System.Text.Json.Serialization;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Setup;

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

    /// <summary>What the flow of such a flight has, used or not, in flow order.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> InFlow => new[] { Planner, Weather, ProgramList.Sim, Handling, Loading, Client, Tracker }.OfType<string>().ToList();

    /// <summary>A program joins the flow only if it was ticked (only found ones can be), the planner unless it is known not to know who the pilot is.</summary>
    public IReadOnlyList<string> Flow(SetupSettings setup, ProgramList programs) => InFlow
        .Where(id => id == Planner ? !setup.Of(programs.Declared(id)).Lacks : setup.Tools.GetValueOrDefault(id)).ToList();
}

/// <summary>A way to fly, by the id the pilot's settings and flights keep, and who does what on it.</summary>
/// <param name="Lasting">These plugins are what the id means, now and later. The flights of any other keep their plugins themselves.</param>
public sealed record Scenario(string Id, FlightPlugins Plugins, bool Lasting = false);

/// <summary>The scenarios of this wayPoint, in the order they are shown.</summary>
public sealed class ScenarioTable(IReadOnlyList<Scenario> all)
{
    public static ScenarioTable None { get; } = new([]);

    /// <summary>The plugin that finds the real flight of any flight with the pilot's key.</summary>
    public string? RealFlights { get; init; }

    public IReadOnlyList<string> Ids { get; } = all.Select(s => s.Id).ToList();

    public bool Has(string? id) => Find(id) is not null;

    private Scenario? Find(string? id) => all.FirstOrDefault(s => s.Id == id);

    /// <summary>The plugins of a scenario; none of an id that is not here.</summary>
    public FlightPlugins Of(string? id) => Find(id)?.Plugins ?? FlightPlugins.None;

    /// <summary>The plugins of a flight: those it kept, or else what the id of its scenario means.</summary>
    public FlightPlugins Of(StartInfo? start) => start is null ? FlightPlugins.None : start.Plugins ?? Of(start.Scenario);

    /// <summary>What a flight of this scenario has to keep; null when its id says it.</summary>
    public FlightPlugins? Kept(string id) => Find(id) is { Lasting: false } own ? own.Plugins : null;

    /// <summary>The one without a plan: what is offered before the pilot chose any.</summary>
    public string? Plain => all.FirstOrDefault(s => s.Plugins == new FlightPlugins { Weather = s.Plugins.Weather })?.Id;

    /// <summary>
    /// Whose accounts, lists and pages the pilot has while no flight says it: of each role the first in the table. It goes by the table
    /// alone, so another does not step in for one that is not working.
    /// </summary>
    public FlightPlugins Pilots { get; } = new()
    {
        Airline = First(all, p => p.Airline), Planner = First(all, p => p.Planner), Network = First(all, p => p.Network), Client = First(all, p => p.Client), Tracker = First(all, p => p.Tracker),
        Handling = First(all, p => p.Handling), Loading = First(all, p => p.Loading), Weather = First(all, p => p.Weather), Forecast = First(all, p => p.Forecast), Charts = First(all, p => p.Charts),
    };

    private static string? First(IReadOnlyList<Scenario> all, Func<FlightPlugins, string?> role) => all.Select(s => role(s.Plugins)).FirstOrDefault(id => id is not null);
}
