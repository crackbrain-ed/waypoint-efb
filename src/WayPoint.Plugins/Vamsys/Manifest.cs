using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vamsys;

public sealed partial class VamsysPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("vamsys", "vAMSYS", PluginKind.Network, "1.0.14", PluginManifest.CurrentContract, "ticket", "plum",
        "Your airline's booking page.")
    {
        WhenOff = "Not offered under \"Fly with\". No booking, no report and no airline events.",
        Capabilities = [Capability.PageWindow, Capability.Book, Capability.Jumpseat, Capability.SwitchAirline],
        // It publishes no limit; these are wayPoint's own, modest choice (integrations.md 26).
        Sites =
        [
            new("VamsysPage", "vAMSYS", TimeSpan.FromSeconds(2), 60, 200, "read vAMSYS", "read") { Use = SiteUse.PilotsPages },
            new("VamsysBooking", "vAMSYS", TimeSpan.FromMinutes(2), 6, 12, "pressed Book", "press") { Use = SiteUse.Presses },
            // Its own line: a booking right after a jumpseat is not held back.
            new("VamsysJumpseat", "vAMSYS", TimeSpan.FromMinutes(2), 6, 12, "pressed Jumpseat", "press") { Use = SiteUse.Presses },
        ],
        SignIn = new("vamsys", "Sign in to vAMSYS", null, Routes, "signIn") { Hosts = ["vamsys.io"], ByPress = true },
        Airline = new(Routes, EventsPage, "list", "events")
        {
            Choice = Choice, Booking = OpenBooking, SwitchScript = "switch", Jumpseats = new("jumpseat", "VamsysJumpseat"),
            Books = new("booking", "VamsysBooking", "/phoenix/flight-center/dispatch", 2, "Create Booking", "Offline"),
        },
        Help = new(
        [
            "Sign in at vAMSYS, choose your airline, then copy the address in the browser's address bar.",
            "Fly for several airlines? Paste any one of them. Once you are signed in, wayPoint lists them in Settings, Accounts, and on Fly to switch between.",
        ], "Can't find it? The airline list shows only after sign-in, so wayPoint couldn't check it from outside. Your airline's Discord or website links its vAMSYS page.")
            { Link = "https://vamsys.io/select", Words = "vamsys.io/select" },
        // The airport its page had the pilot at.
        SetupFiles = ["vamsys-airport.json"],
        Routes =
        [
            new("site", RouteMethod.Post, "/api/setup/airline"),
            new("skip", RouteMethod.Post, "/api/setup/airline/skip"),
            new("bookForMe", RouteMethod.Post, "/api/setup/airline/window"),
        ],
        Settings =
        [
            new("site", SettingKind.Account, "Your airline's site address")
            {
                Help = "Copy it from the address bar. wayPoint opens it in a window of its own, where you sign in. wayPoint never sees your password. If you fly for several airlines, wayPoint lists them here once you are signed in.",
                Saved = "airline", SavedBy = "site", Shapes = [new(ShapeKind.Address, 1, 300)],
            },
            new("signIn", SettingKind.SignIn, "vAMSYS sign-in") { Site = "vamsys" },
            new("bookForMe", SettingKind.Info, "Book for me in vAMSYS")
            {
                Help = "wayPoint reads your airport and flights and books when you press Dispatch. vAMSYS's rules don't allow unauthorised automated access, and wayPoint has no approval from them yet, so your account could be affected.",
                Saved = "bookForMe", SavedBy = "bookForMe", Use = SettingUse.Book, Link = "flows",
            },
            new("tracker", SettingKind.Info, "Tracker") { Words = "Pegasus", Link = "plugins/pegasus" },
        ],
    };
}
