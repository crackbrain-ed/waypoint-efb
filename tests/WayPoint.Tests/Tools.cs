using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The five shipped scenarios by name, and what the shipped table says of each.</summary>
internal static class Tools
{
    public const string ActiveSky = "activeSky", FiledOn = "vatsim";

    public const string JustFly = "justFly", SimBriefOffline = "simbriefOffline", SimBriefVatsim = "simbriefVatsim", VamsysVatsim = "vamsysVatsim", VamsysOffline = "vamsysOffline";

    public static IReadOnlyList<string> Scenarios => WayPoint.Plugins.Scenarios.All.Ids;

    public static bool HasPlan(string scenario) => Roles.Of(scenario).HasPlan;
    public static bool Online(string scenario) => Roles.Of(scenario).Online;
    public static bool Airline(string scenario) => Roles.Of(scenario).Booked;
    public static IReadOnlyList<string> Flow(string scenario, SetupSettings setup) => Roles.Of(scenario).Flow(setup, Support.Programs);
}
