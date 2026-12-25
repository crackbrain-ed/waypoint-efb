using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Setup;

public static class FlightFlow
{
    /// <summary>What the flow of such a flight has, used or not, in flow order.</summary>
    public static IReadOnlyList<string> InFlow(this FlightPlugins on) => new[] { on.Planner, on.Weather, ProgramList.Sim, on.Handling, on.Loading, on.Client, on.Tracker }.OfType<string>().ToList();

    /// <summary>A program joins the flow only if it was ticked (only found ones can be), the planner unless it is known not to know who the pilot is.</summary>
    public static IReadOnlyList<string> Flow(this FlightPlugins on, SetupSettings setup, ProgramList programs) => on.InFlow()
        .Where(id => !programs.KeptOut(id) && (id == on.Planner ? !setup.Of(programs.Declared(id)).Lacks : setup.Tools.GetValueOrDefault(id))).ToList();
}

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
