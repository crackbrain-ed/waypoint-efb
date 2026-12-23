using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.SimBrief;

public sealed partial class SimBriefPlugin : IPlugin
{
    /// <summary>Navigraph's sign-in. Not proven on the real site: no source in the repository names it.</summary>
    private const string SignInHost = "identity.api.navigraph.com";

    public PluginManifest Manifest { get; } = new("simbrief", "SimBrief", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "route", "olive",
        "The plan and its waypoints, and the prefilled planning page.")
    {
        Capabilities = [Capability.OutsideHttp, Capability.PageWindow, Capability.MakePlan],
        // It publishes no limit; these are wayPoint's own, modest choice (integrations.md 26).
        Sites =
        [
            new("SimBrief", "SimBrief", TimeSpan.FromSeconds(2), 30, 120, "read SimBrief", "read") { Hosts = ["www.simbrief.com", "dispatch.simbrief.com"] },
            new("SimBriefPage", "SimBrief", TimeSpan.FromSeconds(2), 20, 80, "opened SimBrief", "open it") { Use = SiteUse.Pages, Hosts = ["www.simbrief.com", "dispatch.simbrief.com"] },
        ],
        SignIn = new("simbrief", "Sign in to SimBrief", "dispatch.simbrief.com", "/options/custom", "signIn") { Hosts = [SignInHost] },
        Planning = PlanningPage,
        // The profiles the pilot chose, and those the page listed.
        SetupFiles = ["simbrief-profiles.json", "simbrief-airframes.json"],
        Routes =
        [
            new("profiles", RouteMethod.Get, "/api/simbrief/profiles"),
            new("readProfiles", RouteMethod.Post, "/api/simbrief/profiles/read"),
            new("identity", RouteMethod.Post, "/api/setup/simbrief"),
            new("skip", RouteMethod.Post, "/api/setup/simbrief/skip"),
            new("makePlan", RouteMethod.Post, "/api/setup/simbrief/make"),
            new("browser", RouteMethod.Post, "/api/setup/simbrief/browser"),
        ],
        Settings =
        [
            new("identity", SettingKind.Account, "SimBrief Pilot ID or username")
            {
                Help = "The Pilot ID on SimBrief's Account Settings page, or your username. wayPoint never asks for your password.",
                Saved = "simBrief", SavedBy = "identity", Shapes = [new(ShapeKind.Text, 1, 64)],
            },
            new("signIn", SettingKind.SignIn, "SimBrief sign-in") { Site = "simbrief" },
            new("browser", SettingKind.Switch, "Use my browser instead")
            {
                Help = "For a sign-in with Google, Apple, Microsoft or Facebook. SimBrief opens in your browser, and you press Generate there.",
                Saved = "simBriefInBrowser", SavedBy = "browser", Use = SettingUse.InBrowser,
            },
            new("makePlan", SettingKind.Info, "Generate the plan for me")
            {
                Help = "wayPoint opens SimBrief in a window you can see, checks the values it filled in and presses Generate Flight once. Off, you press it there.",
                Saved = "makePlan", SavedBy = "makePlan", Use = SettingUse.MakePlan, Link = "flows",
            },
        ],
    };
}
