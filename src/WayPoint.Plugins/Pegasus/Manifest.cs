using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Pegasus;

public sealed class PegasusPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("pegasus", "vAMSYS Pegasus", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "pulse", "rose",
        "Started for you after MSFS is ready.")
    {
        Settings =
        [
            new("startClose", SettingKind.Info, "Started and closed by wayPoint") { Words = "see Flows", Link = "flows" },
            new("handle", SettingKind.Info, "wayPoint handles it")
            {
                Help = "On: wayPoint starts the flight in Pegasus, completes it on stand and submits the report. Off: you do these in Pegasus.",
                Saved = "handlePegasus", Link = "flows",
            },
            new("submit", SettingKind.Info, "Flight report") { Saved = "submitReport", Link = "flows" },
        ],
    };
}
