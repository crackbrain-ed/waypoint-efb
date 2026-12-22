using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.VPilot;

public sealed class VPilotPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("vpilot", "vPilot", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "headset", "indigo",
        "Started for you after MSFS is ready.")
    {
        Capabilities = [Capability.InstallRead],
        Program = new("vPilot") { Start = new(AfterSim: true, 10), Close = 40, Record = new(RecordBy.UserKey, "vPilot"), IconIsFile = true },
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
                Saved = "connectForMe", Link = "flows",
            },
        ],
    };
}
