using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>What a test asks for by a scenario's id, or of the only plugin of its kind.</summary>
internal static class Roles
{
    public static FlightPlugins Of(string scenario) => WayPoint.Plugins.Scenarios.All.Of(scenario);

    public static PluginValues Airline(SetupSettings settings) => settings.Of(Support.Programs.Declared("vamsys"));

    /// <summary>The one that works; the program itself always says which.</summary>
    public static Filled<T>? Filler<T>(this PluginRegistry plugins) where T : class, IRole => plugins.Filling<T>().FirstOrDefault(p => p.Plugin.Failed is null);

    public static KeptPlan Look(this KeptPlans kept, string flight, string document) => kept.Look(flight, document, "simbrief");

    extension(PlanSummary plan)
    {
        public string? FilingLink => plan.FilingLinks.GetValueOrDefault("vatsim");
    }
}
