namespace WayPoint.Plugins;

/// <summary>
/// The names with a product's word that the program itself answers with or takes at its start, from before there were plugins. A page
/// of an earlier wayPoint reads them and people start wayPoint with them, so they can't change. The core's own are in its OldNames.
/// </summary>
public static class ProgramNames
{
    /// <summary>In the answer of the setup: the pilot's id on the network, and the source's own count of credits.</summary>
    public const string MemberId = "vatsimId", SourceLast30Days = "fr24Last30Days";

    /// <summary>The refusal of an answer to a countdown that is over.</summary>
    public const string CountdownOver = "pegasus-over";

    /// <summary>The start options of the example run, and the one of the settings file beside the program.</summary>
    public const string TrackerScript = "pegasus", NetworkHistory = "vatsim-history", ClientDrop = "vpilot-drop", PassSelcal = "VPilot:PassSelcal";

    /// <summary>The network the invented airline of the example run offers its flights on.</summary>
    public const string ExampleNetwork = "VATSIM";
}
