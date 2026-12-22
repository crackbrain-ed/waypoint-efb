using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;

namespace WayPoint.Tests;

/// <summary>The built-in network's filing page, as the core has it from what the plugin declares.</summary>
internal static class VatsimForm
{
    public static readonly IReadOnlyList<string> SignInHosts = ["auth.vatsim.net"];

    public static PluginRegistry Plugins { get; } = Support.BuiltIns();
    public static NetworkFiling On { get; } = NetworkFiling.Of(Plugins, "vatsim")!;

    /// <summary>The page a plan's filing link leads to; null for any other.</summary>
    public static Uri? Address(string? link) => FilingLink.Of(Plugins.Find("vatsim")!.Manifest!.Filing, link);
    public static FilingText? Text(Uri address) => On.TextIn(address);

    /// <summary>What the program's own window for it gets.</summary>
    public static FilingPlace Place { get; } = new PluginPages(null, () => Plugins).Filing(On, new("https://my.vatsim.net/pilots/flightplan"))!;
    public static PageRules Rules => Place.Rules;
}
