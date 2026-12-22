using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.ActiveSky;

public sealed class ActiveSkyPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("activeSky", "Active Sky", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "cloud", "cyan",
        "Started for you before MSFS, so the weather is ready.")
    {
        Capabilities = [Capability.InstallRead],
        Program = new("AS_FS") { Start = new(AfterSim: false, 10), Close = 30, Record = new(RecordBy.Name, "Active Sky FS"), IconIsFile = true, Files = [new(FolderRoot.Install, [])] },
        Settings = [new("startClose", SettingKind.Info, "Started and closed by wayPoint") { Words = "see Flows", Link = "flows" }],
    };
}
