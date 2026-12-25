using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Session;

/// <summary>
/// The flight's plugins by role. Each keeps its role to the end of the flight, also while it does not work: what it declared is then
/// still known, what it would answer is not, and no other is asked for it.
/// </summary>
public sealed partial class FlightSession
{
    private ScenarioTable Scenarios => _programs.Scenarios;

    /// <summary>Those of the flight held; none without one, and for one that began by itself.</summary>
    private FlightPlugins On => Scenarios.Of(_flight?.Start);

    /// <summary>The flight held is booked at an airline.</summary>
    public bool OfAirline => On.Booked;

    /// <summary>What is saved of one of them.</summary>
    private PluginValues Its(string? plugin) => _programs.Of(Settings, plugin);

    /// <summary>A switch of the pilot's keeps this plugin out now: nothing of it is asked, read or opened.</summary>
    private bool KeptOut(string? plugin) => _programs.KeptOut(plugin);

    /// <summary>
    /// wayPoint does this step at one of the flight's plugins: its switch is on, and the plugin was not switched off in this flight. From
    /// then on the step is the pilot's to the end of the flight, also once the plugin is on again.
    /// </summary>
    private bool Does(string? plugin, SettingUse use) => plugin is not null && Its(plugin).On(use) && !TakenOff(plugin);

    /// <summary>What a plugin is called, also one that is not in use.</summary>
    private string NameOf(string? plugin) => _programs.Plugins.FirstOrDefault(p => p.Id == plugin)?.Called ?? plugin ?? "The plan";

    /// <summary>What the answer to a press calls the flight's planner and its network, else the pilot's.</summary>
    public (string Planner, string Network) RoleNames =>
        (PlannerId is { } planner ? NameOf(planner) : "your planner", (On.Network ?? Scenarios.Pilots.Network) is { } network ? NameOf(network) : "your network");

    /// <summary>It is here and asks who the pilot is, and that is not saved. Of one that is not here nothing is asked.</summary>
    private bool Lacks(string? plugin) => plugin is not null && Its(plugin).Lacks;

    /// <summary>The planner of the flight held, else the pilot's.</summary>
    public string? PlannerId => On.Planner ?? Scenarios.Pilots.Planner;

    /// <summary>Who reads the plan kept with such a flight: its own planner. One without the role that has a plan is from before flights kept their plugins: the pilot's reads it.</summary>
    private string? ReaderOf(FlightPlugins on) => on.Planner ?? Scenarios.Pilots.Planner;

    private Plans.PluginPlans Planner => _planners.By(PlannerId);

    /// <summary>The airline of the flight held, else the pilot's.</summary>
    public string? AirlineId => On.Airline ?? Scenarios.Pilots.Airline;

    /// <summary>Where the pilot's airline is.</summary>
    private AirlineSite? AirlineAt => Its(AirlineId).Site;

    /// <summary>The program that connects to the network of the flight held; the pilot's while no flight has a network of its own.</summary>
    public string? ClientId => On.Online ? On.Client : On.Client ?? Scenarios.Pilots.Client;

    /// <summary>The program that follows the flight held, else the pilot's. One that is out of its flow is still named here.</summary>
    public string? TrackedBy => On.Tracker ?? Scenarios.Pilots.Tracker;

    /// <summary>The program that gives the sim the weather of the flight held, one that began by itself among them.</summary>
    public string? WeatherId => _flight?.Start is null ? Scenarios.Pilots.Weather : On.Weather;

    /// <summary>Who has the forecast and the warnings for the flight held.</summary>
    public string? ForecastId => On.Forecast;

    /// <summary>What the flow of a flight has: its programs that are ticked, and its planner once that knows the pilot.</summary>
    private IReadOnlyList<string> Flow(StartInfo start) => Scenarios.Of(start).Flow(Settings, _programs);
}
