using WayPoint.Core.Setup;

namespace WayPoint.Plugins;

/// <summary>The ways to fly this wayPoint offers, and the plugin each has for every role. The ids stand in the pilots' settings and flights: what they mean stays.</summary>
public static class Scenarios
{
    public const string VamsysVatsim = "vamsysVatsim", VamsysOffline = "vamsysOffline", SimBriefVatsim = "simbriefVatsim", SimBriefOffline = "simbriefOffline", JustFly = "justFly";

    private static readonly FlightPlugins Fly = new() { Weather = "activeSky" };
    private static readonly FlightPlugins Planned = Fly with { Planner = "simbrief", Handling = "gsx", Loading = "any2gsx", Forecast = "forecast", Charts = "charts" };
    private static readonly FlightPlugins Booked = Planned with { Airline = "vamsys", Tracker = "pegasus" };

    private static FlightPlugins OnVatsim(FlightPlugins plugins) => plugins with { Network = "vatsim", Client = "vpilot" };

    public static ScenarioTable All { get; } = new(
    [
        new(VamsysVatsim, OnVatsim(Booked), Lasting: true), new(VamsysOffline, Booked, Lasting: true),
        new(SimBriefVatsim, OnVatsim(Planned), Lasting: true), new(SimBriefOffline, Planned, Lasting: true), new(JustFly, Fly, Lasting: true),
    ]) { RealFlights = BuiltIn.KeyedFlights.Id };
}
