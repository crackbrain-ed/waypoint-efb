using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.VPilot;

public sealed partial class VPilotPlugin : IPlugin
{
    // UTF-8 takes four bytes a character at most; a message's line is ASCII.
    private const int FirstLine = VPilotProtocol.Longest * 4;

    public PluginManifest Manifest { get; } = new("vpilot", "vPilot", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "headset", "indigo",
        "Started for you after MSFS is ready.")
    {
        Capabilities =
        [
            Capability.InstallRead, Capability.PluginFile, Capability.PipeOwn, Capability.ProgramStart, Capability.ProgramClose, Capability.Connect,
            Capability.Disconnect,
        ],
        Program = new("vPilot") { Start = new(AfterSim: true, 10), Close = 40, Record = new(RecordBy.UserKey, "vPilot"), IconIsFile = true },
        // As its companion looks for it: the 1 names the pipe, not the version.
        Pipe = new("wayPoint-vpilot-1", FirstLine),
        File = new("WayPoint.VPilotPlugin.dll", "vpilot-plugin", "Plugins"),
        Routes =
        [
            new("connectForMe", RouteMethod.Post, "/api/setup/vpilot/connect"),
            new("stop", RouteMethod.Post, "/api/flights/{id}/vpilot/stop"),
            new("anyway", RouteMethod.Post, "/api/flights/{id}/vpilot/anyway"),
            new("again", RouteMethod.Post, "/api/flights/{id}/vpilot/again"),
        ],
        Settings =
        [
            new("startClose", SettingKind.Info, "Started and closed by wayPoint") { Words = "see Flows", Link = "flows" },
            new("connectForMe", SettingKind.Info, "Connect vPilot for me")
            {
                Help = "wayPoint connects vPilot when your filing is on VATSIM and you are at the gate, and disconnects it once you are parked. Each after a countdown you can stop.",
                Saved = "connectForMe", SavedBy = "connectForMe", Use = SettingUse.Connect, Link = "flows",
            },
        ],
    };
}
