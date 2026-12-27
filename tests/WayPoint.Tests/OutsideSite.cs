using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

/// <summary>The keys of the sites the program is built with, in the order the pin has them.</summary>
internal static class OutsideSite
{
    public const string SimBrief = "SimBrief", SimBriefPage = "SimBriefPage", VatsimStatus = "VatsimStatus", VatsimFeed = "VatsimFeed", VatsimAtis = "VatsimAtis",
        VatsimMember = "VatsimMember", VatsimEvents = "VatsimEvents", VatsimPage = "VatsimPage", VamsysPage = "VamsysPage", VamsysBooking = "VamsysBooking",
        VamsysJumpseat = "VamsysJumpseat", Flightradar24 = "Flightradar24", AdsbLol = "AdsbLol", WayPoint = "WayPoint", WayPointFile = "WayPointFile", RealWeather = "RealWeather",
        AppVersions = "AppVersions", AppProject = "AppProject";

    public static string[] All { get; } =
    [
        SimBrief, SimBriefPage, VatsimStatus, VatsimFeed, VatsimAtis, VatsimMember, VatsimEvents, VatsimPage, VamsysPage, VamsysBooking, VamsysJumpseat,
        Flightradar24, AdsbLol, WayPoint, WayPointFile, RealWeather, AppVersions, AppProject,
    ];
}

/// <summary>The limits as the program's own plugins declare them.</summary>
internal static class OutsideLimits
{
    public static OutsideSites Sites { get; } = PluginRegistry.SitesDeclaredBy(WayPoint.Plugins.BuiltIn.All);

    public static PluginSite Of(string site) => Sites[site].Limit;
    public static string? Of(Uri address) => Sites.Of(address)?.Limit.Key;
}
