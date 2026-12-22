namespace WayPoint.Core.Setup;

/// <summary>The scenarios and the flow of each, in flow order. Which programs there are, the plugins declare: <see cref="ProgramList"/>.</summary>
public static class Tools
{
    /// <summary>The ids that parts of the core still name.</summary>
    public const string Gsx = "gsx", Any2Gsx = "any2gsx", ActiveSky = "activeSky", SimBrief = "simbrief", VPilot = "vpilot", Pegasus = "pegasus", Vatsim = "vatsim";

    /// <summary>Until a flight names its own planner and network: whose files these are, and which network the plan's filing link is for.</summary>
    public const string Planner = SimBrief, FiledOn = Vatsim;

    public const string JustFly = "justFly";
    public const string SimBriefOffline = "simbriefOffline";

    public const string SimBriefVatsim = "simbriefVatsim";

    public const string VamsysVatsim = "vamsysVatsim";
    public const string VamsysOffline = "vamsysOffline";

    public static IReadOnlyList<string> Scenarios { get; } = [VamsysVatsim, VamsysOffline, SimBriefVatsim, SimBriefOffline, JustFly];

    /// <summary>The flight is made from a SimBrief plan.</summary>
    public static bool HasPlan(string scenario) => scenario is SimBriefOffline or SimBriefVatsim or VamsysOffline or VamsysVatsim;

    /// <summary>The flight is flown on the network.</summary>
    public static bool Online(string scenario) => scenario is SimBriefVatsim or VamsysVatsim;

    /// <summary>The flying network of the flight; null when it is flown on none.</summary>
    public static string? NetworkOf(string scenario) => Online(scenario) ? Vatsim : null;

    /// <summary>The flight is booked and planned through the pilot's airline.</summary>
    public static bool Airline(string scenario) => scenario is VamsysOffline or VamsysVatsim;

    private static IReadOnlyList<string> Ordered(string scenario) => scenario switch
    {
        VamsysVatsim => [SimBrief, ActiveSky, ProgramList.Sim, Gsx, Any2Gsx, VPilot, Pegasus],
        VamsysOffline => [SimBrief, ActiveSky, ProgramList.Sim, Gsx, Any2Gsx, Pegasus],
        SimBriefVatsim => [SimBrief, ActiveSky, ProgramList.Sim, Gsx, Any2Gsx, VPilot],
        SimBriefOffline => [SimBrief, ActiveSky, ProgramList.Sim, Gsx, Any2Gsx],
        _ => [ActiveSky, ProgramList.Sim],
    };

    /// <summary>Whether the scenario's flow has it at all, used or not.</summary>
    public static bool InFlow(string scenario, string id) => Ordered(scenario).Contains(id);

    /// <summary>A tool joins a flow only if it was ticked (only found ones can be), SimBrief only with its identifier.</summary>
    public static IReadOnlyList<string> Flow(string scenario, SetupSettings setup) => Ordered(scenario)
        .Where(t => t == SimBrief ? setup.SimBrief is not null : setup.Tools.GetValueOrDefault(t))
        .ToList();
}
