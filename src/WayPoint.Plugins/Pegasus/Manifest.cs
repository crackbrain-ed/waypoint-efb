using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Pegasus;

public sealed class PegasusPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("pegasus", "vAMSYS Pegasus", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "pulse", "rose",
        "Started for you after MSFS is ready.")
    {
        Capabilities = [Capability.InstallRead, Capability.FilesRead],
        Program = new("Pegasus")
        {
            Called = "Pegasus", Start = new(AfterSim: true, 20), Close = 50,
            Record = new(RecordBy.UserKey, "vAMSYS-Pegasus"), IconIsFile = true,
            // Never the file of the same name in the install folder itself: that one is only a launcher.
            Files = [new(FolderRoot.Install, ["current"])],
            // Its logs: beside the program, else where its maker says they are.
            Reads = [new(FolderRoot.Install, ["Logs"]), new(FolderRoot.LocalData, ["vAMSYS-Pegasus", "Logs"])],
        },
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
