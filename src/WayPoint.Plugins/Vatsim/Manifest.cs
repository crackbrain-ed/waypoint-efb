using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vatsim;

public sealed partial class VatsimPlugin : IPlugin
{
    /// <summary>myVATSIM and its filing page: what a plan's filing link leads to.</summary>
    private const string PageHost = "my.vatsim.net", FilingPath = "/pilots/flightplan";

    /// <summary>Where VATSIM signs the member in. An assumption: not seen on the real site.</summary>
    private const string SignInHost = "auth.vatsim.net";

    public PluginManifest Manifest { get; } = new("vatsim", "VATSIM", PluginKind.Network, "1.0.16", PluginManifest.CurrentContract, "globe", "teal",
        "Flight plan check, connect check, ATIS, who is online, your squawk.")
    {
        WhenOff = "The network is Offline only. No filing, no ATC, no ATIS, no Radar and no VATSIM events.",
        Capabilities = [Capability.OutsideHttp, Capability.PageWindow, Capability.File],
        // As the site's "copy link" gives it.
        MapStart = "https://vatsim-radar.com/?pilot=",
        // VATSIM says its feed is made anew every 15 seconds. The rest is wayPoint's own, modest choice (integrations.md 26).
        Sites =
        [
            new("VatsimStatus", "VATSIM", TimeSpan.FromSeconds(1), 12, 48, "read VATSIM", "read") { Hosts = [StatusHost], ReadsAgain = true, LongestWait = Wait },
            new("VatsimFeed", "VATSIM", FeedGap, 260, 4000, "read VATSIM", "read") { Hosts = [DataHost], ReadsAgain = true, LongestWait = Wait },
            new("VatsimAtis", "VATSIM", FeedGap, 260, 4000, "read VATSIM", "read") { Hosts = [DataHost], PathPart = "atis", ReadsAgain = true, LongestWait = Wait },
            new("VatsimMember", "VATSIM", TimeSpan.FromSeconds(1), 300, 1500, "read VATSIM", "read") { Hosts = [ApiHost], LongestWait = Wait },
            // The public events live on myVATSIM, the filing page's host.
            new("VatsimEvents", "VATSIM", TimeSpan.FromSeconds(1), 4, 24, "read VATSIM's events", "read") { Hosts = [EventsHost], LongestWait = Wait },
            new("VatsimPage", "myVATSIM", TimeSpan.FromSeconds(2), 20, 80, "opened myVATSIM", "open it") { Use = SiteUse.Pages, Hosts = [PageHost] },
        ],
        SignIn = new("vatsim", "Sign in to VATSIM", PageHost, FilingPath, "signIn") { Hosts = [SignInHost], HostsAreSteps = true, ByPress = true, Account = "VATSIM" },
        // The endurance is what myVATSIM reads beside the message, which has no place for it.
        Filing = new(PageHost, FilingPath, "raw") { Endurance = "fuel_time", Script = "filing", Button = "File Plan", Tile = new("myVatsim", "myVATSIM", "radio-tower") },
        Help = new(
        [
            "Sign in at myVATSIM. Your VATSIM ID (CID) is the member number on your dashboard.",
            "It is the same number you sign in to vPilot with.",
        ], "Can't find it? It is also in VATSIM's welcome email. wayPoint never needs your VATSIM password.") { Link = $"https://{PageHost}", Words = PageHost },
        Routes =
        [
            new("id", RouteMethod.Post, "/api/setup/vatsim"),
            new("skip", RouteMethod.Post, "/api/setup/vatsim/skip"),
            new("fileForMe", RouteMethod.Post, "/api/setup/vatsim/window"),
        ],
        Settings =
        [
            new("id", SettingKind.Account, "VATSIM ID")
            {
                Help = "wayPoint reads public data for this ID. It never asks for your VATSIM password.",
                Saved = "vatsim", SavedBy = "id", Shapes = [new(ShapeKind.Digits, 1, 10)],
            },
            new("signIn", SettingKind.SignIn, "VATSIM sign-in") { Site = "vatsim" },
            new("fileForMe", SettingKind.Info, "File the plan for me")
            {
                Help = "wayPoint fills in your flight plan at myVATSIM and presses File Plan once, when every value matches your plan. You sign in on VATSIM's own page.",
                Saved = "fileForMe", SavedBy = "fileForMe", Use = SettingUse.File, Link = "flows",
            },
            new("client", SettingKind.Info, "Client") { Words = "vPilot", Link = "plugins/vpilot" },
        ],
    };
}
