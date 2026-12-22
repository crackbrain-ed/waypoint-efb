using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.SimBrief;

public sealed class SimBriefPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("simbrief", "SimBrief", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "route", "olive",
        "The plan and its waypoints, and the prefilled planning page.")
    {
        Settings =
        [
            new("identity", SettingKind.Account, "SimBrief Pilot ID or username")
            {
                Help = "The Pilot ID on SimBrief's Account Settings page, or your username. wayPoint never asks for your password.",
                Saved = "simBrief", Shapes = [new(ShapeKind.Text, 1, 64)],
            },
            new("signIn", SettingKind.SignIn, "SimBrief sign-in") { Site = "simbrief" },
            new("browser", SettingKind.Switch, "Use my browser instead")
            {
                Help = "For a sign-in with Google, Apple, Microsoft or Facebook. SimBrief opens in your browser, and you press Generate there.",
                Saved = "simBriefInBrowser",
            },
            new("makePlan", SettingKind.Info, "Generate the plan for me")
            {
                Help = "wayPoint opens SimBrief in a window you can see, checks the values it filled in and presses Generate Flight once. Off, you press it there.",
                Saved = "makePlan", Link = "flows",
            },
        ],
    };
}
