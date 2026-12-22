using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vatsim;

public sealed class VatsimPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("vatsim", "VATSIM", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "globe", "teal",
        "Filing check, connect check, ATIS, who is online, your squawk.")
    {
        Settings =
        [
            new("id", SettingKind.Account, "VATSIM ID")
            {
                Help = "wayPoint reads public data for this ID. It never asks for your VATSIM password.",
                Saved = "vatsim", Shapes = [new(ShapeKind.Digits, 1, 10)],
            },
            new("signIn", SettingKind.SignIn, "VATSIM sign-in") { Site = "vatsim" },
            new("fileForMe", SettingKind.Info, "File the plan for me")
            {
                Help = "wayPoint fills in your filing at myVATSIM and presses File Plan once, when every value matches your plan. You sign in on VATSIM's own page.",
                Saved = "fileForMe", Link = "flows",
            },
            new("client", SettingKind.Info, "Client") { Words = "vPilot", Link = "plugins/vpilot" },
        ],
    };
}
