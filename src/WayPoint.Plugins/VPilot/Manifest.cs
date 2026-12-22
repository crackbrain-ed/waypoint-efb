using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.VPilot;

public sealed class VPilotPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("vpilot", "vPilot", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "headset", "indigo",
        "Started for you after MSFS is ready.")
    {
        Settings =
        [
            new("connectForMe", SettingKind.Info, "Connect vPilot for me")
            {
                Help = "wayPoint connects vPilot when your filing is on VATSIM and you are at the gate, and disconnects it once you are parked. Each after a countdown you can stop.",
                Saved = "connectForMe", Link = "flows",
            },
        ],
    };
}
