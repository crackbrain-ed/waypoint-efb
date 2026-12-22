using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vamsys;

public sealed class VamsysPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("vamsys", "vAMSYS", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "ticket", "plum",
        "Your airline's booking page.")
    {
        Settings =
        [
            new("site", SettingKind.Account, "Your airline's site address")
            {
                Help = "Copy it from the address bar. wayPoint opens it in a window of its own, where you sign in. wayPoint never sees your password. If you fly for several airlines, wayPoint lists them here once you are signed in.",
                Saved = "airline", Shapes = [new(ShapeKind.Address, 1, 300)],
            },
            new("signIn", SettingKind.SignIn, "vAMSYS sign-in") { Site = "vamsys" },
            new("bookForMe", SettingKind.Info, "Book for me in vAMSYS")
            {
                Help = "wayPoint reads your airport and flights and books when you press Dispatch. vAMSYS's rules don't allow unauthorised automated access, and wayPoint has no approval from them yet, so your account could be affected.",
                Saved = "bookForMe", Link = "flows",
            },
            new("tracker", SettingKind.Info, "Tracker") { Words = "Pegasus", Link = "plugins/pegasus" },
        ],
    };
}
