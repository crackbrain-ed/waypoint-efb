using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.VPilot;

public sealed partial class VPilotPlugin : IPlugin
{
    // UTF-8 takes four bytes a character at most; a message's line is ASCII.
    private const int FirstLine = VPilotProtocol.Longest * 4;

    public PluginManifest Manifest { get; } = new("vpilot", "vPilot", PluginKind.App, "1.0.22", PluginManifest.CurrentContract, "headset", "indigo",
        "wayPoint starts it after MSFS is ready.")
    {
        WhenOff = "wayPoint does not start it. Connecting has its own switch.",
        Capabilities =
        [
            Capability.InstallRead, Capability.PluginFile, Capability.PipeOwn, Capability.ProgramStart, Capability.ProgramClose, Capability.Connect,
            Capability.Disconnect,
        ],
        Program = new("vPilot") { Start = new(AfterSim: true, 10), Close = 40, Record = new(RecordBy.UserKey, "vPilot"), IconIsFile = true },
        // As its companion looks for it: the 1 names the pipe, not the version.
        Pipe = new("wayPoint-vpilot-1", FirstLine),
        File = new("WayPoint.VPilotPlugin.dll", "vpilot-plugin", "Plugins"),
        LinkHosts = ["vpilot.rosscarlson.dev"],
        Help = new(["vPilot is VATSIM's pilot client. Install it, then press the switch here: wayPoint's plugin goes in with one press."],
            "Can't find it after installing? Start vPilot once, then come back here.") { Link = "https://vpilot.rosscarlson.dev", Words = "vpilot.rosscarlson.dev" },
        Routes =
        [
            new("connectForMe", RouteMethod.Post, "/api/setup/vpilot/connect"),
            new("stop", RouteMethod.Post, "/api/flights/{id}/vpilot/stop"),
            new("anyway", RouteMethod.Post, "/api/flights/{id}/vpilot/anyway"),
            new("again", RouteMethod.Post, "/api/flights/{id}/vpilot/again"),
            new("disconnectAfter", RouteMethod.Post, "/api/setup/vpilot/disconnect-after"),
            new("stay", RouteMethod.Post, "/api/flights/{id}/vpilot/stay"),
        ],
        Settings =
        [
            new("startClose", SettingKind.Info, "Started and closed by wayPoint") { Words = "see Flows", Link = "flows" },
            new("connectForMe", SettingKind.Info, "Connect vPilot for me")
            {
                Help = "wayPoint connects vPilot on stand, once your flight plan is on VATSIM. It waits a few seconds, so you can stop it. \"Disconnect after parking\" says when it disconnects.",
                Saved = "connectForMe", SavedBy = "connectForMe", Use = SettingUse.Connect, Link = "flows",
            },
            new("disconnectAfter", SettingKind.Choice, "Disconnect after parking")
            {
                Choices = [new("atStand", "At the stand"), new("after5", "5 min"), new("after10", "10 min"), new("after15", "15 min"), new("after30", "30 min"), new("never", "Never")],
                Default = "atStand", Saved = "vpilotDisconnectAfter", SavedBy = "disconnectAfter", Use = SettingUse.DisconnectAfter,
            },
        ],
    };
}
