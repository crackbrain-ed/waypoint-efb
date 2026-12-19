namespace WayPoint.Core.Setup;

public enum ToolId { Msfs2024, Gsx, Any2Gsx, ActiveSky, SimBrief, VPilot, Pegasus }

/// <summary>The closed list of tools and the flow of each scenario, in flow order.</summary>
public static class Tools
{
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

    /// <summary>The flight is booked and planned through the pilot's airline.</summary>
    public static bool Airline(string scenario) => scenario is VamsysOffline or VamsysVatsim;

    /// <summary>The tools a detector looks for. SimBrief is a site, not a program.</summary>
    public static IReadOnlyList<ToolId> Programs { get; } = [ToolId.Msfs2024, ToolId.Gsx, ToolId.Any2Gsx, ToolId.ActiveSky, ToolId.VPilot, ToolId.Pegasus];

    /// <summary>The tools wayPoint may ask to close when the sim has gone: never the sim, never wayPoint.</summary>
    public static IReadOnlyList<ToolId> Closable { get; } = [ToolId.Any2Gsx, ToolId.Gsx, ToolId.ActiveSky, ToolId.VPilot, ToolId.Pegasus];

    /// <summary>The programs wayPoint may start after Start, in start order. Never GSX or Any2GSX.</summary>
    public static IReadOnlyList<ToolId> Startable { get; } = [ToolId.ActiveSky, ToolId.Msfs2024, ToolId.VPilot, ToolId.Pegasus];

    /// <summary>The name of a tool's process, or null for what is no program.</summary>
    public static string? ProcessName(ToolId tool) => tool switch
    {
        ToolId.Msfs2024 => "FlightSimulator2024",
        ToolId.Gsx => "couatl64_MSFS2024",
        ToolId.Any2Gsx => "Any2GSX",
        ToolId.ActiveSky => "AS_FS",
        ToolId.VPilot => "vPilot",
        ToolId.Pegasus => "Pegasus",
        _ => null,
    };

    public static string Id(ToolId tool) => tool switch
    {
        ToolId.Msfs2024 => "msfs2024",
        ToolId.Gsx => "gsx",
        ToolId.Any2Gsx => "any2gsx",
        ToolId.ActiveSky => "activeSky",
        ToolId.VPilot => "vpilot",
        ToolId.Pegasus => "pegasus",
        ToolId.SimBrief => "simbrief",
        _ => throw new ArgumentOutOfRangeException(nameof(tool)),
    };

    public static ToolId? Parse(string id) => Enum.GetValues<ToolId>().Where(t => Id(t) == id).Select(t => (ToolId?)t).FirstOrDefault();

    private static IReadOnlyList<ToolId> Ordered(string scenario) => scenario switch
    {
        VamsysVatsim => [ToolId.SimBrief, ToolId.ActiveSky, ToolId.Msfs2024, ToolId.Gsx, ToolId.Any2Gsx, ToolId.VPilot, ToolId.Pegasus],
        VamsysOffline => [ToolId.SimBrief, ToolId.ActiveSky, ToolId.Msfs2024, ToolId.Gsx, ToolId.Any2Gsx, ToolId.Pegasus],
        SimBriefVatsim => [ToolId.SimBrief, ToolId.ActiveSky, ToolId.Msfs2024, ToolId.Gsx, ToolId.Any2Gsx, ToolId.VPilot],
        SimBriefOffline => [ToolId.SimBrief, ToolId.ActiveSky, ToolId.Msfs2024, ToolId.Gsx, ToolId.Any2Gsx],
        _ => [ToolId.ActiveSky, ToolId.Msfs2024],
    };

    /// <summary>A tool joins a flow only if it was ticked (only found ones can be), SimBrief only with its identifier.</summary>
    public static IReadOnlyList<ToolId> Flow(string scenario, SetupSettings setup) => Ordered(scenario)
        .Where(t => t == ToolId.SimBrief ? setup.SimBrief is not null : setup.Tools.GetValueOrDefault(Id(t)))
        .ToList();
}
